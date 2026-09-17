using Microsoft.EntityFrameworkCore;
using OrderLab.BuildingBlocks.Domain;
using OrderLab.BuildingBlocks.Messaging;
using OrderLab.BuildingBlocks.Outbox;
using OrderLab.Ordering.Contracts.Events;
using OrderLab.Payment.Application.Payments;
using OrderLab.Payment.Application.Providers;
using OrderLab.Payment.Contracts.Events;
using OrderLab.Payment.Infrastructure.Persistence;

namespace OrderLab.Payment.Infrastructure.Consumers;

public sealed class OrderPlacedConsumer(PaymentDbContext database, IPaymentProvider paymentProvider)
    : IIntegrationEventHandler<OrderPlacedV1>
{
    public const string ConsumerName = "Payment.OrderPlacedConsumer";

    public async Task Handle(OrderPlacedV1 integrationEvent, CancellationToken cancellationToken)
    {
        if (await database.InboxMessages.AnyAsync(
                message => message.EventId == integrationEvent.EventId && message.Consumer == ConsumerName,
                cancellationToken))
        {
            return;
        }

        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        var handler = new AuthorizePaymentHandler(
            paymentProvider,
            new PaymentRepository(database),
            new PaymentIntegrationEventOutbox(database));
        var paymentId = await handler.Handle(
            new AuthorizePaymentCommand(
                integrationEvent.OrderId,
                new Money(integrationEvent.Amount, integrationEvent.Currency),
                integrationEvent.PaymentToken,
                integrationEvent.Items
                    .Select(item => new AuthorizedOrderItemV1(item.Sku, item.Quantity))
                    .ToArray()),
            cancellationToken);
        database.ReservationWorkflows.Add(ReservationWorkflow.Create(
            paymentId,
            integrationEvent.OrderId,
            integrationEvent.Items
                .GroupBy(item => item.Sku, StringComparer.Ordinal)
                .Select(group => (group.Key, group.Sum(item => item.Quantity)))
                .ToArray()));
        database.InboxMessages.Add(new InboxMessage(
            integrationEvent.EventId,
            ConsumerName,
            DateTimeOffset.UtcNow));
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}