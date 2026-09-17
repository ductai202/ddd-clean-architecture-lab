using OrderLab.BuildingBlocks.Domain;
using OrderLab.Catalog.Domain.Products;
using OrderLab.Catalog.Infrastructure.Persistence;

namespace OrderLab.Infrastructure.IntegrationTests;

public sealed class CatalogPersistenceTests
{
    [Fact]
    public async Task Snapshot_reader_returns_only_sellable_products()
    {
        var options = PostgreSqlFixture.CreateOptions<CatalogDbContext>();
        await PostgreSqlFixture.EnsureCatalogSchema();
        await using var database = new CatalogDbContext(options);

        var sellableSku = $"SKU-SELLABLE-{Guid.NewGuid():N}";
        var discontinuedSku = $"SKU-DISCONTINUED-{Guid.NewGuid():N}";
        var sellable = Product.Create(sellableSku, "Keyboard", new Money(50m, "USD"));
        var discontinued = Product.Create(discontinuedSku, "Legacy keyboard", new Money(10m, "USD"));
        discontinued.Discontinue();
        database.Products.AddRange(sellable, discontinued);
        await database.SaveChangesAsync();

        var reader = new ProductSnapshotReader(database);
        var snapshots = await reader.GetSellableProducts([sellableSku, discontinuedSku], CancellationToken.None);

        var snapshot = Assert.Single(snapshots);
        Assert.Equal(sellableSku, snapshot.Sku);
        Assert.Equal(50m, snapshot.UnitPrice);
    }
}