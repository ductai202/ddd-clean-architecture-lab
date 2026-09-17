using OrderLab.BuildingBlocks.Domain;
using PaymentAttempt = OrderLab.Payment.Domain.Payments.Payment;
using PaymentAttemptStatus = OrderLab.Payment.Domain.Payments.PaymentStatus;

namespace OrderLab.Payment.Domain.Tests;

public sealed class PaymentTests
{
    [Fact]
    public void Capture_rejects_a_payment_without_authorization()
    {
        var payment = PaymentAttempt.Create(Guid.NewGuid(), new Money(50m, "USD"));

        Assert.Throws<InvalidOperationException>(() => payment.Capture(Guid.NewGuid()));
    }

    [Fact]
    public void Capture_succeeds_after_authorization()
    {
        var payment = PaymentAttempt.Create(Guid.NewGuid(), new Money(50m, "USD"));
        payment.RecordAuthorized("provider-attempt-1");

        payment.Capture(Guid.NewGuid());

        Assert.Equal(PaymentAttemptStatus.Captured, payment.Status);
    }

    [Fact]
    public void Void_rejects_a_captured_payment()
    {
        var payment = CreateCapturedPayment();

        Assert.Throws<InvalidOperationException>(() => payment.Void(Guid.NewGuid()));
    }

    [Fact]
    public void Refund_rejects_a_payment_that_was_not_captured()
    {
        var payment = PaymentAttempt.Create(Guid.NewGuid(), new Money(50m, "USD"));

        Assert.Throws<InvalidOperationException>(() => payment.Refund(Guid.NewGuid(), new Money(10m, "USD")));
    }

    [Fact]
    public void Refund_rejects_a_cumulative_amount_above_the_captured_amount()
    {
        var payment = CreateCapturedPayment();
        payment.Refund(Guid.NewGuid(), new Money(30m, "USD"));

        Assert.Throws<InvalidOperationException>(() => payment.Refund(Guid.NewGuid(), new Money(21m, "USD")));
    }

    [Fact]
    public void Refund_ignores_a_duplicate_operation_id()
    {
        var payment = CreateCapturedPayment();
        var refundOperationId = Guid.NewGuid();

        payment.Refund(refundOperationId, new Money(20m, "USD"));
        payment.Refund(refundOperationId, new Money(20m, "USD"));

        Assert.Equal(new Money(20m, "USD"), payment.RefundedAmount);
    }

    [Fact]
    public void Capture_ignores_a_duplicate_operation_id()
    {
        var payment = PaymentAttempt.Create(Guid.NewGuid(), new Money(50m, "USD"));
        var captureOperationId = Guid.NewGuid();
        payment.RecordAuthorized("provider-attempt-1");

        payment.Capture(captureOperationId);
        payment.Capture(captureOperationId);

        Assert.Equal(PaymentAttemptStatus.Captured, payment.Status);
    }

    [Fact]
    public void RecordOutcomeUnknown_retains_the_existing_provider_attempt()
    {
        var payment = PaymentAttempt.Create(Guid.NewGuid(), new Money(50m, "USD"));

        payment.RecordOutcomeUnknown("provider-attempt-1");

        Assert.Equal(PaymentAttemptStatus.OutcomeUnknown, payment.Status);
        Assert.Equal("provider-attempt-1", payment.ProviderAttemptId);
    }

    private static PaymentAttempt CreateCapturedPayment()
    {
        var payment = PaymentAttempt.Create(Guid.NewGuid(), new Money(50m, "USD"));
        payment.RecordAuthorized("provider-attempt-1");
        payment.Capture(Guid.NewGuid());
        return payment;
    }
}