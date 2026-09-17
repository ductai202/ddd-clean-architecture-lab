namespace OrderLab.Ordering.Infrastructure.Persistence;

public sealed class DispatchReceipt
{
    private DispatchReceipt()
    {
    }

    public DispatchReceipt(Guid eventId)
    {
        Id = Guid.NewGuid();
        EventId = eventId;
    }

    public Guid Id { get; private set; }

    public Guid EventId { get; private set; }
}