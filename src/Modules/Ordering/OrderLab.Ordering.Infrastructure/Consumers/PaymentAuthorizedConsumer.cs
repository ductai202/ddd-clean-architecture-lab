using Microsoft.EntityFrameworkCore;
using OrderLab.BuildingBlocks.Messaging;
using OrderLab.BuildingBlocks.Outbox;
using OrderLab.Ordering.Application.Auditing;
using OrderLab.Ordering.Domain.Orders;
using OrderLab.Ordering.Infrastructure.Persistence;
using OrderLab.Payment.Contracts.Events;

namespace OrderLab.Ordering.Infrastructure.Consumers;

public sealed class PaymentAuthorizedConsumer(OrderingDbContext database, IAuditWriter? auditWriter = null)
    : IIntegrationEventHandler<PaymentAuthorizedV1>
{
    public const string ConsumerName = "Ordering.PaymentAuthorizedConsumer";

    public async Task Handle(PaymentAuthorizedV1 integrationEvent, CancellationToken cancellationToken)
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
            order.RecordPaymentAuthorized();
            auditWriter?.Record("order.payment.authorized", "order-lab-worker", "system", order.Id, null);
        }

        database.InboxMessages.Add(new InboxMessage(integrationEvent.EventId, ConsumerName, DateTimeOffset.UtcNow));
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}