namespace OrderLab.Inventory.Domain.Stock;

public sealed class InsufficientStockException : InvalidOperationException
{
    public InsufficientStockException(string sku, int requestedQuantity, int availableQuantity)
        : base($"Stock item '{sku}' has {availableQuantity} available units; {requestedQuantity} were requested.")
    {
    }
}