using Microsoft.EntityFrameworkCore;
using OrderLab.BuildingBlocks.Domain;
using OrderLab.Inventory.Contracts.Events;
using OrderLab.Inventory.Domain.Stock;
using OrderLab.Inventory.Infrastructure.Consumers;
using OrderLab.Inventory.Infrastructure.Persistence;
using OrderLab.Ordering.Application.CancelOrder;
using OrderLab.Ordering.Application.PlaceOrder;
using OrderLab.Ordering.Domain.Orders;
using OrderLab.Ordering.Infrastructure.Consumers;
using OrderLab.Ordering.Infrastructure.Persistence;
using OrderLab.Payment.Domain.Payments;
using OrderLab.Payment.Infrastructure.Consumers;
using OrderLab.Payment.Infrastructure.Persistence;
using OrderLab.Payment.Infrastructure.Providers;
using OrderLab.Payment.Infrastructure.Workers;
using PaymentAttempt = OrderLab.Payment.Domain.Payments.Payment;

namespace OrderLab.Infrastructure.IntegrationTests;

public sealed class OrderCancellationSagaTests
{
    [Fact]
    public async Task Early_reservation_release_is_recorded_until_cancellation_is_requested()
    {
        var orderingOptions = PostgreSqlFixture.CreateOptions<OrderingDbContext>();
        await PostgreSqlFixture.EnsureOrderingSchema();
        var order = Order.Place(Guid.NewGuid(), [
            new OrderItemDraft("SKU-REORDER-" + Guid.NewGuid().ToString("N"), "Keyboard", new Money(50m, "USD"), 1),
        ]);
        var released = new OrderReservationsReleasedV1(Guid.NewGuid(), DateTimeOffset.UtcNow, order.Id);

        await using (var database = new OrderingDbContext(orderingOptions))
        {
            database.Orders.Add(order);
            await database.SaveChangesAsync();
        }

        await using (var database = new OrderingDbContext(orderingOptions))
        {
            await new OrderReservationsReleasedConsumer(database).Handle(released, CancellationToken.None);
        }

        await using (var database = new OrderingDbContext(orderingOptions))
        {
            await new CancelOrderHandler(new OrderRepository(database), new OrderingIntegrationEventOutbox(database))
                .Handle(new CancelOrderCommand(order.Id), CancellationToken.None);
            await database.SaveChangesAsync();
        }

        await using var readDatabase = new OrderingDbContext(orderingOptions);
        Assert.Equal(OrderStatus.Cancelled, (await readDatabase.Orders.FindAsync(order.Id))!.Status);
        Assert.Single(await readDatabase.InboxMessages.Where(message =>
            message.EventId == released.EventId &&
            message.Consumer == OrderReservationsReleasedConsumer.ConsumerName).ToListAsync());
    }

    [Fact]
    public async Task Unknown_outcome_cancellation_waits_for_verification_then_voids_and_settles()
    {
        var paymentOptions = PostgreSqlFixture.CreateOptions<PaymentDbContext>();
        await PostgreSqlFixture.EnsurePaymentSchema();
        var orderId = Guid.NewGuid();
        var payment = PaymentAttempt.Create(orderId, new Money(50m, "USD"));
        payment.RecordOutcomeUnknown("deterministic-existing-attempt");
        var cancellation = new OrderLab.Ordering.Contracts.Events.OrderCancellationRequestedV1(
            Guid.NewGuid(), DateTimeOffset.UtcNow, orderId);

        await using (var database = new PaymentDbContext(paymentOptions))
        {
            database.Payments.Add(payment);
            database.ReservationWorkflows.Add(ReservationWorkflow.Create(payment.Id, orderId, [("SKU-UNKNOWN", 1)]));
            await database.SaveChangesAsync();
        }

        await using (var database = new PaymentDbContext(paymentOptions))
        {
            await new OrderCancellationRequestedConsumer(database, new DeterministicPaymentProvider())
                .Handle(cancellation, CancellationToken.None);
        }

        await using (var database = new PaymentDbContext(paymentOptions))
        {
            await new PaymentVerificationProcessor(database, new DeterministicPaymentProvider())
                .ProcessPendingAsync(CancellationToken.None);
        }

        await using var readDatabase = new PaymentDbContext(paymentOptions);
        var reloadedPayment = await readDatabase.Payments.FindAsync(payment.Id);
        Assert.Equal(PaymentStatus.Voided, reloadedPayment!.Status);
        Assert.Equal(cancellation.EventId, reloadedPayment.VoidOperationId);
        Assert.Single(await readDatabase.InboxMessages.Where(message =>
            message.EventId == cancellation.EventId &&
            message.Consumer == OrderCancellationRequestedConsumer.ConsumerName).ToListAsync());
        Assert.Single(await readDatabase.OutboxMessages.ToListAsync(), message =>
            message.Deserialize() is OrderLab.Payment.Contracts.Events.PaymentCancellationSettledV1 candidate &&
            candidate.OrderId == orderId);
        Assert.DoesNotContain(await readDatabase.OutboxMessages.ToListAsync(), message =>
            message.Deserialize() is OrderLab.Payment.Contracts.Events.PaymentAuthorizedV1 candidate &&
            candidate.OrderId == orderId);
    }

