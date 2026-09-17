using OrderLab.BuildingBlocks.Domain;

namespace OrderLab.Ordering.Domain.Orders;

public sealed record OrderItemDraft(string Sku, string ProductName, Money UnitPrice, int Quantity);

public sealed record OrderItem
{
    private OrderItem()
    {
        Sku = null!;
        ProductName = null!;
        UnitPrice = null!;
    }

    private OrderItem(string sku, string productName, Money unitPrice, int quantity)
    {
        Sku = sku;
        ProductName = productName;
        UnitPrice = unitPrice;
        Quantity = quantity;
    }

    public string Sku { get; private set; }

    public string ProductName { get; private set; }

    public Money UnitPrice { get; private set; }

    public int Quantity { get; private set; }

    public Money LineTotal => UnitPrice.Multiply(Quantity);

    public static OrderItem FromDraft(OrderItemDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentException.ThrowIfNullOrWhiteSpace(draft.Sku);
        ArgumentException.ThrowIfNullOrWhiteSpace(draft.ProductName);
        ArgumentNullException.ThrowIfNull(draft.UnitPrice);

        if (draft.Quantity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(draft));
        }

        return new OrderItem(
            draft.Sku.Trim(),
            draft.ProductName.Trim(),
            draft.UnitPrice,
            draft.Quantity);
    }
}