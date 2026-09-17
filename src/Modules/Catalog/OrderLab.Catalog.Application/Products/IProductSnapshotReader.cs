using OrderLab.Catalog.Contracts;

namespace OrderLab.Catalog.Application.Products;

public interface IProductSnapshotReader
{
    Task<IReadOnlyList<ProductSnapshot>> GetSellableProducts(
        IReadOnlyCollection<string> skus,
        CancellationToken cancellationToken);
}