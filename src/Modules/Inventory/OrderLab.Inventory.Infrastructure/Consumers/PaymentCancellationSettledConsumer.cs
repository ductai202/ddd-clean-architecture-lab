using Microsoft.EntityFrameworkCore;
using OrderLab.BuildingBlocks.Messaging;
using OrderLab.BuildingBlocks.Outbox;
using OrderLab.Inventory.Contracts.Events;
using OrderLab.Inventory.Infrastructure.Persistence;
using OrderLab.Payment.Contracts.Events;

namespace OrderLab.Inventory.Infrastructure.Consumers;

public sealed class PaymentCancellationSettledConsumer(InventoryDbContext database)
    : IIntegrationEventHandler<PaymentCancellationSettledV1>
{
    public const string ConsumerName = "Inventory.PaymentCancellationSettledConsumer";

    public async Task Handle(PaymentCancellationSettledV1 integrationEvent, CancellationToken cancellationToken)
    {
        if (await database.InboxMessages.AnyAsync(message =>
                message.EventId == integrationEvent.EventId && message.Consumer == ConsumerName, cancellationToken))
        {
            return;
        }

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var stockItems = await database.StockItems
            .Include(item => item.Reservations)
            .Where(item => item.Reservations.Any(reservation => reservation.OrderId == integrationEvent.OrderId && !reservation.IsReleased))
            .ToListAsync(cancellationToken);
        foreach (var stockItem in stockItems)
        {
            foreach (var reservation in stockItem.Reservations.Where(reservation =>
                         reservation.OrderId == integrationEvent.OrderId && !reservation.IsReleased).ToArray())
            {
                stockItem.Release(reservation.Id);
                database.OutboxMessages.Add(OutboxMessage.Create(new StockReleasedV1(
                    Guid.NewGuid(), DateTimeOffset.UtcNow, reservation.Id, integrationEvent.OrderId,
                    stockItem.Sku, reservation.Quantity)));
            }
        }

        database.OutboxMessages.Add(OutboxMessage.Create(new OrderReservationsReleasedV1(
            Guid.NewGuid(), DateTimeOffset.UtcNow, integrationEvent.OrderId)));
        database.InboxMessages.Add(new InboxMessage(integrationEvent.EventId, ConsumerName, DateTimeOffset.UtcNow));
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}