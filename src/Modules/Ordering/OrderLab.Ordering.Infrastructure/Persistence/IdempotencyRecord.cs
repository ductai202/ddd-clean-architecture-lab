namespace OrderLab.Ordering.Infrastructure.Persistence;

internal sealed class IdempotencyRecord
{
    public IdempotencyRecord(string key, Guid orderId)
    {
        Key = key;
        OrderId = orderId;
    }

    private IdempotencyRecord()
    {
        Key = null!;
    }

    public string Key { get; private set; }

    public Guid OrderId { get; private set; }
}