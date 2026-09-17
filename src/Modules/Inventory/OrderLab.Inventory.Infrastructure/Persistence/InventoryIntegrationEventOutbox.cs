using OrderLab.BuildingBlocks.Messaging;
using OrderLab.BuildingBlocks.Outbox;
using OrderLab.Inventory.Application.Reservations;

namespace OrderLab.Inventory.Infrastructure.Persistence;

public sealed class InventoryIntegrationEventOutbox(InventoryDbContext database) : IIntegrationEventOutbox
{
    public Task Add(IntegrationEvent integrationEvent, CancellationToken cancellationToken) =>
        database.OutboxMessages.AddAsync(OutboxMessage.Create(integrationEvent), cancellationToken).AsTask();
}