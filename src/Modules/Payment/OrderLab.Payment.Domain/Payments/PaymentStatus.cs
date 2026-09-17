namespace OrderLab.Payment.Domain.Payments;

public enum PaymentStatus
{
    PendingAuthorization,
    Authorized,
    OutcomeUnknown,
    Declined,
    Captured,
    Voided,
    Refunded,
}