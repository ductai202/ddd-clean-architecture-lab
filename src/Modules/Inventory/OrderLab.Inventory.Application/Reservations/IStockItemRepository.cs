using OrderLab.Inventory.Domain.Stock;

namespace OrderLab.Inventory.Application.Reservations;

public interface IStockItemRepository
{
    Task<StockItem?> GetBySku(string sku, CancellationToken cancellationToken);
}