namespace OrderLab.Ordering.Domain.Orders;

public enum OrderStatus
{
    PendingPayment,
    PaymentVerificationPending,
    PaymentAuthorized,
    StockReservationPending,
    StockReserved,
    PaymentCapturePending,
    Confirmed,
    CancellationPending,
    Cancelled,
    Failed,
}