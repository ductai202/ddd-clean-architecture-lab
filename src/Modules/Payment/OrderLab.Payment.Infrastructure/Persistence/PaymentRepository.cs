using OrderLab.Payment.Application.Payments;
using PaymentAttempt = OrderLab.Payment.Domain.Payments.Payment;

namespace OrderLab.Payment.Infrastructure.Persistence;

public sealed class PaymentRepository(PaymentDbContext database) : IPaymentRepository
{
    public Task Add(PaymentAttempt payment, CancellationToken cancellationToken) =>
        database.Payments.AddAsync(payment, cancellationToken).AsTask();
}