using Microsoft.EntityFrameworkCore;
using OrderLab.Ordering.Application.Idempotency;

namespace OrderLab.Ordering.Infrastructure.Persistence;

public sealed class PostgresIdempotencyStore(OrderingDbContext database) : IIdempotencyStore
{
    public async Task<Guid?> GetOrderId(string key, CancellationToken cancellationToken) =>
        await database.IdempotencyRecords
            .Where(record => record.Key == key)
            .Select(record => (Guid?)record.OrderId)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task Store(string key, Guid orderId, CancellationToken cancellationToken)
    {
        await database.IdempotencyRecords.AddAsync(new IdempotencyRecord(key, orderId), cancellationToken);
    }
}