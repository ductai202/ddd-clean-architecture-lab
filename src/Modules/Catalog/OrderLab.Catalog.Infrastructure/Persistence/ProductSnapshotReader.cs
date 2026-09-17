using Microsoft.EntityFrameworkCore;
using OrderLab.Catalog.Application.Products;
using OrderLab.Catalog.Contracts;

namespace OrderLab.Catalog.Infrastructure.Persistence;

public sealed class ProductSnapshotReader(CatalogDbContext database) : IProductSnapshotReader
{
    public async Task<IReadOnlyList<ProductSnapshot>> GetSellableProducts(
        IReadOnlyCollection<string> skus,
        CancellationToken cancellationToken)
    {
        var requestedSkus = skus.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return await database.Products
            .AsNoTracking()
            .Where(product => product.IsSellable && requestedSkus.Contains(product.Sku))
            .Select(product => new ProductSnapshot(
                product.Id.Value,
                product.Sku,
                product.Name,
                product.Price.Amount,
                product.Price.Currency))
            .ToListAsync(cancellationToken);
    }
}