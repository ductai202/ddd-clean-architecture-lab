using Microsoft.EntityFrameworkCore;
using OrderLab.Api.Authorization;
using OrderLab.Inventory.Infrastructure.Persistence;
using OrderLab.Ordering.Domain.Orders;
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
            string? context,
            string? eventType,
            Guid? orderId,
            int? page,
            int? pageSize,
            CancellationToken cancellationToken) =>
        {
            var now = DateTimeOffset.UtcNow;
            var selectedPage = NormalizePage(page);
            var selectedPageSize = NormalizePageSize(pageSize);
            var messages = await Task.WhenAll(
                PendingMessages("ordering", ordering.OutboxMessages, now, context, eventType, orderId, cancellationToken),
                PendingMessages("payment", payment.OutboxMessages, now, context, eventType, orderId, cancellationToken),
                PendingMessages("inventory", inventory.OutboxMessages, now, context, eventType, orderId, cancellationToken));
            return Results.Ok(ToPage(messages.SelectMany(result => result).OrderBy(message => message.NextAttemptAt), selectedPage, selectedPageSize));
        }).RequireAuthorization(OrderLabPolicies.Operator);

        endpoints.MapGet("/diagnostics/ordering/inbox", async (
            OrderingDbContext ordering,
            int? page,
            int? pageSize,
            CancellationToken cancellationToken) =>
        {
            var selectedPage = NormalizePage(page);
            var selectedPageSize = NormalizePageSize(pageSize);
            var query = ordering.InboxMessages.AsNoTracking().OrderByDescending(item => item.ProcessedAt);
            var total = await query.CountAsync(cancellationToken);
            var items = await query.Skip((selectedPage - 1) * selectedPageSize).Take(selectedPageSize)
                .Select(item => new { item.EventId, item.Consumer, item.ProcessedAt })
                .ToListAsync(cancellationToken);
            return Results.Ok(new DiagnosticPage<object>(items, selectedPage, selectedPageSize, total));
        }).RequireAuthorization(OrderLabPolicies.Operator);

        endpoints.MapGet("/diagnostics/ordering/audit", async (
            OrderingDbContext ordering,
            Guid? orderId,
            int? page,
            int? pageSize,
            CancellationToken cancellationToken) =>
        {
            var selectedPage = NormalizePage(page);
            var selectedPageSize = NormalizePageSize(pageSize);
            var query = ordering.AuditEntries.AsNoTracking()
                .Where(item => orderId == null || item.OrderId == orderId)
                .OrderByDescending(item => item.OccurredAt);
            var total = await query.CountAsync(cancellationToken);
            var items = await query.Skip((selectedPage - 1) * selectedPageSize).Take(selectedPageSize)
                .Select(item => new { item.Id, item.Action, item.ActorId, item.ActorRole, item.OrderId, item.CorrelationId, item.OccurredAt })
                .ToListAsync(cancellationToken);
            return Results.Ok(new DiagnosticPage<object>(items, selectedPage, selectedPageSize, total));
        }).RequireAuthorization(OrderLabPolicies.Operator);

        endpoints.MapGet("/diagnostics/outbox/failed", async (
            OrderingDbContext ordering,
            PaymentDbContext payment,
            InventoryDbContext inventory,
            string? context,
            string? eventType,
            Guid? orderId,
            int? page,
            int? pageSize,
            CancellationToken cancellationToken) =>
        {
            var selectedPage = NormalizePage(page);
            var selectedPageSize = NormalizePageSize(pageSize);
            var messages = await Task.WhenAll(
                FailedMessages("ordering", ordering.OutboxMessages, context, eventType, orderId, cancellationToken),
                FailedMessages("payment", payment.OutboxMessages, context, eventType, orderId, cancellationToken),
                FailedMessages("inventory", inventory.OutboxMessages, context, eventType, orderId, cancellationToken));
            return Results.Ok(ToPage(messages.SelectMany(result => result).OrderByDescending(message => message.FailedAt), selectedPage, selectedPageSize));
        }).RequireAuthorization(OrderLabPolicies.Operator);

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
                Fulfillment = new
                {
                    Started = order.Status is OrderStatus.FulfillmentStarted or OrderStatus.Shipped,
                    Shipped = order.Status == OrderStatus.Shipped,
                },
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
        }).RequireAuthorization(OrderLabPolicies.Operator);
        return endpoints;
    }

    private static Task<List<OutboxDiagnosticItem>> PendingMessages(
        string context,
        IQueryable<OrderLab.BuildingBlocks.Outbox.OutboxMessage> messages,
        DateTimeOffset now,
        string? requestedContext,
        string? eventType,
        Guid? orderId,
        CancellationToken cancellationToken) => messages
        .Where(message => (requestedContext == null || requestedContext == context) &&
                          (eventType == null || message.EventType.Contains(eventType)) &&
                          (orderId == null || message.Payload.Contains(orderId.Value.ToString())) &&
                          message.ProcessedAt == null && message.FailedAt == null && message.NextAttemptAt <= now)
        .OrderBy(message => message.NextAttemptAt)
        .Take(500)
        .Select(message => new OutboxDiagnosticItem(context, message.Id, message.EventId, message.EventType,
            message.AttemptCount, message.NextAttemptAt, null, message.LastError))
        .ToListAsync(cancellationToken);

    private static Task<List<OutboxDiagnosticItem>> FailedMessages(
        string context,
        IQueryable<OrderLab.BuildingBlocks.Outbox.OutboxMessage> messages,
        string? requestedContext,
        string? eventType,
        Guid? orderId,
        CancellationToken cancellationToken) => messages
        .Where(message => (requestedContext == null || requestedContext == context) &&
                          (eventType == null || message.EventType.Contains(eventType)) &&
                          (orderId == null || message.Payload.Contains(orderId.Value.ToString())) &&
                          message.FailedAt != null)
        .OrderByDescending(message => message.FailedAt)
        .Take(500)
        .Select(message => new OutboxDiagnosticItem(context, message.Id, message.EventId, message.EventType,
            message.AttemptCount, message.NextAttemptAt, message.FailedAt, message.LastError))
        .ToListAsync(cancellationToken);

    private static DiagnosticPage<OutboxDiagnosticItem> ToPage(
        IEnumerable<OutboxDiagnosticItem> messages,
        int page,
        int pageSize)
    {
        var allMessages = messages.ToList();
        return new DiagnosticPage<OutboxDiagnosticItem>(
            allMessages.Skip((page - 1) * pageSize).Take(pageSize).ToArray(),
            page,
            pageSize,
            allMessages.Count);
    }

    private static int NormalizePage(int? page) => Math.Max(1, page ?? 1);

    private static int NormalizePageSize(int? pageSize) => Math.Clamp(pageSize ?? 50, 1, 100);

    public sealed record DiagnosticPage<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);

    public sealed record OutboxDiagnosticItem(
        string Context,
        Guid Id,
        Guid EventId,
        string EventType,
        int AttemptCount,
        DateTimeOffset NextAttemptAt,
        DateTimeOffset? FailedAt,
        string? LastError);
}