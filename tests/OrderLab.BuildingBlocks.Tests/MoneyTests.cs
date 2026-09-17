using OrderLab.BuildingBlocks.Domain;

namespace OrderLab.BuildingBlocks.Tests;

public sealed class MoneyTests
{
    [Fact]
    public void Constructor_rejects_negative_amount()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Money(-1m, "USD"));
    }

    [Fact]
    public void Constructor_normalizes_currency()
    {
        var money = new Money(10m, " usd ");

        Assert.Equal("USD", money.Currency);
    }

    [Fact]
    public void Add_rejects_different_currencies()
    {
        var usd = new Money(10m, "USD");
        var vnd = new Money(10m, "VND");

        Assert.Throws<InvalidOperationException>(() => usd.Add(vnd));
    }

    [Fact]
    public void Multiply_rejects_non_positive_quantity()
    {
        var money = new Money(10m, "USD");

        Assert.Throws<ArgumentOutOfRangeException>(() => money.Multiply(0));
    }
}