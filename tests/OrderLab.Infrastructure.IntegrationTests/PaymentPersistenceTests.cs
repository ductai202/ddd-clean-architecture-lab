using Microsoft.EntityFrameworkCore;
using OrderLab.BuildingBlocks.Domain;
using OrderLab.BuildingBlocks.Outbox;
using OrderLab.Inventory.Contracts.Events;
using OrderLab.Ordering.Contracts.Events;
using OrderLab.Payment.Application.Payments;
using OrderLab.Payment.Contracts.Events;
using PaymentAttempt = OrderLab.Payment.Domain.Payments.Payment;
using PaymentAttemptStatus = OrderLab.Payment.Domain.Payments.PaymentStatus;
using OrderLab.Payment.Infrastructure.Consumers;
using OrderLab.Payment.Infrastructure.Persistence;
using OrderLab.Payment.Infrastructure.Providers;
using OrderLab.Payment.Infrastructure.Workers;

namespace OrderLab.Infrastructure.IntegrationTests;

public sealed class PaymentPersistenceTests
{
    [Fact]
    public async Task Payment_context_persists_and_reloads_payment_lifecycle_state()
    {
        var options = PostgreSqlFixture.CreateOptions<PaymentDbContext>();
        await PostgreSqlFixture.EnsurePaymentSchema();
        var payment = PaymentAttempt.Create(Guid.NewGuid(), new Money(50m, "USD"));
        payment.RecordAuthorized("provider-attempt-1");
        payment.Capture(Guid.NewGuid());
        payment.Refund(Guid.NewGuid(), new Money(10m, "USD"));

        await using (var writeDatabase = new PaymentDbContext(options))
        {
            writeDatabase.Payments.Add(payment);
            await writeDatabase.SaveChangesAsync();
        }

        await using var readDatabase = new PaymentDbContext(options);
        var reloaded = await readDatabase.Payments.FindAsync(payment.Id);

        Assert.NotNull(reloaded);
        Assert.Equal(PaymentAttemptStatus.Captured, reloaded.Status);
        Assert.Equal("provider-attempt-1", reloaded.ProviderAttemptId);
        Assert.Equal(new Money(10m, "USD"), reloaded.RefundedAmount);
    }

    [Fact]
    public async Task Payment_context_persists_an_authorization_event_in_its_outbox()
    {
        var options = PostgreSqlFixture.CreateOptions<PaymentDbContext>();
        await PostgreSqlFixture.EnsurePaymentSchema();
        var payment = PaymentAttempt.Create(Guid.NewGuid(), new Money(50m, "USD"));
        payment.RecordAuthorized("provider-attempt-1");
        var integrationEvent = new PaymentAuthorizedV1(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            payment.Id,
            payment.OrderId,
            payment.ProviderAttemptId!,
            []);

        await using (var database = new PaymentDbContext(options))
        {
            database.Payments.Add(payment);
            database.OutboxMessages.Add(OutboxMessage.Create(integrationEvent));
            await database.SaveChangesAsync();
        }

        await using var readDatabase = new PaymentDbContext(options);
        var persistedEvent = await readDatabase.OutboxMessages
            .SingleOrDefaultAsync(message => message.EventId == integrationEvent.EventId);
        Assert.NotNull(persistedEvent);
        Assert.Equal(integrationEvent.EventId, persistedEvent.EventId);
        Assert.IsType<PaymentAuthorizedV1>(persistedEvent.Deserialize());
    }

    [Fact]
    public async Task Authorization_handler_stages_payment_and_outbox_message_in_one_context()
    {
        var options = PostgreSqlFixture.CreateOptions<PaymentDbContext>();
        await PostgreSqlFixture.EnsurePaymentSchema();
        var orderId = Guid.NewGuid();

        await using (var database = new PaymentDbContext(options))
        {
            var handler = new AuthorizePaymentHandler(
                new DeterministicPaymentProvider(),
                new PaymentRepository(database),
                new PaymentIntegrationEventOutbox(database));

            await handler.Handle(
                new AuthorizePaymentCommand(orderId, new Money(50m, "USD"), "card-ok", []),
                CancellationToken.None);
            await database.SaveChangesAsync();
        }

        await using var readDatabase = new PaymentDbContext(options);
        var payment = await readDatabase.Payments.SingleAsync(candidate => candidate.OrderId == orderId);
        var outboxMessages = await readDatabase.OutboxMessages.ToListAsync();
        var outboxMessage = Assert.Single(outboxMessages, message =>
            message.Deserialize() is PaymentAuthorizedV1 integrationEvent &&
            integrationEvent.PaymentId == payment.Id);

        Assert.Equal(PaymentAttemptStatus.Authorized, payment.Status);
        Assert.NotEqual(Guid.Empty, outboxMessage.EventId);
    }

