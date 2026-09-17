using OrderLab.BuildingBlocks.Domain;

namespace OrderLab.Payment.Domain.Payments;

public sealed class Payment
{
    private Payment()
    {
        Amount = null!;
        RefundedAmount = null!;
    }

    private Payment(Guid id, Guid orderId, Money amount)
    {
        Id = id;
        OrderId = orderId;
        Amount = amount;
        RefundedAmount = new Money(0m, amount.Currency);
        Status = PaymentStatus.PendingAuthorization;
    }

    public Guid Id { get; private set; }

    public Guid OrderId { get; private set; }

    public Money Amount { get; private set; }

    public Money RefundedAmount { get; private set; }

    public PaymentStatus Status { get; private set; }

    public string? ProviderAttemptId { get; private set; }

    public Guid? CaptureOperationId { get; private set; }

    public Guid? VoidOperationId { get; private set; }

    public Guid? RefundOperationId { get; private set; }

    public Guid? CancellationOperationId { get; private set; }

    public static Payment Create(Guid orderId, Money amount)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(orderId, Guid.Empty);
        return new Payment(Guid.NewGuid(), orderId, amount);
    }

    public void RecordAuthorized(string providerAttemptId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerAttemptId);

        if (Status != PaymentStatus.PendingAuthorization)
        {
            throw new InvalidOperationException("Only a pending payment can be authorized.");
        }

        ProviderAttemptId = providerAttemptId;
        Status = PaymentStatus.Authorized;
    }

    public void RecordOutcomeUnknown(string providerAttemptId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerAttemptId);

        if (Status != PaymentStatus.PendingAuthorization)
        {
            throw new InvalidOperationException("Only a pending payment can have an unknown outcome.");
        }

        ProviderAttemptId = providerAttemptId;
        Status = PaymentStatus.OutcomeUnknown;
    }

    public void RecordDeclined(string providerAttemptId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerAttemptId);

        if (Status != PaymentStatus.PendingAuthorization)
        {
            throw new InvalidOperationException("Only a pending payment can be declined.");
        }

        ProviderAttemptId = providerAttemptId;
        Status = PaymentStatus.Declined;
    }

    public void RecordVerifiedAuthorized(string providerAttemptId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(providerAttemptId);

        if (Status != PaymentStatus.OutcomeUnknown ||
            !string.Equals(ProviderAttemptId, providerAttemptId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Authorization verification must resolve the existing attempt.");
        }

        Status = PaymentStatus.Authorized;
    }

    public void RequestCancellation(Guid operationId)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(operationId, Guid.Empty);

        if (CancellationOperationId is not null && CancellationOperationId != operationId)
        {
            throw new InvalidOperationException("A different cancellation operation is already pending.");
        }

        CancellationOperationId = operationId;
    }

    public void Capture(Guid operationId)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(operationId, Guid.Empty);

        if (CaptureOperationId == operationId)
        {
            return;
        }

        if (Status != PaymentStatus.Authorized)
        {
            throw new InvalidOperationException("Payment capture requires authorization.");
        }

        CaptureOperationId = operationId;
        Status = PaymentStatus.Captured;
    }

    public void Void(Guid operationId)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(operationId, Guid.Empty);

        if (VoidOperationId == operationId)
        {
            return;
        }

        if (Status != PaymentStatus.Authorized)
        {
            throw new InvalidOperationException("Only an uncaptured authorization can be voided.");
        }

        VoidOperationId = operationId;
        Status = PaymentStatus.Voided;
    }

    public void Refund(Guid operationId, Money amount)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(operationId, Guid.Empty);

        if (RefundOperationId == operationId)
        {
            return;
        }

        if (Status != PaymentStatus.Captured)
        {
            throw new InvalidOperationException("Only captured funds can be refunded.");
        }

        if (!string.Equals(amount.Currency, Amount.Currency, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("A refund must use the payment currency.");
        }

        if (amount.Amount <= 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "A refund must be positive.");
        }

        var cumulativeRefund = RefundedAmount.Add(amount);
        if (cumulativeRefund.Amount > Amount.Amount)
        {
            throw new InvalidOperationException("Refunds cannot exceed captured funds.");
        }

        RefundedAmount = cumulativeRefund;
        RefundOperationId = operationId;
        if (RefundedAmount == Amount)
        {
            Status = PaymentStatus.Refunded;
        }
    }
}