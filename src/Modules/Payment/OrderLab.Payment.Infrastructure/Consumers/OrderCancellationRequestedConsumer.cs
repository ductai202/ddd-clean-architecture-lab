using Microsoft.EntityFrameworkCore;
using OrderLab.BuildingBlocks.Messaging;
using OrderLab.BuildingBlocks.Outbox;
using OrderLab.Ordering.Contracts.Events;
using OrderLab.Payment.Contracts.Events;
using OrderLab.Payment.Domain.Payments;
using OrderLab.Payment.Infrastructure.Persistence;
using OrderLab.Payment.Application.Providers;

namespace OrderLab.Payment.Infrastructure.Consumers;

public sealed class OrderCancellationRequestedConsumer(PaymentDbContext database, IPaymentProvider paymentProvider)
    : IIntegrationEventHandler<OrderCancellationRequestedV1>
{
    public const string ConsumerName = "Payment.OrderCancellationRequestedConsumer";

    public async Task Handle(OrderCancellationRequestedV1 integrationEvent, CancellationToken cancellationToken)
    {
        if (await database.InboxMessages.AnyAsync(message =>
                message.EventId == integrationEvent.EventId && message.Consumer == ConsumerName, cancellationToken))
        {
            return;
        }

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var payment = await database.Payments.SingleAsync(
            candidate => candidate.OrderId == integrationEvent.OrderId,
            cancellationToken);

        switch (payment.Status)
        {
            case PaymentStatus.Authorized:
                await paymentProvider.Void(payment.ProviderAttemptId!, integrationEvent.EventId, cancellationToken);
                payment.Void(integrationEvent.EventId);
                break;
            case PaymentStatus.Captured:
                await paymentProvider.Refund(payment.ProviderAttemptId!, integrationEvent.EventId, payment.Amount, cancellationToken);
                payment.Refund(integrationEvent.EventId, payment.Amount);
                break;
            case PaymentStatus.Voided:
            case PaymentStatus.Refunded:
                break;
            case PaymentStatus.OutcomeUnknown:
                payment.RequestCancellation(integrationEvent.EventId);
                database.InboxMessages.Add(new InboxMessage(integrationEvent.EventId, ConsumerName, DateTimeOffset.UtcNow));
                await database.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return;
            default:
                throw new InvalidOperationException("Payment settlement must wait for a resolved authorization outcome.");
        }

        database.OutboxMessages.Add(OutboxMessage.Create(new PaymentCancellationSettledV1(
            Guid.NewGuid(), DateTimeOffset.UtcNow, payment.Id, payment.OrderId)));
        database.InboxMessages.Add(new InboxMessage(integrationEvent.EventId, ConsumerName, DateTimeOffset.UtcNow));
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}