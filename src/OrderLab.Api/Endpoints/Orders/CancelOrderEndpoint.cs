using System.Security.Claims;
using OrderLab.Ordering.Application.Auditing;
using OrderLab.Ordering.Application.CancelOrder;
using OrderLab.Ordering.Infrastructure.Persistence;
using OrderLab.Api.Authorization;

namespace OrderLab.Api.Endpoints.Orders;

public static class CancelOrderEndpoint
{
    public static IEndpointRouteBuilder MapCancelOrderEndpoint(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/orders/{orderId:guid}/cancel", async (
            Guid orderId,
            CancelOrderHandler handler,
            OrderingDbContext database,
            IAuditWriter auditWriter,
            HttpContext httpContext,
            CancellationToken cancellationToken) =>
        {
            await handler.Handle(new CancelOrderCommand(orderId), cancellationToken);
            auditWriter.Record(
                "order.cancel.requested",
                httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown",
                httpContext.User.FindFirstValue(ClaimTypes.Role) ?? "unknown",
                orderId,
                Middleware.CorrelationIdMiddleware.Get(httpContext));
            await database.SaveChangesAsync(cancellationToken);
            return Results.Accepted($"/orders/{orderId}");
        }).RequireAuthorization(OrderLabPolicies.AuthenticatedActor);

        return endpoints;
    }
}