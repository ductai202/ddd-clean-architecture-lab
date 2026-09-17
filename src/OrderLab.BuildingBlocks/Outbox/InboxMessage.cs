namespace OrderLab.BuildingBlocks.Outbox;

public sealed class InboxMessage
{
    private InboxMessage()
    {
        Consumer = null!;
    }

    public InboxMessage(Guid eventId, string consumer, DateTimeOffset processedAt)
    {
        EventId = eventId;
        Consumer = consumer;
        ProcessedAt = processedAt;
    }

    public Guid EventId { get; private set; }

    public string Consumer { get; private set; }

    public DateTimeOffset ProcessedAt { get; private set; }
}