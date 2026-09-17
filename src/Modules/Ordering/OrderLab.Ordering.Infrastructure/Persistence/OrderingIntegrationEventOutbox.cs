using OrderLab.BuildingBlocks.Messaging;
using OrderLab.BuildingBlocks.Outbox;
using OrderLab.Ordering.Application.PlaceOrder;

namespace OrderLab.Ordering.Infrastructure.Persistence;

public sealed class OrderingIntegrationEventOutbox(OrderingDbContext database) : IIntegrationEventOutbox
{
    public Task Add(IntegrationEvent integrationEvent, CancellationToken cancellationToken) =>
        database.OutboxMessages.AddAsync(OutboxMessage.Create(integrationEvent), cancellationToken).AsTask();
}