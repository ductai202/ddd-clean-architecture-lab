using OrderLab.BuildingBlocks.Messaging;

namespace OrderLab.Payment.Contracts.Events;

public sealed record PaymentAuthorizedV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid PaymentId,
    Guid OrderId,
    string ProviderAttemptId,
    IReadOnlyCollection<AuthorizedOrderItemV1> Items) : IntegrationEvent(EventId, OccurredAt);

public sealed record AuthorizedOrderItemV1(string Sku, int Quantity);

public sealed record PaymentOutcomeUnknownV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid PaymentId,
    Guid OrderId,
    string ProviderAttemptId) : IntegrationEvent(EventId, OccurredAt);

public sealed record PaymentDeclinedV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid PaymentId,
    Guid OrderId,
    string ProviderAttemptId) : IntegrationEvent(EventId, OccurredAt);

public sealed record PaymentCapturedV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid PaymentId,
    Guid OrderId) : IntegrationEvent(EventId, OccurredAt);

public sealed record AllStockReservedV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid PaymentId,
    Guid OrderId) : IntegrationEvent(EventId, OccurredAt);

public sealed record PaymentVoidedV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid PaymentId,
    Guid OrderId) : IntegrationEvent(EventId, OccurredAt);

public sealed record PaymentCancellationSettledV1(
    Guid EventId,
    DateTimeOffset OccurredAt,
    Guid PaymentId,
    Guid OrderId) : IntegrationEvent(EventId, OccurredAt);