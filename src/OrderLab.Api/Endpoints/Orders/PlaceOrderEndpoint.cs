using OrderLab.Ordering.Application.PlaceOrder;

namespace OrderLab.Api.Endpoints.Orders;

public static class PlaceOrderEndpoint
{
    public static IEndpointRouteBuilder MapPlaceOrderEndpoint(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/orders", async (
            PlaceOrderRequest request,
            HttpRequest httpRequest,
            PlaceOrderHandler handler,
            CancellationToken cancellationToken) =>
        {
            if (!httpRequest.Headers.TryGetValue("Idempotency-Key", out var idempotencyKey) ||
                string.IsNullOrWhiteSpace(idempotencyKey))
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Idempotency-Key is required.");
            }

            if (request.Items.Count == 0 || request.Items.Any(item =>
                    string.IsNullOrWhiteSpace(item.Sku) || item.Quantity <= 0))
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Each order item requires a SKU and positive quantity.");
            }

            var orderId = await handler.Handle(new PlaceOrderCommand(
                request.CustomerId,
                request.PaymentToken,
                idempotencyKey.ToString(),
                request.Items.Select(item => new PlaceOrderItem(item.Sku, item.Quantity)).ToArray()),
                cancellationToken);

            return Results.Accepted($"/orders/{orderId}", new PlaceOrderResponse(orderId));
        });

        return endpoints;
    }
}