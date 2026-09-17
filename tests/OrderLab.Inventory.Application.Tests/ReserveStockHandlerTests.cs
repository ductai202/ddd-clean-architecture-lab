using OrderLab.BuildingBlocks.Messaging;
using OrderLab.Inventory.Application.Reservations;
using OrderLab.Inventory.Contracts.Events;
using OrderLab.Inventory.Domain.Stock;

namespace OrderLab.Inventory.Application.Tests;

public sealed class ReserveStockHandlerTests
{
    [Fact]
    public async Task Handle_reserves_stock_and_stages_stock_reserved_event()
    {
        var stockItem = StockItem.Create("SKU-KEYBOARD", 5);
        var repository = new FakeStockItemRepository(stockItem);
        var outbox = new FakeIntegrationEventOutbox();
        var handler = new ReserveStockHandler(repository, outbox);
        var orderId = Guid.NewGuid();

        var reservationId = await handler.Handle(
            new ReserveStockCommand(orderId, "SKU-KEYBOARD", 2),
            CancellationToken.None);

        Assert.Equal(3, stockItem.AvailableQuantity);
        var integrationEvent = Assert.IsType<StockReservedV1>(Assert.Single(outbox.Events));
        Assert.Equal(reservationId, integrationEvent.ReservationId);
        Assert.Equal(orderId, integrationEvent.OrderId);
        Assert.Equal("SKU-KEYBOARD", integrationEvent.Sku);
        Assert.Equal(2, integrationEvent.Quantity);
    }

    [Fact]
    public async Task Handle_stages_stock_reservation_rejected_event_when_stock_is_insufficient()
    {
        var stockItem = StockItem.Create("SKU-KEYBOARD", 1);
        var repository = new FakeStockItemRepository(stockItem);
        var outbox = new FakeIntegrationEventOutbox();
        var handler = new ReserveStockHandler(repository, outbox);
        var orderId = Guid.NewGuid();

        Guid? reservationId = await handler.Handle(
            new ReserveStockCommand(orderId, "SKU-KEYBOARD", 2),
            CancellationToken.None);

        Assert.Null(reservationId);
        Assert.Equal(1, stockItem.AvailableQuantity);
        var integrationEvent = Assert.IsType<StockReservationRejectedV1>(Assert.Single(outbox.Events));
        Assert.Equal(orderId, integrationEvent.OrderId);
        Assert.Equal("SKU-KEYBOARD", integrationEvent.Sku);
        Assert.Equal(2, integrationEvent.Quantity);
    }

    [Fact]
    public async Task Handle_does_not_stage_another_event_for_duplicate_order_delivery()
    {
        var stockItem = StockItem.Create("SKU-KEYBOARD", 5);
        var repository = new FakeStockItemRepository(stockItem);
        var outbox = new FakeIntegrationEventOutbox();
        var handler = new ReserveStockHandler(repository, outbox);
        var command = new ReserveStockCommand(Guid.NewGuid(), "SKU-KEYBOARD", 2);

        var initialReservationId = await handler.Handle(command, CancellationToken.None);
        var duplicateReservationId = await handler.Handle(command, CancellationToken.None);

        Assert.Equal(initialReservationId, duplicateReservationId);
        Assert.Equal(3, stockItem.AvailableQuantity);
        Assert.Single(outbox.Events);
    }

    private sealed class FakeStockItemRepository(StockItem stockItem) : IStockItemRepository
    {
        public Task<StockItem?> GetBySku(string sku, CancellationToken cancellationToken) =>
            Task.FromResult<StockItem?>(stockItem.Sku == sku ? stockItem : null);
    }

    private sealed class FakeIntegrationEventOutbox : IIntegrationEventOutbox
    {
        public List<IntegrationEvent> Events { get; } = [];

        public Task Add(IntegrationEvent integrationEvent, CancellationToken cancellationToken)
        {
            Events.Add(integrationEvent);
            return Task.CompletedTask;
        }
    }
}