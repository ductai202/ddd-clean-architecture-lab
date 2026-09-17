namespace OrderLab.Ordering.Application.PlaceOrder;

public sealed class CatalogUnavailableException : Exception
{
    public CatalogUnavailableException()
        : base("Catalog is unavailable.")
    {
    }
}