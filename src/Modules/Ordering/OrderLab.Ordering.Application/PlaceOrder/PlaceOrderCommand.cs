namespace OrderLab.Ordering.Application.PlaceOrder;

public sealed record PlaceOrderCommand(
    Guid CustomerId,
    string PaymentToken,
    string IdempotencyKey,
    IReadOnlyCollection<PlaceOrderItem> Items);

public sealed record PlaceOrderItem(string Sku, int Quantity);