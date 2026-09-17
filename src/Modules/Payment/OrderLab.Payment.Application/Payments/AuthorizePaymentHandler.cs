using OrderLab.BuildingBlocks.Domain;
using OrderLab.BuildingBlocks.Messaging;
using OrderLab.Payment.Application.Providers;
using OrderLab.Payment.Contracts.Events;
using PaymentAttempt = OrderLab.Payment.Domain.Payments.Payment;

namespace OrderLab.Payment.Application.Payments;

public sealed record AuthorizePaymentCommand(
    Guid OrderId,
    Money Amount,
    string PaymentToken,
    IReadOnlyCollection<AuthorizedOrderItemV1> Items);

public sealed class AuthorizePaymentHandler(
    IPaymentProvider paymentProvider,
    IPaymentRepository paymentRepository,
    IIntegrationEventOutbox outbox)
{
    public async Task<Guid> Handle(AuthorizePaymentCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentOutOfRangeException.ThrowIfEqual(command.OrderId, Guid.Empty);
        ArgumentException.ThrowIfNullOrWhiteSpace(command.PaymentToken);

        var payment = PaymentAttempt.Create(command.OrderId, command.Amount);
        var outcome = await paymentProvider.Authorize(
            new PaymentAuthorizationRequest(payment.Id, command.Amount, command.PaymentToken),
            cancellationToken);

        switch (outcome.Status)
        {
            case PaymentAuthorizationStatus.Authorized:
                payment.RecordAuthorized(outcome.ProviderAttemptId);
                break;
            case PaymentAuthorizationStatus.OutcomeUnknown:
                payment.RecordOutcomeUnknown(outcome.ProviderAttemptId);
                break;
            case PaymentAuthorizationStatus.Declined:
                payment.RecordDeclined(outcome.ProviderAttemptId);
                break;
        }

        await paymentRepository.Add(payment, cancellationToken);
        IntegrationEvent integrationEvent = outcome.Status switch
        {
            PaymentAuthorizationStatus.Authorized => new PaymentAuthorizedV1(
                Guid.NewGuid(),
                DateTimeOffset.UtcNow,
                payment.Id,
                payment.OrderId,
                outcome.ProviderAttemptId,
                command.Items),
            PaymentAuthorizationStatus.OutcomeUnknown => new PaymentOutcomeUnknownV1(
                Guid.NewGuid(),
                DateTimeOffset.UtcNow,
                payment.Id,
                payment.OrderId,
                outcome.ProviderAttemptId),
            PaymentAuthorizationStatus.Declined => new PaymentDeclinedV1(
                Guid.NewGuid(),
                DateTimeOffset.UtcNow,
                payment.Id,
                payment.OrderId,
                outcome.ProviderAttemptId),
            _ => throw new InvalidOperationException("Unsupported payment authorization outcome."),
        };
        await outbox.Add(integrationEvent, cancellationToken);

        return payment.Id;
    }
}