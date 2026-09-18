namespace OrderLab.Ordering.Infrastructure.Persistence;

public sealed class AuditEntry
{
    private AuditEntry()
    {
    }

    public AuditEntry(
        string action,
        string actorId,
        string actorRole,
        Guid? orderId,
        string? correlationId,
        DateTimeOffset occurredAt)
    {
        Id = Guid.NewGuid();
        Action = action;
        ActorId = actorId;
        ActorRole = actorRole;
        OrderId = orderId;
        CorrelationId = correlationId;
        OccurredAt = occurredAt;
    }

    public Guid Id { get; private set; }

    public string Action { get; private set; } = null!;

    public string ActorId { get; private set; } = null!;

    public string ActorRole { get; private set; } = null!;

    public Guid? OrderId { get; private set; }

    public string? CorrelationId { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }
}