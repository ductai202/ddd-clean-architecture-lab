namespace OrderLab.Ordering.Application.PlaceOrder;

public sealed class ProductUnavailableException(string sku) : Exception($"Sellable product '{sku}' was not found.")
{
    public string Sku { get; } = sku;
}