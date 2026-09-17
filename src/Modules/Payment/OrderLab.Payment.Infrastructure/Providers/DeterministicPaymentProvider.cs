using OrderLab.BuildingBlocks.Domain;
using OrderLab.Payment.Application.Providers;

namespace OrderLab.Payment.Infrastructure.Providers;

public sealed class DeterministicPaymentProvider : IPaymentProvider
{
    public Task<PaymentAuthorizationOutcome> Authorize(
        PaymentAuthorizationRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(request.PaymentAttemptId, Guid.Empty);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.PaymentToken);

        var status = request.PaymentToken switch
        {
            "card-ok" => PaymentAuthorizationStatus.Authorized,
            "card-declined" => PaymentAuthorizationStatus.Declined,
            "card-timeout" => PaymentAuthorizationStatus.OutcomeUnknown,
            _ => throw new InvalidOperationException("Unsupported synthetic payment token."),
        };

        return Task.FromResult(new PaymentAuthorizationOutcome(
            $"deterministic-{request.PaymentAttemptId:N}",
            status));
    }

    public Task<PaymentAuthorizationOutcome> Verify(
        string providerAttemptId,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerAttemptId);

        return Task.FromResult(new PaymentAuthorizationOutcome(
            providerAttemptId,
            PaymentAuthorizationStatus.Authorized));
    }

    public Task Void(string providerAttemptId, Guid operationId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerAttemptId);
        ArgumentOutOfRangeException.ThrowIfEqual(operationId, Guid.Empty);
        return Task.CompletedTask;
    }

    public Task Refund(string providerAttemptId, Guid operationId, Money amount, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerAttemptId);
        ArgumentOutOfRangeException.ThrowIfEqual(operationId, Guid.Empty);
        ArgumentNullException.ThrowIfNull(amount);
        return Task.CompletedTask;
    }
}