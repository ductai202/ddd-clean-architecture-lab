using Microsoft.EntityFrameworkCore;
using OrderLab.BuildingBlocks.Messaging;
using OrderLab.BuildingBlocks.Outbox;
using OrderLab.Ordering.Application.Auditing;
using OrderLab.Ordering.Domain.Orders;
using OrderLab.Ordering.Infrastructure.Persistence;
using OrderLab.Payment.Contracts.Events;

namespace OrderLab.Ordering.Infrastructure.Consumers;

public sealed class StockReservedConsumer(OrderingDbContext database, IAuditWriter? auditWriter = null)
    : IIntegrationEventHandler<AllStockReservedV1>
{
    public const string ConsumerName = "Ordering.StockReservedConsumer";

    public async Task Handle(AllStockReservedV1 integrationEvent, CancellationToken cancellationToken)
    {
        if (await database.InboxMessages.AnyAsync(
                message => message.EventId == integrationEvent.EventId && message.Consumer == ConsumerName,
                cancellationToken))
        {
            return;
        }

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var order = await database.Orders.SingleAsync(
            candidate => candidate.Id == integrationEvent.OrderId,
            cancellationToken);
        if (order.Status is not OrderStatus.CancellationPending and not OrderStatus.Cancelled)
        {
            order.RecordStockReserved();
            auditWriter?.Record("order.stock.reserved", "order-lab-worker", "system", order.Id, null);
        }

        database.InboxMessages.Add(new InboxMessage(integrationEvent.EventId, ConsumerName, DateTimeOffset.UtcNow));
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}