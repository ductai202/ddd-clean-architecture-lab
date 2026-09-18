using OrderLab.Ordering.Application.Auditing;

namespace OrderLab.Ordering.Infrastructure.Persistence;

public sealed class OrderingAuditWriter(OrderingDbContext database) : IAuditWriter
{
    public void Record(
        string action,
        string actorId,
        string actorRole,
        Guid? orderId,
        string? correlationId)
    {
        database.AuditEntries.Add(new AuditEntry(
            action,
            actorId,
            actorRole,
            orderId,
            correlationId,
            DateTimeOffset.UtcNow));
    }
}