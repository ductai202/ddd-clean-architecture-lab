using PaymentAttempt = OrderLab.Payment.Domain.Payments.Payment;

namespace OrderLab.Payment.Application.Payments;

public interface IPaymentRepository
{
    Task Add(PaymentAttempt payment, CancellationToken cancellationToken);
}