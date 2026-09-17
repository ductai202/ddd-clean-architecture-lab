using System.Text.Json;
using OrderLab.BuildingBlocks.Messaging;

namespace OrderLab.BuildingBlocks.Outbox;

public sealed class OutboxMessage
{
    private const int MaximumAttempts = 3;

    private OutboxMessage()
    {
        EventType = null!;
        Payload = null!;
    }

    private OutboxMessage(IntegrationEvent integrationEvent)
    {
        Id = Guid.NewGuid();
        EventId = integrationEvent.EventId;
        EventType = integrationEvent.GetType().AssemblyQualifiedName
            ?? throw new InvalidOperationException("Integration event type must have an assembly-qualified name.");
        Payload = JsonSerializer.Serialize(integrationEvent, integrationEvent.GetType());
        OccurredAt = integrationEvent.OccurredAt;
        NextAttemptAt = integrationEvent.OccurredAt;
    }

    public Guid Id { get; private set; }

    public Guid EventId { get; private set; }

    public string EventType { get; private set; }

    public string Payload { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public int AttemptCount { get; private set; }

    public DateTimeOffset NextAttemptAt { get; private set; }

    public DateTimeOffset? ProcessedAt { get; private set; }

    public DateTimeOffset? FailedAt { get; private set; }

    public string? LastError { get; private set; }

    public static OutboxMessage Create(IntegrationEvent integrationEvent)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        return new OutboxMessage(integrationEvent);
    }

    public IntegrationEvent Deserialize()
    {
        var eventType = Type.GetType(EventType)
            ?? throw new InvalidOperationException($"Integration event type '{EventType}' cannot be resolved.");

        return JsonSerializer.Deserialize(Payload, eventType) as IntegrationEvent
            ?? throw new InvalidOperationException("Outbox payload did not deserialize to an integration event.");
    }

    public void MarkProcessed(DateTimeOffset processedAt)
    {
        ProcessedAt = processedAt;
        LastError = null;
    }

    public void ScheduleRetry(DateTimeOffset nextAttemptAt, string error)
    {
        AttemptCount++;
        LastError = error.Length <= 512 ? error : error[..512];
        if (AttemptCount >= MaximumAttempts)
        {
            FailedAt = nextAttemptAt;
            return;
        }

        NextAttemptAt = nextAttemptAt;
    }
}