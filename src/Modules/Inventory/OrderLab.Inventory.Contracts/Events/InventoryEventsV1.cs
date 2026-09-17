using OrderLab.BuildingBlocks.Messaging;

namespace OrderLab.Inventory.Contracts.Events;

public sealed record StockReservedV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid ReservationId,
    Guid OrderId,
    string Sku,
    int Quantity) : IntegrationEvent(EventId, OccurredAt);

public sealed record StockReservationRejectedV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid OrderId,
    string Sku,
    int Quantity) : IntegrationEvent(EventId, OccurredAt);

public sealed record StockReleasedV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid ReservationId,
    Guid OrderId,
    string Sku,
    int Quantity) : IntegrationEvent(EventId, OccurredAt);

public sealed record OrderReservationsReleasedV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid OrderId) : IntegrationEvent(EventId, OccurredAt);