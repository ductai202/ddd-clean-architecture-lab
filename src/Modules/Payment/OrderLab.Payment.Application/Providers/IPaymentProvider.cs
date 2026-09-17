using OrderLab.BuildingBlocks.Domain;

namespace OrderLab.Payment.Application.Providers;

public interface IPaymentProvider
{
    Task<PaymentAuthorizationOutcome> Authorize(
        PaymentAuthorizationRequest request,
        CancellationToken cancellationToken);

    Task<PaymentAuthorizationOutcome> Verify(
        string providerAttemptId,
        CancellationToken cancellationToken);
}

public sealed record PaymentAuthorizationRequest(Guid PaymentAttemptId, Money Amount, string PaymentToken);

public sealed record PaymentAuthorizationOutcome(
    string ProviderAttemptId,
    PaymentAuthorizationStatus Status);

public enum PaymentAuthorizationStatus
{
    Authorized,
    Declined,
    OutcomeUnknown,
}