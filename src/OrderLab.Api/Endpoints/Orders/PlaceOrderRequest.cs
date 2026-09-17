namespace OrderLab.Api.Endpoints.Orders;

public sealed record PlaceOrderRequest(
    Guid CustomerId,
    string PaymentToken,
    IReadOnlyCollection<PlaceOrderRequestItem> Items);

public sealed record PlaceOrderRequestItem(string Sku, int Quantity);

public sealed record PlaceOrderResponse(Guid OrderId);