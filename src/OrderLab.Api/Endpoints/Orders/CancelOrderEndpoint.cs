using OrderLab.Ordering.Application.CancelOrder;
using OrderLab.Ordering.Infrastructure.Persistence;

namespace OrderLab.Api.Endpoints.Orders;

public static class CancelOrderEndpoint
{
    public static IEndpointRouteBuilder MapCancelOrderEndpoint(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/orders/{orderId:guid}/cancel", async (
            Guid orderId,
            CancelOrderHandler handler,
            OrderingDbContext database,
            CancellationToken cancellationToken) =>
        {
            await handler.Handle(new CancelOrderCommand(orderId), cancellationToken);
            await database.SaveChangesAsync(cancellationToken);
            return Results.Accepted($"/orders/{orderId}");
        });

        return endpoints;
    }
}