    [Fact]
    public async Task Late_payment_authorization_is_acknowledged_without_reviving_a_cancellation_pending_order()
    {
        var orderingOptions = PostgreSqlFixture.CreateOptions<OrderingDbContext>();
        await PostgreSqlFixture.EnsureOrderingSchema();
        var order = Order.Place(Guid.NewGuid(), [
            new OrderItemDraft("SKU-LATE-" + Guid.NewGuid().ToString("N"), "Keyboard", new Money(50m, "USD"), 1),
        ]);
        order.RequestCancellation();
        var authorization = new OrderLab.Payment.Contracts.Events.PaymentAuthorizedV1(
            Guid.NewGuid(), DateTimeOffset.UtcNow, Guid.NewGuid(), order.Id, "provider-attempt", []);

        await using (var database = new OrderingDbContext(orderingOptions))
        {
            database.Orders.Add(order);
            await database.SaveChangesAsync();
        }

        await using (var database = new OrderingDbContext(orderingOptions))
        {
            await new OrderLab.Ordering.Infrastructure.Consumers.PaymentAuthorizedConsumer(database)
                .Handle(authorization, CancellationToken.None);
        }

        await using var readDatabase = new OrderingDbContext(orderingOptions);
        Assert.Equal(OrderStatus.CancellationPending, (await readDatabase.Orders.FindAsync(order.Id))!.Status);
        Assert.Single(await readDatabase.InboxMessages.Where(message =>
            message.EventId == authorization.EventId &&
            message.Consumer == OrderLab.Ordering.Infrastructure.Consumers.PaymentAuthorizedConsumer.ConsumerName).ToListAsync());
    }

    [Fact]
    public async Task Authorized_order_cancellation_voids_payment_before_reservation_release()
    {
        var paymentOptions = PostgreSqlFixture.CreateOptions<PaymentDbContext>();
        await PostgreSqlFixture.EnsurePaymentSchema();
        var orderId = Guid.NewGuid();
        var payment = PaymentAttempt.Create(orderId, new Money(50m, "USD"));
        payment.RecordAuthorized("provider-attempt");
        var cancellation = new OrderLab.Ordering.Contracts.Events.OrderCancellationRequestedV1(
            Guid.NewGuid(), DateTimeOffset.UtcNow, orderId);

        await using (var database = new PaymentDbContext(paymentOptions))
        {
            database.Payments.Add(payment);
            await database.SaveChangesAsync();
        }

        await using (var database = new PaymentDbContext(paymentOptions))
        {
            await new OrderCancellationRequestedConsumer(database, new DeterministicPaymentProvider())
                .Handle(cancellation, CancellationToken.None);
        }

        await using var readDatabase = new PaymentDbContext(paymentOptions);
        var reloadedPayment = await readDatabase.Payments.FindAsync(payment.Id);
        Assert.Equal(PaymentStatus.Voided, reloadedPayment!.Status);
        Assert.Equal(cancellation.EventId, reloadedPayment.VoidOperationId);
        Assert.Single(await readDatabase.InboxMessages.Where(message =>
            message.EventId == cancellation.EventId &&
            message.Consumer == OrderCancellationRequestedConsumer.ConsumerName).ToListAsync());
        Assert.Single(await readDatabase.OutboxMessages.ToListAsync(), message =>
            message.Deserialize() is OrderLab.Payment.Contracts.Events.PaymentCancellationSettledV1 candidate &&
            candidate.OrderId == orderId);
    }

