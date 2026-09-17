using OrderLab.Payment.Application.Providers;
using PaymentAttempt = OrderLab.Payment.Domain.Payments.Payment;
using PaymentStatus = OrderLab.Payment.Domain.Payments.PaymentStatus;

namespace OrderLab.Payment.Application.Payments;

public sealed class VerifyPaymentHandler(IPaymentProvider paymentProvider)
{
    public async Task Handle(PaymentAttempt payment, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(payment);

        if (payment.Status != PaymentStatus.OutcomeUnknown)
        {
            throw new InvalidOperationException("Only payments with an unknown outcome can be verified.");
        }

        var outcome = await paymentProvider.Verify(payment.ProviderAttemptId!, cancellationToken);
        if (outcome.Status != PaymentAuthorizationStatus.Authorized)
        {
            throw new InvalidOperationException("Verification did not resolve to authorization.");
        }

        payment.RecordVerifiedAuthorized(outcome.ProviderAttemptId);
    }
}