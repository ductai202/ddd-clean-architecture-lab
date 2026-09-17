namespace OrderLab.BuildingBlocks.Messaging;

public abstract record IntegrationEvent(Guid EventId, DateTimeOffset OccurredAt);