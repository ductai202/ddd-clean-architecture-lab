using Microsoft.EntityFrameworkCore;
using OrderLab.Api.Diagnostics;
using OrderLab.Catalog.Infrastructure.Persistence;
using OrderLab.Inventory.Infrastructure.Persistence;
using OrderLab.Ordering.Infrastructure.Persistence;
using OrderLab.Payment.Infrastructure.Persistence;

namespace OrderLab.Api.Endpoints.Health;

public static class HealthEndpoints
{
    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/health/live", () => Results.Ok(new { status = "live" }));
        endpoints.MapGet("/health/ready", async (
            CatalogDbContext catalog,
            OrderingDbContext ordering,
            PaymentDbContext payment,
            InventoryDbContext inventory,
            WorkerHealthState workerHealth,
            CancellationToken cancellationToken) =>
        {
            var checks = await Task.WhenAll(
                Check("catalog", catalog, cancellationToken),
                Check("ordering", ordering, cancellationToken),
                Check("payment", payment, cancellationToken),
                Check("inventory", inventory, cancellationToken));
            var contexts = checks.ToDictionary(item => item.Name, item => item.IsHealthy);
            var isReady = checks.All(item => item.IsHealthy);
            var worker = workerHealth.Snapshot(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(2));

            return isReady
                ? Results.Ok(new { status = "ready", contexts, worker })
                : Results.Json(new { status = "not_ready", contexts, worker }, statusCode: StatusCodes.Status503ServiceUnavailable);
        });
        return endpoints;
    }

    private static async Task<ContextHealth> Check(string name, DbContext database, CancellationToken cancellationToken)
    {
        try
        {
            return new ContextHealth(name, await database.Database.CanConnectAsync(cancellationToken));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return new ContextHealth(name, false);
        }
    }

    private sealed record ContextHealth(string Name, bool IsHealthy);
}