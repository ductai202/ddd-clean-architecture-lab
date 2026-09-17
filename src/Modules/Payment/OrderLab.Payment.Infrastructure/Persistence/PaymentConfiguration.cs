using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PaymentAttempt = OrderLab.Payment.Domain.Payments.Payment;

namespace OrderLab.Payment.Infrastructure.Persistence;

internal sealed class PaymentConfiguration : IEntityTypeConfiguration<PaymentAttempt>
{
    public void Configure(EntityTypeBuilder<PaymentAttempt> builder)
    {
        builder.ToTable("payments");
        builder.HasKey(payment => payment.Id);
        builder.Property(payment => payment.OrderId).IsRequired();
        builder.Property(payment => payment.Status).HasConversion<string>().HasMaxLength(64).IsRequired();
        builder.Property(payment => payment.ProviderAttemptId).HasMaxLength(128);
        builder.Property(payment => payment.CaptureOperationId);
        builder.Property(payment => payment.VoidOperationId);
        builder.Property(payment => payment.RefundOperationId);
        builder.Property(payment => payment.CancellationOperationId);
        builder.OwnsOne(payment => payment.Amount, money =>
        {
            money.Property(value => value.Amount).HasColumnName("amount").HasPrecision(18, 2);
            money.Property(value => value.Currency).HasColumnName("currency").HasMaxLength(3);
        });
        builder.OwnsOne(payment => payment.RefundedAmount, money =>
        {
            money.Property(value => value.Amount).HasColumnName("refunded_amount").HasPrecision(18, 2);
            money.Property(value => value.Currency).HasColumnName("refunded_currency").HasMaxLength(3);
        });
    }
}