    [Fact]
    public async Task Captured_order_cancellation_refunds_releases_reservations_and_completes()
    {
        var orderingOptions = PostgreSqlFixture.CreateOptions<OrderingDbContext>();
        var paymentOptions = PostgreSqlFixture.CreateOptions<PaymentDbContext>();
        var inventoryOptions = PostgreSqlFixture.CreateOptions<InventoryDbContext>();
        await PostgreSqlFixture.EnsureOrderingSchema();
        await PostgreSqlFixture.EnsurePaymentSchema();
        await PostgreSqlFixture.EnsureInventorySchema();

        var order = Order.Place(Guid.NewGuid(), [
            new OrderItemDraft("SKU-CANCEL-" + Guid.NewGuid().ToString("N"), "Keyboard", new Money(50m, "USD"), 1),
        ]);
        order.RecordPaymentAuthorized();
        order.RecordStockReserved();
        order.RecordPaymentCaptured();
        order.Confirm();
        var payment = PaymentAttempt.Create(order.Id, order.Total);
        payment.RecordAuthorized("provider-attempt");
        payment.Capture(Guid.NewGuid());
        var stockItem = StockItem.Create(order.Items.Single().Sku, 5);
        var reservation = stockItem.Reserve(order.Id, 1);

        await using (var database = new OrderingDbContext(orderingOptions))
        {
            database.Orders.Add(order);
            await database.SaveChangesAsync();
        }
        await using (var database = new PaymentDbContext(paymentOptions))
        {
            database.Payments.Add(payment);
            await database.SaveChangesAsync();
        }
        await using (var database = new InventoryDbContext(inventoryOptions))
        {
            database.StockItems.Add(stockItem);
            await database.SaveChangesAsync();
        }

        OrderLab.Ordering.Contracts.Events.OrderCancellationRequestedV1 cancellation;
        await using (var database = new OrderingDbContext(orderingOptions))
        {
            await new CancelOrderHandler(new OrderRepository(database), new OrderingIntegrationEventOutbox(database))
                .Handle(new CancelOrderCommand(order.Id), CancellationToken.None);
            await database.SaveChangesAsync();
            cancellation = Assert.IsType<OrderLab.Ordering.Contracts.Events.OrderCancellationRequestedV1>(
                Assert.Single(database.OutboxMessages, message =>
                    message.Deserialize() is OrderLab.Ordering.Contracts.Events.OrderCancellationRequestedV1 candidate &&
                    candidate.OrderId == order.Id)
                    .Deserialize());
        }

        OrderLab.Payment.Contracts.Events.PaymentCancellationSettledV1 settlement;
        await using (var database = new PaymentDbContext(paymentOptions))
        {
            var consumer = new OrderCancellationRequestedConsumer(database, new DeterministicPaymentProvider());
            await consumer.Handle(cancellation, CancellationToken.None);
            await consumer.Handle(cancellation, CancellationToken.None);
            settlement = Assert.IsType<OrderLab.Payment.Contracts.Events.PaymentCancellationSettledV1>(
                Assert.Single(database.OutboxMessages, message =>
                    message.Deserialize() is OrderLab.Payment.Contracts.Events.PaymentCancellationSettledV1 candidate &&
                    candidate.OrderId == order.Id)
                    .Deserialize());
        }

        OrderReservationsReleasedV1 released;
        await using (var database = new InventoryDbContext(inventoryOptions))
        {
            var consumer = new PaymentCancellationSettledConsumer(database);
            await consumer.Handle(settlement, CancellationToken.None);
            await consumer.Handle(settlement, CancellationToken.None);
            released = Assert.IsType<OrderReservationsReleasedV1>(
                Assert.Single(database.OutboxMessages, message =>
                    message.Deserialize() is OrderReservationsReleasedV1 candidate &&
                    candidate.OrderId == order.Id)
                    .Deserialize());
        }

        await using (var database = new OrderingDbContext(orderingOptions))
        {
            var consumer = new OrderReservationsReleasedConsumer(database);
            await consumer.Handle(released, CancellationToken.None);
            await consumer.Handle(released, CancellationToken.None);
        }

        await using var orderingReadDatabase = new OrderingDbContext(orderingOptions);
        await using var paymentReadDatabase = new PaymentDbContext(paymentOptions);
        await using var inventoryReadDatabase = new InventoryDbContext(inventoryOptions);
        Assert.Equal(OrderStatus.Cancelled, (await orderingReadDatabase.Orders.FindAsync(order.Id))!.Status);
        Assert.Equal(PaymentStatus.Refunded, (await paymentReadDatabase.Payments.FindAsync(payment.Id))!.Status);
        Assert.Equal(new Money(50m, "USD"), (await paymentReadDatabase.Payments.FindAsync(payment.Id))!.RefundedAmount);
        Assert.True((await inventoryReadDatabase.StockItems.Include(item => item.Reservations).SingleAsync(item => item.Id == stockItem.Id))
            .Reservations.Single(item => item.Id == reservation.Id).IsReleased);
    }
}