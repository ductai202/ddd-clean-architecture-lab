using OrderLab.BuildingBlocks.Domain;

namespace OrderLab.Catalog.Domain.Products;

public sealed class Product
{
    private Product()
    {
        Sku = null!;
        Name = null!;
        Price = null!;
    }

    private Product(ProductId id, string sku, string name, Money price)
    {
        Id = id;
        Sku = sku;
        Name = name;
        Price = price;
        IsSellable = true;
    }

    public ProductId Id { get; private set; }

    public string Sku { get; private set; }

    public string Name { get; private set; }

    public Money Price { get; private set; }

    public bool IsSellable { get; private set; }

    public static Product Create(string sku, string name, Money price)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sku);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(price);

        return new Product(ProductId.New(), sku.Trim(), name.Trim(), price);
    }

    public void ChangePrice(Money price)
    {
        ArgumentNullException.ThrowIfNull(price);
        Price = price;
    }

    public void Discontinue() => IsSellable = false;

    public void ResumeSelling() => IsSellable = true;
}