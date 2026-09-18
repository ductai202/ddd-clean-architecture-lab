using System.Security.Claims;
using OrderLab.Api.Authorization;
using OrderLab.Api.Middleware;
using OrderLab.Ordering.Application.Auditing;
using OrderLab.Ordering.Infrastructure.Persistence;

namespace OrderLab.Api.Endpoints.Orders;

public static class FulfillmentEndpoints
{
    public static IEndpointRouteBuilder MapFulfillmentEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/orders/{orderId:guid}/fulfillment/start", async (
            Guid orderId,
            OrderingDbContext database,
            IAuditWriter auditWriter,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var order = await database.Orders.FindAsync([orderId], cancellationToken);
            if (order is null) return Results.NotFound();
            order.StartFulfillment();
            auditWriter.Record("order.fulfillment.started", ActorId(httpContext), ActorRole(httpContext), orderId, CorrelationIdMiddleware.Get(httpContext));
            await database.SaveChangesAsync(cancellationToken);
            return Results.Accepted($"/orders/{orderId}");
        }).RequireAuthorization(OrderLabPolicies.Operator);

        endpoints.MapPost("/orders/{orderId:guid}/fulfillment/ship", async (
            Guid orderId,
            OrderingDbContext database,
            IAuditWriter auditWriter,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            var order = await database.Orders.FindAsync([orderId], cancellationToken);
            if (order is null) return Results.NotFound();
            order.Ship();
            auditWriter.Record("order.fulfillment.shipped", ActorId(httpContext), ActorRole(httpContext), orderId, CorrelationIdMiddleware.Get(httpContext));
            await database.SaveChangesAsync(cancellationToken);
            return Results.Accepted($"/orders/{orderId}");
        }).RequireAuthorization(OrderLabPolicies.Operator);

        return endpoints;
    }

    private static string ActorId(HttpContext context) => context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown";

    private static string ActorRole(HttpContext context) => context.User.FindFirstValue(ClaimTypes.Role) ?? "unknown";
}
