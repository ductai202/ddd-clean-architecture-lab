using OrderLab.BuildingBlocks.Messaging;

namespace OrderLab.Inventory.Application.Reservations;

public interface IIntegrationEventOutbox
{
    Task Add(IntegrationEvent integrationEvent, CancellationToken cancellationToken);
}