using Microsoft.EntityFrameworkCore;
using OrderLab.Inventory.Infrastructure.Persistence;
using OrderLab.Ordering.Infrastructure.Persistence;
using OrderLab.Payment.Infrastructure.Persistence;

namespace OrderLab.Api.Endpoints.Diagnostics;

public static class DiagnosticEndpoints
{
    public static IEndpointRouteBuilder MapDiagnosticEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/diagnostics/outbox/pending", async (
            OrderingDbContext ordering,
            PaymentDbContext payment,
            InventoryDbContext inventory,
            CancellationToken cancellationToken) =>
        {
            var now = DateTimeOffset.UtcNow;
            var messages = await Task.WhenAll(
                PendingMessages("ordering", ordering.OutboxMessages, now, cancellationToken),
                PendingMessages("payment", payment.OutboxMessages, now, cancellationToken),
                PendingMessages("inventory", inventory.OutboxMessages, now, cancellationToken));
            return Results.Ok(messages.SelectMany(result => result).OrderBy(message => message.NextAttemptAt).Take(100));
        });

        endpoints.MapGet("/diagnostics/outbox/failed", async (
            OrderingDbContext ordering,
            PaymentDbContext payment,
            InventoryDbContext inventory,
            CancellationToken cancellationToken) =>
        {
            var messages = await Task.WhenAll(
                FailedMessages("ordering", ordering.OutboxMessages, cancellationToken),
                FailedMessages("payment", payment.OutboxMessages, cancellationToken),
                FailedMessages("inventory", inventory.OutboxMessages, cancellationToken));
            return Results.Ok(messages.SelectMany(result => result).OrderByDescending(message => message.FailedAt).Take(100));
        });

        endpoints.MapGet("/diagnostics/orders/{orderId:guid}", async (
            Guid orderId,
            OrderingDbContext ordering,
            PaymentDbContext payment,
            CancellationToken cancellationToken) =>
        {
            var order = await ordering.Orders.AsNoTracking().SingleOrDefaultAsync(item => item.Id == orderId, cancellationToken);
            if (order is null) return Results.NotFound();
            var paymentAttempt = await payment.Payments.AsNoTracking().SingleOrDefaultAsync(item => item.OrderId == orderId, cancellationToken);
            var workflow = await payment.ReservationWorkflows.AsNoTracking()
                .Include(item => item.ExpectedReservations)
                .Include(item => item.ReceivedReservations)
                .SingleOrDefaultAsync(item => item.OrderId == orderId, cancellationToken);
            return Results.Ok(new
            {
                order.Id,
                order.Status,
                Total = order.Total,
                Items = order.Items.Select(item => new { item.Sku, item.Quantity }),
                Payment = paymentAttempt is null ? null : new { paymentAttempt.Id, paymentAttempt.Status, paymentAttempt.ProviderAttemptId },
                ReservationWorkflow = workflow is null ? null : new
                {
                    workflow.IsFailed,
                    Expected = workflow.ExpectedReservations.Select(item => new { item.Sku, item.Quantity }),
                    Received = workflow.ReceivedReservations.Select(item => new { item.ReservationId, item.Sku, item.Quantity }),
                },
            });
        });
        return endpoints;
    }

    private static Task<List<OutboxDiagnosticItem>> PendingMessages(
        string context,
        IQueryable<OrderLab.BuildingBlocks.Outbox.OutboxMessage> messages,
        DateTimeOffset now,
        CancellationToken cancellationToken) => messages
        .Where(message => message.ProcessedAt == null && message.FailedAt == null && message.NextAttemptAt <= now)
        .OrderBy(message => message.NextAttemptAt)
        .Take(100)
        .Select(message => new OutboxDiagnosticItem(context, message.Id, message.EventId, message.EventType,
            message.AttemptCount, message.NextAttemptAt, null, message.LastError))
        .ToListAsync(cancellationToken);

    private static Task<List<OutboxDiagnosticItem>> FailedMessages(
        string context,
        IQueryable<OrderLab.BuildingBlocks.Outbox.OutboxMessage> messages,
        CancellationToken cancellationToken) => messages
        .Where(message => message.FailedAt != null)
        .OrderByDescending(message => message.FailedAt)
        .Take(100)
        .Select(message => new OutboxDiagnosticItem(context, message.Id, message.EventId, message.EventType,
            message.AttemptCount, message.NextAttemptAt, message.FailedAt, message.LastError))
        .ToListAsync(cancellationToken);

    private sealed record OutboxDiagnosticItem(
        string Context,
        Guid Id,
        Guid EventId,
        string EventType,
        int AttemptCount,
        DateTimeOffset NextAttemptAt,
        DateTimeOffset? FailedAt,
        string? LastError);
}