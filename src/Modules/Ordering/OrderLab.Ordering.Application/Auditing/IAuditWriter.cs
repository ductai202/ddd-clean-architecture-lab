namespace OrderLab.Ordering.Application.Auditing;

public interface IAuditWriter
{
    void Record(
        string action,
        string actorId,
        string actorRole,
        Guid? orderId,
        string? correlationId);
}