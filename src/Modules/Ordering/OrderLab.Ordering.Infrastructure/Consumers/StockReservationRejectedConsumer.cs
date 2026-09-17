using Microsoft.EntityFrameworkCore;
using OrderLab.BuildingBlocks.Messaging;
using OrderLab.BuildingBlocks.Outbox;
using OrderLab.Inventory.Contracts.Events;
using OrderLab.Ordering.Infrastructure.Persistence;

namespace OrderLab.Ordering.Infrastructure.Consumers;

public sealed class StockReservationRejectedConsumer(OrderingDbContext database)
    : IIntegrationEventHandler<StockReservationRejectedV1>
{
    public const string ConsumerName = "Ordering.StockReservationRejectedConsumer";

    public async Task Handle(StockReservationRejectedV1 integrationEvent, CancellationToken cancellationToken)
    {
        if (await database.InboxMessages.AnyAsync(message =>
                message.EventId == integrationEvent.EventId && message.Consumer == ConsumerName, cancellationToken)) return;
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var order = await database.Orders.SingleAsync(candidate => candidate.Id == integrationEvent.OrderId, cancellationToken);
        order.RecordStockReservationRejected();
        database.InboxMessages.Add(new InboxMessage(integrationEvent.EventId, ConsumerName, DateTimeOffset.UtcNow));
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}