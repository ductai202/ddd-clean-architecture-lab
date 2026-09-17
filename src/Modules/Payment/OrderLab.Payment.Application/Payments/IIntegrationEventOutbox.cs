using OrderLab.BuildingBlocks.Messaging;

namespace OrderLab.Payment.Application.Payments;

public interface IIntegrationEventOutbox
{
    Task Add(IntegrationEvent integrationEvent, CancellationToken cancellationToken);
}