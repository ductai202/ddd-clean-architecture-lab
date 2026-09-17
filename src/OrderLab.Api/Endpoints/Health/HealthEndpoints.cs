using Microsoft.EntityFrameworkCore;
using OrderLab.Catalog.Infrastructure.Persistence;

namespace OrderLab.Api.Endpoints.Health;

public static class HealthEndpoints
{
    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/health/live", () => Results.Ok(new { status = "live" }));
        endpoints.MapGet("/health/ready", async (CatalogDbContext database, CancellationToken cancellationToken) =>
        {
            if (!await database.Database.CanConnectAsync(cancellationToken))
            {
                return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "PostgreSQL is unavailable.");
            }

            return Results.Ok(new { status = "ready" });
        });
        return endpoints;
    }
}