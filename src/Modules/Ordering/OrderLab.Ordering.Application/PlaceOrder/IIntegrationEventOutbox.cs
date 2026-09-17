using OrderLab.BuildingBlocks.Messaging;

namespace OrderLab.Ordering.Application.PlaceOrder;

public interface IIntegrationEventOutbox
{
    Task Add(IntegrationEvent integrationEvent, CancellationToken cancellationToken);
}