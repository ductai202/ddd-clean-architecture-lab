using Microsoft.EntityFrameworkCore;
using OrderLab.BuildingBlocks.Domain;
using OrderLab.Catalog.Application.Products;
using OrderLab.Catalog.Contracts;
using OrderLab.Inventory.Contracts.Events;
using OrderLab.Ordering.Application.PlaceOrder;
using OrderLab.Ordering.Contracts.Events;
using OrderLab.Ordering.Domain.Orders;
using OrderLab.Ordering.Infrastructure.Consumers;
using OrderLab.Ordering.Infrastructure.Persistence;
using OrderLab.Payment.Contracts.Events;

namespace OrderLab.Infrastructure.IntegrationTests;

public sealed class OrderingPersistenceTests
{
    [Fact]
    public async Task Repository_persists_and_reloads_a_snapshotted_order()
    {
        var options = PostgreSqlFixture.CreateOptions<OrderingDbContext>();
        await PostgreSqlFixture.EnsureOrderingSchema();
        var order = Order.Place(Guid.NewGuid(), [
            new OrderItemDraft($"SKU-{Guid.NewGuid():N}", "Keyboard", new Money(50m, "USD"), 2),
        ]);

        await using (var writeDatabase = new OrderingDbContext(options))
        {
            var repository = new OrderRepository(writeDatabase);
            await repository.Add(order, CancellationToken.None);
            await writeDatabase.SaveChangesAsync();
        }

        await using var readDatabase = new OrderingDbContext(options);
        var reloaded = await readDatabase.Orders.FindAsync(order.Id);

        Assert.NotNull(reloaded);
        Assert.Equal(OrderStatus.PendingPayment, reloaded.Status);
        Assert.Equal(new Money(100m, "USD"), reloaded.Total);
        Assert.Single(reloaded.Items);
    }

    [Fact]
    public async Task Concurrent_order_transitions_detect_a_lost_update()
    {
        var options = PostgreSqlFixture.CreateOptions<OrderingDbContext>();
        await PostgreSqlFixture.EnsureOrderingSchema();
        var order = Order.Place(Guid.NewGuid(), [
            new OrderItemDraft($"SKU-{Guid.NewGuid():N}", "Keyboard", new Money(50m, "USD"), 1),
        ]);

        await using (var database = new OrderingDbContext(options))
        {
            database.Orders.Add(order);
            await database.SaveChangesAsync();
        }

        await using var firstDatabase = new OrderingDbContext(options);
        await using var secondDatabase = new OrderingDbContext(options);
        var firstOrder = await firstDatabase.Orders.FindAsync(order.Id);
        var secondOrder = await secondDatabase.Orders.FindAsync(order.Id);

        firstOrder!.RecordPaymentAuthorized();
        secondOrder!.RecordPaymentAuthorized();
        await firstDatabase.SaveChangesAsync();

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => secondDatabase.SaveChangesAsync());
    }

    [Fact]
    public async Task Place_order_handler_stages_order_idempotency_record_and_outbox_event_in_one_context()
    {
        var options = PostgreSqlFixture.CreateOptions<OrderingDbContext>();
        await PostgreSqlFixture.EnsureOrderingSchema();
        var idempotencyKey = $"key-{Guid.NewGuid():N}";

        await using (var database = new OrderingDbContext(options))
        {
            var handler = new PlaceOrderHandler(
                new StaticProductSnapshotReader(),
                new OrderRepository(database),
                new PostgresIdempotencyStore(database),
                new OrderingIntegrationEventOutbox(database));

            await handler.Handle(
                new PlaceOrderCommand(
                    Guid.NewGuid(),
                    "card-ok",
                    idempotencyKey,
                    [new PlaceOrderItem("SKU-KEYBOARD", 2)]),
                CancellationToken.None);

            Assert.Single(database.ChangeTracker.Entries(), entry =>
                entry.Entity is OrderLab.BuildingBlocks.Outbox.OutboxMessage &&
                entry.State == EntityState.Added);
            Assert.Single(database.ChangeTracker.Entries(), entry =>
                entry.Entity is Order && entry.State == EntityState.Added);
            Assert.Single(database.ChangeTracker.Entries(), entry =>
                entry.Metadata.ClrType.Name == "IdempotencyRecord" &&
                entry.State == EntityState.Added);
        }
    }

    [Fact]
    public async Task Saga_consumers_confirm_an_order_after_payment_authorization_stock_reservation_and_capture()
    {
        var options = PostgreSqlFixture.CreateOptions<OrderingDbContext>();
        await PostgreSqlFixture.EnsureOrderingSchema();
        var order = Order.Place(Guid.NewGuid(), [
            new OrderItemDraft($"SKU-{Guid.NewGuid():N}", "Keyboard", new Money(50m, "USD"), 2),
        ]);

        await using (var database = new OrderingDbContext(options))
        {
            database.Orders.Add(order);
            await database.SaveChangesAsync();
        }
        var paymentAuthorized = new PaymentAuthorizedV1(
            Guid.NewGuid(), DateTimeOffset.UtcNow, Guid.NewGuid(), order.Id, "provider-attempt", []);
        var stockReserved = new AllStockReservedV1(
            Guid.NewGuid(), DateTimeOffset.UtcNow, Guid.NewGuid(), order.Id);
        var paymentCaptured = new PaymentCapturedV1(
            Guid.NewGuid(), DateTimeOffset.UtcNow, Guid.NewGuid(), order.Id);

        await using (var database = new OrderingDbContext(options))
        {
            await new PaymentAuthorizedConsumer(database).Handle(paymentAuthorized, CancellationToken.None);
            await new StockReservedConsumer(database).Handle(stockReserved, CancellationToken.None);
            await new PaymentCapturedConsumer(database).Handle(paymentCaptured, CancellationToken.None);
        }

        await using var readDatabase = new OrderingDbContext(options);
        Assert.Equal(OrderStatus.Confirmed, (await readDatabase.Orders.FindAsync(order.Id))!.Status);
        Assert.Equal(3, await readDatabase.InboxMessages.CountAsync(message =>
            message.EventId == paymentAuthorized.EventId ||
            message.EventId == stockReserved.EventId ||
            message.EventId == paymentCaptured.EventId));
    }

    private sealed class StaticProductSnapshotReader : IProductSnapshotReader
    {
        public Task<IReadOnlyList<ProductSnapshot>> GetSellableProducts(
            IReadOnlyCollection<string> skus,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ProductSnapshot>>([
                new ProductSnapshot(Guid.NewGuid(), "SKU-KEYBOARD", "Keyboard", 50m, "USD"),
            ]);
    }
}