    [Fact]
    public async Task Payment_context_rejects_duplicate_inbox_delivery_for_the_same_consumer()
    {
        var options = PostgreSqlFixture.CreateOptions<PaymentDbContext>();
        await PostgreSqlFixture.EnsurePaymentSchema();
        var eventId = Guid.NewGuid();

        await using (var firstDatabase = new PaymentDbContext(options))
        {
            firstDatabase.InboxMessages.Add(new InboxMessage(
                eventId,
                "Payment.AuthorizationConsumer",
                DateTimeOffset.UtcNow));
            await firstDatabase.SaveChangesAsync();
        }

        await using var secondDatabase = new PaymentDbContext(options);
        secondDatabase.InboxMessages.Add(new InboxMessage(
            eventId,
            "Payment.AuthorizationConsumer",
            DateTimeOffset.UtcNow));

        await Assert.ThrowsAsync<DbUpdateException>(() => secondDatabase.SaveChangesAsync());
    }

    [Fact]
    public async Task Verification_processor_resumes_an_unknown_payment_with_its_existing_provider_attempt()
    {
        var options = PostgreSqlFixture.CreateOptions<PaymentDbContext>();
        await PostgreSqlFixture.EnsurePaymentSchema();
        var orderId = Guid.NewGuid();
        var payment = PaymentAttempt.Create(orderId, new Money(100m, "USD"));
        payment.RecordOutcomeUnknown("deterministic-existing-attempt");

        await using (var database = new PaymentDbContext(options))
        {
            database.Payments.Add(payment);
            database.ReservationWorkflows.Add(ReservationWorkflow.Create(
                payment.Id,
                orderId,
                [("SKU-KEYBOARD", 2)]));
            await database.SaveChangesAsync();
        }

        await using (var database = new PaymentDbContext(options))
        {
            var processor = new PaymentVerificationProcessor(database, new DeterministicPaymentProvider());
            await processor.ProcessPendingAsync(CancellationToken.None);
        }

        await using var readDatabase = new PaymentDbContext(options);
        var reloadedPayment = await readDatabase.Payments.FindAsync(payment.Id);
        Assert.Equal(PaymentAttemptStatus.Authorized, reloadedPayment!.Status);
        Assert.Equal("deterministic-existing-attempt", reloadedPayment.ProviderAttemptId);
        var outboxMessage = Assert.Single(await readDatabase.OutboxMessages
            .Where(message => message.EventId != Guid.Empty)
            .ToListAsync(), message =>
                message.Deserialize() is PaymentAuthorizedV1 authorized &&
                authorized.PaymentId == payment.Id);
        var paymentAuthorized = Assert.IsType<PaymentAuthorizedV1>(outboxMessage.Deserialize());
        var item = Assert.Single(paymentAuthorized.Items);
        Assert.Equal("SKU-KEYBOARD", item.Sku);
        Assert.Equal(2, item.Quantity);
    }

    [Fact]
    public async Task Order_placed_consumer_commits_payment_outbox_and_payment_inbox_once()
    {
        var options = PostgreSqlFixture.CreateOptions<PaymentDbContext>();
        await PostgreSqlFixture.EnsurePaymentSchema();
        var integrationEvent = new OrderPlacedV1(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            Guid.NewGuid(),
            100m,
            "USD",
            "card-ok",
            []);

        await using (var database = new PaymentDbContext(options))
        {
            var consumer = new OrderPlacedConsumer(
                database,
                new DeterministicPaymentProvider());

            await consumer.Handle(integrationEvent, CancellationToken.None);
            await consumer.Handle(integrationEvent, CancellationToken.None);
        }

        await using var readDatabase = new PaymentDbContext(options);
        Assert.Single(await readDatabase.Payments
            .Where(payment => payment.OrderId == integrationEvent.OrderId)
            .ToListAsync());
        var outboxMessages = await readDatabase.OutboxMessages.ToListAsync();
        Assert.Single(outboxMessages, message =>
            message.Deserialize() is PaymentAuthorizedV1 paymentAuthorized &&
            paymentAuthorized.OrderId == integrationEvent.OrderId);
        Assert.Single(await readDatabase.InboxMessages
            .Where(message => message.EventId == integrationEvent.EventId &&
                message.Consumer == OrderPlacedConsumer.ConsumerName)
            .ToListAsync());
    }

