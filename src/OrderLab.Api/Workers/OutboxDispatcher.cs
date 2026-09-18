using Microsoft.EntityFrameworkCore;
using System.Diagnostics;
using OrderLab.BuildingBlocks.Observability;
using OrderLab.Ordering.Infrastructure.Persistence;

namespace OrderLab.Api.Workers;

public sealed class OutboxDispatcher(OrderingDbContext database, IntegrationEventRouter router)
{
    private const int BatchSize = 20;

    public async Task DispatchPendingMessages(CancellationToken cancellationToken)
    {
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var messages = await database.OutboxMessages
            .FromSqlInterpolated($"""
                SELECT *
                FROM ordering.outbox_messages
                                WHERE "ProcessedAt" IS NULL
                                    AND "FailedAt" IS NULL
                                    AND "NextAttemptAt" <= {DateTimeOffset.UtcNow}
                                ORDER BY "OccurredAt"
                FOR UPDATE SKIP LOCKED
                """)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);

        foreach (var message in messages)
        {
            var stopwatch = Stopwatch.StartNew();
            using var activity = OrderLabTelemetry.ActivitySource.StartActivity("outbox.dispatch");
            activity?.SetTag("messaging.event_type", message.EventType);
            activity?.SetTag("messaging.message_id", message.Id);
            try
            {
                await router.Dispatch(message.Deserialize(), cancellationToken);
                message.MarkProcessed(DateTimeOffset.UtcNow);
                await database.SaveChangesAsync(cancellationToken);
                OrderLabTelemetry.OutboxDispatched.Add(1, new KeyValuePair<string, object?>("context", "ordering"));
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                await transaction.RollbackAsync(CancellationToken.None);
                database.ChangeTracker.Clear();
                await ScheduleRetry(message.Id, exception.Message);
                OrderLabTelemetry.OutboxRetries.Add(1, new KeyValuePair<string, object?>("context", "ordering"));
                return;
            }
            finally
            {
                OrderLabTelemetry.OutboxDispatchDuration.Record(
                    stopwatch.Elapsed.TotalMilliseconds,
                    new KeyValuePair<string, object?>("context", "ordering"));
            }
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private async Task ScheduleRetry(Guid messageId, string error)
    {
        var failedMessage = await database.OutboxMessages.SingleAsync(
            item => item.Id == messageId,
            CancellationToken.None);
        failedMessage.ScheduleRetry(DateTimeOffset.UtcNow.AddMinutes(1), error);
        await database.SaveChangesAsync(CancellationToken.None);
    }
}