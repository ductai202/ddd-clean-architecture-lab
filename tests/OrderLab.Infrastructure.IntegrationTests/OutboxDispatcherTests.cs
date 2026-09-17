using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using OrderLab.Api.Workers;
using OrderLab.BuildingBlocks.Messaging;
using OrderLab.BuildingBlocks.Outbox;
using OrderLab.Ordering.Contracts.Events;
using OrderLab.Ordering.Infrastructure.Persistence;
using OrderLab.Payment.Contracts.Events;
using OrderLab.Payment.Application.Providers;
using OrderLab.Payment.Infrastructure.Consumers;
using OrderLab.Payment.Infrastructure.Persistence;
using OrderLab.Payment.Infrastructure.Providers;
using OrderLab.Inventory.Infrastructure.Consumers;
using OrderLab.Inventory.Infrastructure.Persistence;
using OrderLab.Inventory.Domain.Stock;

namespace OrderLab.Infrastructure.IntegrationTests;

public sealed class OutboxDispatcherTests
{
    [Fact]
    public async Task Router_dispatches_an_event_to_every_registered_handler()
    {
        var services = new ServiceCollection();
        services.AddScoped<IntegrationEventRouter>();
        services.AddScoped<InvocationLog>();
        services.AddScoped<IIntegrationEventHandler<FanOutIntegrationEvent>, FirstTestEventHandler>();
        services.AddScoped<IIntegrationEventHandler<FanOutIntegrationEvent>, SecondTestEventHandler>();
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();

        await scope.ServiceProvider.GetRequiredService<IntegrationEventRouter>().Dispatch(
            new FanOutIntegrationEvent(Guid.NewGuid(), DateTimeOffset.UtcNow),
            CancellationToken.None);

        Assert.Equal(2, scope.ServiceProvider.GetRequiredService<InvocationLog>().Count);
    }

    [Fact]
    public async Task Dispatching_the_same_event_twice_creates_one_business_effect_and_one_inbox_record()
    {
        var options = PostgreSqlFixture.CreateOptions<OrderingDbContext>();
        await ResetReliableMessageState(options);
        var eventId = Guid.NewGuid();
        await SeedOutboxMessage(options, new TestIntegrationEvent(eventId, DateTimeOffset.UtcNow, "once"));

        var services = CreateServices(options, failFirstAttempt: false);
        await DispatchUntilIdle(services);
        await SeedOutboxMessage(options, new TestIntegrationEvent(eventId, DateTimeOffset.UtcNow, "duplicate"));
        await DispatchUntilIdle(services);

        await using var database = new OrderingDbContext(options);
        Assert.Equal(1, await database.DispatchReceipts.CountAsync(receipt => receipt.EventId == eventId));
        Assert.Equal(1, await database.InboxMessages.CountAsync(message => message.EventId == eventId));
    }

