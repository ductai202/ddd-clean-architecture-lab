namespace OrderLab.BuildingBlocks.Domain;

public abstract record DomainEvent(Guid EventId, DateTimeOffset OccurredAt);