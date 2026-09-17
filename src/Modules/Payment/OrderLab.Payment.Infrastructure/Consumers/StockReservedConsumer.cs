using Microsoft.EntityFrameworkCore;
using OrderLab.BuildingBlocks.Messaging;
using OrderLab.BuildingBlocks.Outbox;
using OrderLab.Inventory.Contracts.Events;
using OrderLab.Payment.Contracts.Events;
using OrderLab.Payment.Infrastructure.Persistence;

namespace OrderLab.Payment.Infrastructure.Consumers;

public sealed class StockReservedConsumer(PaymentDbContext database)
    : IIntegrationEventHandler<StockReservedV1>
{
    public const string ConsumerName = "Payment.StockReservedConsumer";

    public async Task Handle(StockReservedV1 integrationEvent, CancellationToken cancellationToken)
    {
        if (await database.InboxMessages.AnyAsync(
                message => message.EventId == integrationEvent.EventId && message.Consumer == ConsumerName,
                cancellationToken))
        {
            return;
        }

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var payment = await database.Payments.SingleAsync(
            candidate => candidate.OrderId == integrationEvent.OrderId,
            cancellationToken);
        var workflow = await database.ReservationWorkflows
            .Include(candidate => candidate.ExpectedReservations)
            .Include(candidate => candidate.ReceivedReservations)
            .SingleAsync(candidate => candidate.OrderId == integrationEvent.OrderId, cancellationToken);
        if (!workflow.IsFailed)
        {
            workflow.RecordReservation(integrationEvent.ReservationId, integrationEvent.Sku, integrationEvent.Quantity);
            if (workflow.HasAllReservations())
            {
                payment.Capture(integrationEvent.EventId);
                database.OutboxMessages.Add(OutboxMessage.Create(new AllStockReservedV1(
                    Guid.NewGuid(),
                    DateTimeOffset.UtcNow,
                    payment.Id,
                    payment.OrderId)));
                database.OutboxMessages.Add(OutboxMessage.Create(new PaymentCapturedV1(
                    Guid.NewGuid(),
                    DateTimeOffset.UtcNow,
                    payment.Id,
                    payment.OrderId)));
            }
        }
        database.InboxMessages.Add(new InboxMessage(
            integrationEvent.EventId,
            ConsumerName,
            DateTimeOffset.UtcNow));
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}