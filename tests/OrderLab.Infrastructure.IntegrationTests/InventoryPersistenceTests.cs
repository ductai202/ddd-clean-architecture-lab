using Microsoft.EntityFrameworkCore;
using OrderLab.Inventory.Application.Reservations;
using OrderLab.Inventory.Contracts.Events;
using OrderLab.Inventory.Domain.Stock;
using OrderLab.Inventory.Infrastructure.Consumers;
using OrderLab.Inventory.Infrastructure.Persistence;
using OrderLab.Payment.Contracts.Events;

namespace OrderLab.Infrastructure.IntegrationTests;

public sealed class InventoryPersistenceTests
{
    [Fact]
    public async Task Inventory_context_persists_and_reloads_available_stock_and_reservations()
    {
        var options = PostgreSqlFixture.CreateOptions<InventoryDbContext>();
        await PostgreSqlFixture.EnsureInventorySchema();
        var stockItem = StockItem.Create($"SKU-{Guid.NewGuid():N}", 5);
        var reservation = stockItem.Reserve(Guid.NewGuid(), 2);

        await using (var writeDatabase = new InventoryDbContext(options))
        {
            writeDatabase.StockItems.Add(stockItem);
            await writeDatabase.SaveChangesAsync();
        }

        await using var readDatabase = new InventoryDbContext(options);
        var reloaded = await readDatabase.StockItems
            .Include(candidate => candidate.Reservations)
            .SingleAsync(candidate => candidate.Id == stockItem.Id);

        Assert.Equal(3, reloaded.AvailableQuantity);
        Assert.Equal(reservation.Id, Assert.Single(reloaded.Reservations).Id);
    }

    [Fact]
    public async Task Reservation_handler_stages_stock_change_and_outbox_message_in_one_context()
    {
        var options = PostgreSqlFixture.CreateOptions<InventoryDbContext>();
        await PostgreSqlFixture.EnsureInventorySchema();
        var stockItem = StockItem.Create($"SKU-{Guid.NewGuid():N}", 5);
        var orderId = Guid.NewGuid();

        await using (var database = new InventoryDbContext(options))
        {
            database.StockItems.Add(stockItem);
            await database.SaveChangesAsync();
        }

        await using (var database = new InventoryDbContext(options))
        {
            var handler = new ReserveStockHandler(
                new StockItemRepository(database),
                new InventoryIntegrationEventOutbox(database));

            await handler.Handle(
                new ReserveStockCommand(orderId, stockItem.Sku, 2),
                CancellationToken.None);
            await database.SaveChangesAsync();
        }

        await using var readDatabase = new InventoryDbContext(options);
        var reloadedStockItem = await readDatabase.StockItems.SingleAsync(candidate => candidate.Id == stockItem.Id);
        var persistedEvents = await readDatabase.OutboxMessages.ToListAsync();
        var persistedEvent = Assert.Single(persistedEvents, message =>
            message.Deserialize() is StockReservedV1 integrationEvent &&
            integrationEvent.OrderId == orderId);

        Assert.Equal(3, reloadedStockItem.AvailableQuantity);
        Assert.IsType<StockReservedV1>(persistedEvent.Deserialize());
    }

