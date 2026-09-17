using OrderLab.Inventory.Domain.Stock;

namespace OrderLab.Inventory.Domain.Tests;

public sealed class StockItemTests
{
    [Fact]
    public void Reserve_rejects_a_quantity_that_exceeds_available_stock()
    {
        var stockItem = StockItem.Create("SKU-KEYBOARD", 1);

        Assert.Throws<InsufficientStockException>(() => stockItem.Reserve(Guid.NewGuid(), 2));
        Assert.Equal(1, stockItem.AvailableQuantity);
    }

    [Fact]
    public void Reserve_returns_the_existing_reservation_for_a_duplicate_order()
    {
        var stockItem = StockItem.Create("SKU-KEYBOARD", 5);
        var orderId = Guid.NewGuid();

        var initialReservation = stockItem.Reserve(orderId, 2);
        var duplicateReservation = stockItem.Reserve(orderId, 2);

        Assert.Equal(initialReservation.Id, duplicateReservation.Id);
        Assert.Equal(3, stockItem.AvailableQuantity);
    }

    [Fact]
    public void Release_restores_stock_only_once()
    {
        var stockItem = StockItem.Create("SKU-KEYBOARD", 5);
        var reservation = stockItem.Reserve(Guid.NewGuid(), 2);

        stockItem.Release(reservation.Id);
        stockItem.Release(reservation.Id);

        Assert.Equal(5, stockItem.AvailableQuantity);
        Assert.True(reservation.IsReleased);
    }
}