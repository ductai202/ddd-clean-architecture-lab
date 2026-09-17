using Microsoft.EntityFrameworkCore;
using OrderLab.Inventory.Application.Reservations;
using OrderLab.Inventory.Domain.Stock;

namespace OrderLab.Inventory.Infrastructure.Persistence;

public sealed class StockItemRepository(InventoryDbContext database) : IStockItemRepository
{
    public Task<StockItem?> GetBySku(string sku, CancellationToken cancellationToken) =>
        database.StockItems
            .Include(stockItem => stockItem.Reservations)
            .SingleOrDefaultAsync(stockItem => stockItem.Sku == sku, cancellationToken);
}