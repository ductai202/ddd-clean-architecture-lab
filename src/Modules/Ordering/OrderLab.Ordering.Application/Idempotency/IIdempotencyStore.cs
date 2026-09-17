namespace OrderLab.Ordering.Application.Idempotency;

public interface IIdempotencyStore
{
    Task<Guid?> GetOrderId(string key, CancellationToken cancellationToken);

    Task Store(string key, Guid orderId, CancellationToken cancellationToken);
}