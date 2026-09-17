using OrderLab.BuildingBlocks.Domain;
using OrderLab.Catalog.Domain.Products;

namespace OrderLab.Catalog.Domain.Tests;

public sealed class ProductTests
{
    [Fact]
    public void Create_rejects_empty_sku()
    {
        Assert.Throws<ArgumentException>(() =>
            Product.Create(" ", "Keyboard", new Money(50m, "USD")));
    }

    [Fact]
    public void Create_rejects_empty_name()
    {
        Assert.Throws<ArgumentException>(() =>
            Product.Create("SKU-KEYBOARD", " ", new Money(50m, "USD")));
    }

    [Fact]
    public void Discontinue_makes_product_not_sellable()
    {
        var product = Product.Create("SKU-KEYBOARD", "Keyboard", new Money(50m, "USD"));

        product.Discontinue();

        Assert.False(product.IsSellable);
    }

    [Fact]
    public void Resume_selling_makes_discontinued_product_sellable()
    {
        var product = Product.Create("SKU-KEYBOARD", "Keyboard", new Money(50m, "USD"));
        product.Discontinue();

        product.ResumeSelling();

        Assert.True(product.IsSellable);
    }
}