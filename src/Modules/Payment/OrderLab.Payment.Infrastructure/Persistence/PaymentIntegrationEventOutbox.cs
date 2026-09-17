using OrderLab.BuildingBlocks.Messaging;
using OrderLab.BuildingBlocks.Outbox;
using OrderLab.Payment.Application.Payments;

namespace OrderLab.Payment.Infrastructure.Persistence;

public sealed class PaymentIntegrationEventOutbox(PaymentDbContext database) : IIntegrationEventOutbox
{
    public Task Add(IntegrationEvent integrationEvent, CancellationToken cancellationToken) =>
        database.OutboxMessages.AddAsync(OutboxMessage.Create(integrationEvent), cancellationToken).AsTask();
}