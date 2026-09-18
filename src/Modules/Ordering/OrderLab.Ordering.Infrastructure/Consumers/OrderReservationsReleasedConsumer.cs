using Microsoft.EntityFrameworkCore;
using OrderLab.BuildingBlocks.Messaging;
using OrderLab.BuildingBlocks.Outbox;
using OrderLab.Ordering.Application.Auditing;
using OrderLab.Inventory.Contracts.Events;
using OrderLab.Ordering.Domain.Orders;
using OrderLab.Ordering.Infrastructure.Persistence;

namespace OrderLab.Ordering.Infrastructure.Consumers;

public sealed class OrderReservationsReleasedConsumer(OrderingDbContext database, IAuditWriter? auditWriter = null)
    : IIntegrationEventHandler<OrderReservationsReleasedV1>
{
    public const string ConsumerName = "Ordering.OrderReservationsReleasedConsumer";

    public async Task Handle(OrderReservationsReleasedV1 integrationEvent, CancellationToken cancellationToken)
    {
        if (await database.InboxMessages.AnyAsync(message =>
                message.EventId == integrationEvent.EventId && message.Consumer == ConsumerName, cancellationToken))
        {
            return;
        }

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var order = await database.Orders.SingleAsync(candidate => candidate.Id == integrationEvent.OrderId, cancellationToken);
        order.RecordReservationsReleased();
        auditWriter?.Record("order.reservations.released", "order-lab-worker", "system", order.Id, null);
        if (order.Status == OrderStatus.Cancelled)
        {
            auditWriter?.Record("order.cancelled", "order-lab-worker", "system", order.Id, null);
        }
        database.InboxMessages.Add(new InboxMessage(integrationEvent.EventId, ConsumerName, DateTimeOffset.UtcNow));
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}