    [Fact]
    public async Task Order_placed_consumer_preserves_order_items_in_payment_authorized_event()
    {
        var options = PostgreSqlFixture.CreateOptions<PaymentDbContext>();
        await PostgreSqlFixture.EnsurePaymentSchema();
        var integrationEvent = new OrderPlacedV1(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            Guid.NewGuid(),
            100m,
            "USD",
            "card-ok",
            [new OrderItemV1("SKU-KEYBOARD", 2)]);

        await using (var database = new PaymentDbContext(options))
        {
            var consumer = new OrderPlacedConsumer(database, new DeterministicPaymentProvider());
            await consumer.Handle(integrationEvent, CancellationToken.None);
        }

        await using var readDatabase = new PaymentDbContext(options);
        var paymentOutboxMessages = await readDatabase.OutboxMessages.ToListAsync();
        var paymentAuthorized = Assert.IsType<PaymentAuthorizedV1>(Assert.Single(paymentOutboxMessages, message =>
            message.Deserialize() is PaymentAuthorizedV1 candidate &&
            candidate.OrderId == integrationEvent.OrderId).Deserialize());

        var authorizedItem = Assert.Single(paymentAuthorized.Items);
        Assert.Equal("SKU-KEYBOARD", authorizedItem.Sku);
        Assert.Equal(2, authorizedItem.Quantity);
    }

    [Fact]
    public async Task Order_placed_consumer_persists_normalized_reservation_expectations()
    {
        var options = PostgreSqlFixture.CreateOptions<PaymentDbContext>();
        await PostgreSqlFixture.EnsurePaymentSchema();
        var integrationEvent = new OrderPlacedV1(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            Guid.NewGuid(),
            100m,
            "USD",
            "card-ok",
            [
                new OrderItemV1("SKU-KEYBOARD", 1),
                new OrderItemV1("SKU-KEYBOARD", 2),
                new OrderItemV1("SKU-MOUSE", 1),
            ]);

        await using (var database = new PaymentDbContext(options))
        {
            await new OrderPlacedConsumer(database, new DeterministicPaymentProvider())
                .Handle(integrationEvent, CancellationToken.None);
        }

        await using var readDatabase = new PaymentDbContext(options);
        var workflow = await readDatabase.ReservationWorkflows.SingleAsync(
            candidate => candidate.OrderId == integrationEvent.OrderId);
        Assert.Equal(2, workflow.ExpectedReservations.Count);
        Assert.Contains(workflow.ExpectedReservations, item => item.Sku == "SKU-KEYBOARD" && item.Quantity == 3);
        Assert.Contains(workflow.ExpectedReservations, item => item.Sku == "SKU-MOUSE" && item.Quantity == 1);
    }

    [Fact]
    public async Task Stock_reserved_consumer_captures_payment_and_commits_payment_owned_messages()
    {
        var options = PostgreSqlFixture.CreateOptions<PaymentDbContext>();
        await PostgreSqlFixture.EnsurePaymentSchema();
        var orderId = Guid.NewGuid();
        var payment = PaymentAttempt.Create(orderId, new Money(100m, "USD"));
        payment.RecordAuthorized("provider-attempt");
        var integrationEvent = new StockReservedV1(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            Guid.NewGuid(),
            orderId,
            "SKU-KEYBOARD",
            2);

        await using (var database = new PaymentDbContext(options))
        {
            database.Payments.Add(payment);
            database.ReservationWorkflows.Add(ReservationWorkflow.Create(
                payment.Id,
                orderId,
                [(integrationEvent.Sku, integrationEvent.Quantity)]));
            await database.SaveChangesAsync();
        }

        await using (var database = new PaymentDbContext(options))
        {
            var consumer = new StockReservedConsumer(database);
            await consumer.Handle(integrationEvent, CancellationToken.None);
        }

        await using var readDatabase = new PaymentDbContext(options);
        Assert.Equal(PaymentAttemptStatus.Captured, (await readDatabase.Payments.FindAsync(payment.Id))!.Status);
        Assert.Single(await readDatabase.InboxMessages.Where(message => message.EventId == integrationEvent.EventId).ToListAsync());
        var outboxMessages = await readDatabase.OutboxMessages.ToListAsync();
        Assert.Single(outboxMessages, message => message.Deserialize() is PaymentCapturedV1 captured &&
            captured.OrderId == orderId && captured.PaymentId == payment.Id);
    }

