using System.Security.Claims;
using OrderLab.Ordering.Application.Auditing;
using OrderLab.Ordering.Application.PlaceOrder;
using OrderLab.Ordering.Infrastructure.Persistence;
using OrderLab.Api.Middleware;
using OrderLab.BuildingBlocks.Api;
using OrderLab.Api.Authorization;

namespace OrderLab.Api.Endpoints.Orders;

public static class PlaceOrderEndpoint
{
    public static IEndpointRouteBuilder MapPlaceOrderEndpoint(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/orders", async (
            PlaceOrderRequest request,
            HttpRequest httpRequest,
            PlaceOrderHandler handler,
            IAuditWriter auditWriter,
            OrderingDbContext database,
            CancellationToken cancellationToken) =>
        {
            if (!httpRequest.Headers.TryGetValue("Idempotency-Key", out var idempotencyKey) ||
                string.IsNullOrWhiteSpace(idempotencyKey))
            {
                return Results.BadRequest(new ApiErrorResponse(
                    "IDEMPOTENCY_KEY_REQUIRED",
                    StatusCodes.Status400BadRequest,
                    "Idempotency-Key is required.",
                    CorrelationIdMiddleware.Get(httpRequest.HttpContext)));
            }

            if (request.Items.Count == 0 || request.Items.Any(item =>
                    string.IsNullOrWhiteSpace(item.Sku) || item.Quantity <= 0))
            {
                return Results.BadRequest(new ApiErrorResponse(
                    "INVALID_ORDER_ITEMS",
                    StatusCodes.Status400BadRequest,
                    "Each order item requires a SKU and positive quantity.",
                    CorrelationIdMiddleware.Get(httpRequest.HttpContext),
                    ValidationErrors: [new ApiValidationError("items", ["Each item requires a SKU and positive quantity."])]));
            }

            var orderId = await handler.Handle(new PlaceOrderCommand(
                request.CustomerId,
                request.PaymentToken,
                idempotencyKey.ToString(),
                request.Items.Select(item => new PlaceOrderItem(item.Sku, item.Quantity)).ToArray()),
                cancellationToken);
            auditWriter.Record(
                "order.place.accepted",
                httpRequest.HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown",
                httpRequest.HttpContext.User.FindFirstValue(ClaimTypes.Role) ?? "unknown",
                orderId,
                CorrelationIdMiddleware.Get(httpRequest.HttpContext));
            await database.SaveChangesAsync(cancellationToken);

            return Results.Accepted($"/orders/{orderId}", new PlaceOrderResponse(orderId));
        }).RequireAuthorization(OrderLabPolicies.AuthenticatedActor);

        return endpoints;
    }
}