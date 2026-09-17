using Microsoft.EntityFrameworkCore;
using OrderLab.BuildingBlocks.Messaging;
using OrderLab.BuildingBlocks.Outbox;
using OrderLab.Inventory.Contracts.Events;
using OrderLab.Payment.Contracts.Events;
using OrderLab.Payment.Infrastructure.Persistence;

namespace OrderLab.Payment.Infrastructure.Consumers;

public sealed class StockReservationRejectedConsumer(PaymentDbContext database)
    : IIntegrationEventHandler<StockReservationRejectedV1>
{
    public const string ConsumerName = "Payment.StockReservationRejectedConsumer";

    public async Task Handle(StockReservationRejectedV1 integrationEvent, CancellationToken cancellationToken)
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
        var workflow = await database.ReservationWorkflows.SingleAsync(
            candidate => candidate.OrderId == integrationEvent.OrderId,
            cancellationToken);
        if (workflow.RecordFailure())
        {
            payment.Void(integrationEvent.EventId);
            database.OutboxMessages.Add(OutboxMessage.Create(new PaymentVoidedV1(
                Guid.NewGuid(),
                DateTimeOffset.UtcNow,
                payment.Id,
                payment.OrderId)));
        }

        database.InboxMessages.Add(new InboxMessage(
            integrationEvent.EventId,
            ConsumerName,
            DateTimeOffset.UtcNow));
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}