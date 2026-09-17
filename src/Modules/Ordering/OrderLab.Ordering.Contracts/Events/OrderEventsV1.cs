using OrderLab.BuildingBlocks.Messaging;

namespace OrderLab.Ordering.Contracts.Events;

public sealed record OrderPlacedV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid OrderId,
    decimal Amount,
    string Currency,
    string PaymentToken,
    IReadOnlyCollection<OrderItemV1> Items) : IntegrationEvent(EventId, OccurredAt);

public sealed record OrderItemV1(string Sku, int Quantity);

public sealed record OrderCancellationRequestedV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid OrderId) : IntegrationEvent(EventId, OccurredAt);