    [Fact]
    public async Task Failed_handler_keeps_message_with_retry_metadata()
    {
        var options = PostgreSqlFixture.CreateOptions<OrderingDbContext>();
        await ResetReliableMessageState(options);
        var eventId = Guid.NewGuid();
        await SeedOutboxMessage(options, new TestIntegrationEvent(eventId, DateTimeOffset.UtcNow, "retry"));

        var services = CreateServices(options, failFirstAttempt: true);
        await DispatchUntilIdle(services);

        await using var database = new OrderingDbContext(options);
        var message = await database.OutboxMessages.SingleAsync(item => item.EventId == eventId);
        Assert.Equal(1, message.AttemptCount);
        Assert.Null(message.ProcessedAt);
        Assert.NotNull(message.LastError);
        Assert.True(message.NextAttemptAt > DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task Repeated_handler_failures_mark_message_as_terminally_failed()
    {
        var options = PostgreSqlFixture.CreateOptions<OrderingDbContext>();
        await ResetReliableMessageState(options);
        var eventId = Guid.NewGuid();
        await SeedOutboxMessage(options, new TestIntegrationEvent(eventId, DateTimeOffset.UtcNow, "terminal-failure"));

        var services = CreateServices(options, failFirstAttempt: true);
        for (var attempt = 0; attempt < 3; attempt++)
        {
            await DispatchUntilIdle(services);
            await using var retryDatabase = new OrderingDbContext(options);
            var retryMessage = await retryDatabase.OutboxMessages.SingleAsync(message => message.EventId == eventId);
            if (retryMessage.FailedAt is null)
            {
                retryMessage.ScheduleRetry(DateTimeOffset.UtcNow.AddMinutes(-1), "Retry immediately in this test.");
                await retryDatabase.SaveChangesAsync();
                services.GetRequiredService<HandlerBehavior>().FailFirstAttempt = true;
            }
        }

        await using var database = new OrderingDbContext(options);
        var message = await database.OutboxMessages.SingleAsync(item => item.EventId == eventId);
        Assert.Equal(3, message.AttemptCount);
        Assert.NotNull(message.FailedAt);
        Assert.Null(message.ProcessedAt);
    }

    [Fact]
    public async Task Dispatching_order_placed_creates_payment_effect_in_payment_owned_transaction()
    {
        var orderingOptions = PostgreSqlFixture.CreateOptions<OrderingDbContext>();
        var paymentOptions = PostgreSqlFixture.CreateOptions<PaymentDbContext>();
        await ResetReliableMessageState(orderingOptions);
        await PostgreSqlFixture.EnsurePaymentSchema();
        var integrationEvent = new OrderPlacedV1(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            Guid.NewGuid(),
            100m,
            "USD",
            "card-ok",
            []);
        await SeedOutboxMessage(orderingOptions, integrationEvent);

        var services = CreateWorkflowServices(orderingOptions, paymentOptions);
        await DispatchUntilIdle(services);

        await using var orderingDatabase = new OrderingDbContext(orderingOptions);
        var dispatchedMessage = await orderingDatabase.OutboxMessages.SingleAsync(
            message => message.EventId == integrationEvent.EventId);
        await using var paymentDatabase = new PaymentDbContext(paymentOptions);

        Assert.NotNull(dispatchedMessage.ProcessedAt);
        Assert.Single(await paymentDatabase.Payments
            .Where(payment => payment.OrderId == integrationEvent.OrderId)
            .ToListAsync());
        Assert.Single(await paymentDatabase.InboxMessages
            .Where(message => message.EventId == integrationEvent.EventId)
            .ToListAsync());
        var paymentOutboxMessages = await paymentDatabase.OutboxMessages.ToListAsync();
        Assert.Single(paymentOutboxMessages, message =>
            message.Deserialize() is PaymentAuthorizedV1 paymentAuthorized &&
            paymentAuthorized.OrderId == integrationEvent.OrderId);
    }

    [Fact]
    public async Task Dispatching_payment_authorized_reserves_inventory_in_inventory_owned_transaction()
    {
        var orderingOptions = PostgreSqlFixture.CreateOptions<OrderingDbContext>();
        var paymentOptions = PostgreSqlFixture.CreateOptions<PaymentDbContext>();
        var inventoryOptions = PostgreSqlFixture.CreateOptions<InventoryDbContext>();
        await ResetReliableMessageState(orderingOptions);
        await PostgreSqlFixture.EnsurePaymentSchema();
        await ResetPaymentReliableMessageState(paymentOptions);
        await PostgreSqlFixture.EnsureInventorySchema();
        var stockItem = StockItem.Create($"SKU-{Guid.NewGuid():N}", 5);
        var integrationEvent = new PaymentAuthorizedV1(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            Guid.NewGuid(),
            Guid.NewGuid(),
            "provider-attempt",
            [new AuthorizedOrderItemV1(stockItem.Sku, 2)]);

        await using (var inventoryDatabase = new InventoryDbContext(inventoryOptions))
        {
            inventoryDatabase.StockItems.Add(stockItem);
            await inventoryDatabase.SaveChangesAsync();
        }
        await SeedPaymentOutboxMessage(paymentOptions, integrationEvent);

        var services = CreatePaymentWorkflowServices(paymentOptions, inventoryOptions);
        await DispatchPaymentUntilIdle(services);

        await using var paymentDatabase = new PaymentDbContext(paymentOptions);
        var dispatchedMessage = await paymentDatabase.OutboxMessages.SingleAsync(
            message => message.EventId == integrationEvent.EventId);
        await using var inventoryReadDatabase = new InventoryDbContext(inventoryOptions);

        Assert.NotNull(dispatchedMessage.ProcessedAt);
        Assert.Equal(3, (await inventoryReadDatabase.StockItems.SingleAsync(item => item.Id == stockItem.Id)).AvailableQuantity);
        Assert.Single(await inventoryReadDatabase.InboxMessages
            .Where(message => message.EventId == integrationEvent.EventId)
            .ToListAsync());
    }

    private static ServiceProvider CreateServices(DbContextOptions<OrderingDbContext> options, bool failFirstAttempt)
    {
        var services = new ServiceCollection();
        services.AddDbContext<OrderingDbContext>(builder => builder.UseNpgsql(options.Extensions.OfType<Microsoft.EntityFrameworkCore.Infrastructure.RelationalOptionsExtension>().First().ConnectionString));
        services.AddScoped<IntegrationEventRouter>();
        services.AddScoped<OutboxDispatcher>();
        services.AddScoped<IIntegrationEventHandler<TestIntegrationEvent>, TestIntegrationEventHandler>();
        services.AddSingleton(new HandlerBehavior(failFirstAttempt));
        return services.BuildServiceProvider();
    }

    private static ServiceProvider CreateWorkflowServices(
        DbContextOptions<OrderingDbContext> orderingOptions,
        DbContextOptions<PaymentDbContext> paymentOptions)
    {
        var services = new ServiceCollection();
        services.AddDbContext<OrderingDbContext>(builder => builder.UseNpgsql(
            orderingOptions.Extensions.OfType<Microsoft.EntityFrameworkCore.Infrastructure.RelationalOptionsExtension>()
                .First().ConnectionString));
        services.AddDbContext<PaymentDbContext>(builder => builder.UseNpgsql(
            paymentOptions.Extensions.OfType<Microsoft.EntityFrameworkCore.Infrastructure.RelationalOptionsExtension>()
                .First().ConnectionString));
        services.AddScoped<IntegrationEventRouter>();
        services.AddScoped<OutboxDispatcher>();
        services.AddScoped<IIntegrationEventHandler<OrderPlacedV1>, OrderPlacedConsumer>();
        services.AddScoped<IPaymentProvider, DeterministicPaymentProvider>();
        return services.BuildServiceProvider();
    }

    private static ServiceProvider CreatePaymentWorkflowServices(
        DbContextOptions<PaymentDbContext> paymentOptions,
        DbContextOptions<InventoryDbContext> inventoryOptions)
    {
        var services = new ServiceCollection();
        services.AddDbContext<PaymentDbContext>(builder => builder.UseNpgsql(
            paymentOptions.Extensions.OfType<Microsoft.EntityFrameworkCore.Infrastructure.RelationalOptionsExtension>()
                .First().ConnectionString));
        services.AddDbContext<InventoryDbContext>(builder => builder.UseNpgsql(
            inventoryOptions.Extensions.OfType<Microsoft.EntityFrameworkCore.Infrastructure.RelationalOptionsExtension>()
                .First().ConnectionString));
        services.AddScoped<IntegrationEventRouter>();
        services.AddScoped<PaymentOutboxDispatcher>();
        services.AddScoped<IIntegrationEventHandler<PaymentAuthorizedV1>, PaymentAuthorizedConsumer>();
        return services.BuildServiceProvider();
    }

    private static async Task SeedOutboxMessage(DbContextOptions<OrderingDbContext> options, IntegrationEvent integrationEvent)
    {
        await using var database = new OrderingDbContext(options);
        await database.Database.EnsureCreatedAsync();
        database.OutboxMessages.Add(OutboxMessage.Create(integrationEvent));
        await database.SaveChangesAsync();
    }

    private static async Task SeedPaymentOutboxMessage(
        DbContextOptions<PaymentDbContext> options,
        IntegrationEvent integrationEvent)
    {
        await using var database = new PaymentDbContext(options);
        database.OutboxMessages.Add(OutboxMessage.Create(integrationEvent));
        await database.SaveChangesAsync();
    }

    private static async Task ResetReliableMessageState(DbContextOptions<OrderingDbContext> options)
    {
        await PostgreSqlFixture.EnsureOrderingSchema();
        await using var database = new OrderingDbContext(options);
        await database.Database.ExecuteSqlRawAsync("""
            TRUNCATE TABLE ordering.dispatch_receipts, ordering.inbox_messages, ordering.outbox_messages
            """);
    }

    private static async Task ResetPaymentReliableMessageState(DbContextOptions<PaymentDbContext> options)
    {
        await using var database = new PaymentDbContext(options);
        await database.Database.ExecuteSqlRawAsync("""
            TRUNCATE TABLE payment.inbox_messages, payment.outbox_messages
            """);
    }

    private static async Task DispatchUntilIdle(ServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var dispatcher = scope.ServiceProvider.GetRequiredService<OutboxDispatcher>();
        await dispatcher.DispatchPendingMessages(CancellationToken.None);
    }

    private static async Task DispatchPaymentUntilIdle(ServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var dispatcher = scope.ServiceProvider.GetRequiredService<PaymentOutboxDispatcher>();
        await dispatcher.DispatchPendingMessages(CancellationToken.None);
    }

    private sealed record FanOutIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt)
        : IntegrationEvent(EventId, OccurredAt);

    private sealed class InvocationLog
    {
        public int Count { get; set; }
    }

    private sealed class FirstTestEventHandler(InvocationLog invocationLog)
        : IIntegrationEventHandler<FanOutIntegrationEvent>
    {
        public Task Handle(FanOutIntegrationEvent integrationEvent, CancellationToken cancellationToken)
        {
            invocationLog.Count++;
            return Task.CompletedTask;
        }
    }

    private sealed class SecondTestEventHandler(InvocationLog invocationLog)
        : IIntegrationEventHandler<FanOutIntegrationEvent>
    {
        public Task Handle(FanOutIntegrationEvent integrationEvent, CancellationToken cancellationToken)
        {
            invocationLog.Count++;
            return Task.CompletedTask;
        }
    }

    public sealed record TestIntegrationEvent(Guid EventId, DateTimeOffset OccurredAt, string Value)
        : IntegrationEvent(EventId, OccurredAt);

    private sealed class HandlerBehavior(bool failFirstAttempt)
    {
        public bool FailFirstAttempt { get; set; } = failFirstAttempt;
    }

    private sealed class TestIntegrationEventHandler(OrderingDbContext database, HandlerBehavior behavior)
        : IIntegrationEventHandler<TestIntegrationEvent>
    {
        private const string ConsumerName = "TestIntegrationEventHandler";

        public async Task Handle(TestIntegrationEvent integrationEvent, CancellationToken cancellationToken)
        {
            if (await database.InboxMessages.AnyAsync(
                    message => message.EventId == integrationEvent.EventId && message.Consumer == ConsumerName,
                    cancellationToken))
            {
                return;
            }

            if (behavior.FailFirstAttempt)
            {
                behavior.FailFirstAttempt = false;
                throw new InvalidOperationException("A controlled handler failure.");
            }

            database.DispatchReceipts.Add(new DispatchReceipt(integrationEvent.EventId));
            database.InboxMessages.Add(new InboxMessage(
                integrationEvent.EventId,
                ConsumerName,
                DateTimeOffset.UtcNow));
        }
    }
}