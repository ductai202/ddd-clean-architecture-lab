using Microsoft.EntityFrameworkCore;
using OrderLab.Inventory.Domain.Stock;
using OrderLab.Inventory.Infrastructure.Persistence;

namespace OrderLab.Infrastructure.IntegrationTests;

public sealed class InventoryConcurrencyTests
{
    [Fact]
    public async Task Concurrent_reservations_for_the_final_unit_allow_exactly_one_success()
    {
        var options = PostgreSqlFixture.CreateOptions<InventoryDbContext>();
        await PostgreSqlFixture.EnsureInventorySchema();
        var stockItem = StockItem.Create($"SKU-{Guid.NewGuid():N}", 1);

        await using (var seedDatabase = new InventoryDbContext(options))
        {
            seedDatabase.StockItems.Add(stockItem);
            await seedDatabase.SaveChangesAsync();
        }

        await using var firstDatabase = new InventoryDbContext(options);
        await using var secondDatabase = new InventoryDbContext(options);
        var firstStockItem = await firstDatabase.StockItems
            .Include(candidate => candidate.Reservations)
            .SingleAsync(candidate => candidate.Id == stockItem.Id);
        var secondStockItem = await secondDatabase.StockItems
            .Include(candidate => candidate.Reservations)
            .SingleAsync(candidate => candidate.Id == stockItem.Id);

        Assert.Equal(0, firstStockItem.Version);
        Assert.Equal(0, secondStockItem.Version);

        firstStockItem.Reserve(Guid.NewGuid(), 1);
        secondStockItem.Reserve(Guid.NewGuid(), 1);

        await firstDatabase.SaveChangesAsync();
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => secondDatabase.SaveChangesAsync());

        await using var verificationDatabase = new InventoryDbContext(options);
        var persistedStockItem = await verificationDatabase.StockItems.SingleAsync(candidate => candidate.Id == stockItem.Id);
        Assert.Equal(0, persistedStockItem.AvailableQuantity);
    }
}