    [Fact]
    public async Task Stock_reserved_consumer_captures_once_only_after_every_expected_reservation_arrives()
    {
        var options = PostgreSqlFixture.CreateOptions<PaymentDbContext>();
        await PostgreSqlFixture.EnsurePaymentSchema();
        var orderId = Guid.NewGuid();
        var payment = PaymentAttempt.Create(orderId, new Money(100m, "USD"));
        payment.RecordAuthorized("provider-attempt");
        var keyboardReserved = new StockReservedV1(
            Guid.NewGuid(), DateTimeOffset.UtcNow, Guid.NewGuid(), orderId, "SKU-KEYBOARD", 2);
        var mouseReserved = new StockReservedV1(
            Guid.NewGuid(), DateTimeOffset.UtcNow, Guid.NewGuid(), orderId, "SKU-MOUSE", 1);

        await using (var database = new PaymentDbContext(options))
        {
            database.Payments.Add(payment);
            database.ReservationWorkflows.Add(ReservationWorkflow.Create(
                payment.Id,
                orderId,
                [("SKU-KEYBOARD", 2), ("SKU-MOUSE", 1)]));
            await database.SaveChangesAsync();
        }

        await using (var database = new PaymentDbContext(options))
        {
            var consumer = new StockReservedConsumer(database);
            await consumer.Handle(keyboardReserved, CancellationToken.None);
        }

        await using (var database = new PaymentDbContext(options))
        {
            Assert.Equal(PaymentAttemptStatus.Authorized, (await database.Payments.FindAsync(payment.Id))!.Status);
            Assert.DoesNotContain(await database.OutboxMessages.ToListAsync(), message =>
                message.Deserialize() is PaymentCapturedV1 captured && captured.OrderId == orderId);
            await new StockReservedConsumer(database).Handle(mouseReserved, CancellationToken.None);
        }

        await using var readDatabase = new PaymentDbContext(options);
        Assert.Equal(PaymentAttemptStatus.Captured, (await readDatabase.Payments.FindAsync(payment.Id))!.Status);
        var outboxMessages = await readDatabase.OutboxMessages.ToListAsync();
        Assert.Single(outboxMessages, message =>
            message.Deserialize() is PaymentCapturedV1 captured && captured.OrderId == orderId);
    }

    [Fact]
    public async Task Stock_reservation_rejected_consumer_voids_authorization_without_capturing()
    {
        var options = PostgreSqlFixture.CreateOptions<PaymentDbContext>();
        await PostgreSqlFixture.EnsurePaymentSchema();
        var orderId = Guid.NewGuid();
        var payment = PaymentAttempt.Create(orderId, new Money(100m, "USD"));
        payment.RecordAuthorized("provider-attempt");
        var rejected = new StockReservationRejectedV1(
            Guid.NewGuid(), DateTimeOffset.UtcNow, orderId, "SKU-MOUSE", 1);

        await using (var database = new PaymentDbContext(options))
        {
            database.Payments.Add(payment);
            database.ReservationWorkflows.Add(ReservationWorkflow.Create(
                payment.Id,
                orderId,
                [("SKU-KEYBOARD", 2), ("SKU-MOUSE", 1)]));
            await database.SaveChangesAsync();
        }

        await using (var database = new PaymentDbContext(options))
        {
            await new StockReservationRejectedConsumer(database).Handle(rejected, CancellationToken.None);
        }

        await using var readDatabase = new PaymentDbContext(options);
        Assert.Equal(PaymentAttemptStatus.Voided, (await readDatabase.Payments.FindAsync(payment.Id))!.Status);
        Assert.True((await readDatabase.ReservationWorkflows.SingleAsync(candidate => candidate.OrderId == orderId)).IsFailed);
        var outboxMessages = await readDatabase.OutboxMessages.ToListAsync();
        Assert.Contains(outboxMessages, message =>
            message.Deserialize() is PaymentVoidedV1 voided && voided.OrderId == orderId);
        Assert.DoesNotContain(outboxMessages, message =>
            message.Deserialize() is PaymentCapturedV1 captured && captured.OrderId == orderId);
    }
}