    [Fact]
    public async Task Payment_authorized_consumer_reserves_stock_and_commits_inventory_owned_messages()
    {
        var options = PostgreSqlFixture.CreateOptions<InventoryDbContext>();
        await PostgreSqlFixture.EnsureInventorySchema();
        var stockItem = StockItem.Create($"SKU-{Guid.NewGuid():N}", 5);
        var integrationEvent = new PaymentAuthorizedV1(
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            Guid.NewGuid(),
            Guid.NewGuid(),
            "provider-attempt",
            [new AuthorizedOrderItemV1(stockItem.Sku, 2)]);

        await using (var database = new InventoryDbContext(options))
        {
            database.StockItems.Add(stockItem);
            await database.SaveChangesAsync();
        }

        await using (var database = new InventoryDbContext(options))
        {
            var consumer = new PaymentAuthorizedConsumer(database);
            await consumer.Handle(integrationEvent, CancellationToken.None);
        }

        await using var readDatabase = new InventoryDbContext(options);
        Assert.Equal(3, (await readDatabase.StockItems.SingleAsync(item => item.Id == stockItem.Id)).AvailableQuantity);
        Assert.Single(await readDatabase.InboxMessages.Where(message => message.EventId == integrationEvent.EventId).ToListAsync());
        var messages = await readDatabase.OutboxMessages.ToListAsync();
        Assert.Single(messages, message => message.Deserialize() is StockReservedV1 reservation &&
            reservation.OrderId == integrationEvent.OrderId && reservation.Sku == stockItem.Sku);
    }

    [Fact]
    public async Task Payment_authorized_consumer_normalizes_duplicate_sku_lines_before_reserving()
    {
        var options = PostgreSqlFixture.CreateOptions<InventoryDbContext>();
        await PostgreSqlFixture.EnsureInventorySchema();
        var stockItem = StockItem.Create($"SKU-{Guid.NewGuid():N}", 5);
        var integrationEvent = new PaymentAuthorizedV1(
            Guid.NewGuid(), DateTimeOffset.UtcNow, Guid.NewGuid(), Guid.NewGuid(), "provider-attempt",
            [new AuthorizedOrderItemV1(stockItem.Sku, 1), new AuthorizedOrderItemV1(stockItem.Sku, 2)]);

        await using (var database = new InventoryDbContext(options))
        {
            database.StockItems.Add(stockItem);
            await database.SaveChangesAsync();
        }
        await using (var database = new InventoryDbContext(options))
        {
            await new PaymentAuthorizedConsumer(database).Handle(integrationEvent, CancellationToken.None);
        }

        await using var readDatabase = new InventoryDbContext(options);
        Assert.Equal(2, (await readDatabase.StockItems.SingleAsync(item => item.Id == stockItem.Id)).AvailableQuantity);
        var messages = await readDatabase.OutboxMessages.ToListAsync();
        Assert.Single(messages, message => message.Deserialize() is StockReservedV1 reservation &&
            reservation.OrderId == integrationEvent.OrderId && reservation.Quantity == 3);
    }

    [Fact]
    public async Task Payment_void_consumer_releases_all_active_order_reservations()
    {
        var options = PostgreSqlFixture.CreateOptions<InventoryDbContext>();
        await PostgreSqlFixture.EnsureInventorySchema();
        var orderId = Guid.NewGuid();
        var stockItem = StockItem.Create($"SKU-{Guid.NewGuid():N}", 5);
        stockItem.Reserve(orderId, 2);
        var voided = new PaymentVoidedV1(Guid.NewGuid(), DateTimeOffset.UtcNow, Guid.NewGuid(), orderId);

        await using (var database = new InventoryDbContext(options))
        {
            database.StockItems.Add(stockItem);
            await database.SaveChangesAsync();
        }
        await using (var database = new InventoryDbContext(options))
        {
            await new PaymentVoidedConsumer(database).Handle(voided, CancellationToken.None);
        }

        await using var readDatabase = new InventoryDbContext(options);
        var reloaded = await readDatabase.StockItems.Include(item => item.Reservations)
            .SingleAsync(item => item.Id == stockItem.Id);
        Assert.Equal(5, reloaded.AvailableQuantity);
        Assert.True(reloaded.Reservations.Single().IsReleased);
        Assert.Single(await readDatabase.InboxMessages.Where(message => message.EventId == voided.EventId).ToListAsync());
        var messages = await readDatabase.OutboxMessages.ToListAsync();
        Assert.Contains(messages, message => message.Deserialize() is StockReleasedV1 released && released.OrderId == orderId);
    }
}