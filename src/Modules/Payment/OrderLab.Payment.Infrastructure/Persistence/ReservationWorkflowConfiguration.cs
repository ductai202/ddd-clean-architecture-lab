using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace OrderLab.Payment.Infrastructure.Persistence;

internal sealed class ReservationWorkflowConfiguration : IEntityTypeConfiguration<ReservationWorkflow>
{
    public void Configure(EntityTypeBuilder<ReservationWorkflow> builder)
    {
        builder.ToTable("reservation_workflows");
        builder.HasKey(workflow => workflow.Id);
        builder.Property(workflow => workflow.PaymentId).IsRequired();
        builder.Property(workflow => workflow.OrderId).IsRequired();
        builder.Property(workflow => workflow.IsFailed).IsRequired();
        builder.HasIndex(workflow => workflow.OrderId).IsUnique();
        builder.OwnsMany(workflow => workflow.ExpectedReservations, expectation =>
        {
            expectation.ToTable("reservation_expectations");
            expectation.WithOwner().HasForeignKey("workflow_id");
            expectation.HasKey(item => item.Id);
            expectation.Property(item => item.Id).ValueGeneratedNever();
            expectation.Property(item => item.Sku).HasMaxLength(64).IsRequired();
            expectation.Property(item => item.Quantity).IsRequired();
            expectation.HasIndex(item => item.Sku).IsUnique();
        });
        builder.Navigation(workflow => workflow.ExpectedReservations).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.OwnsMany(workflow => workflow.ReceivedReservations, reservation =>
        {
            reservation.ToTable("received_reservations");
            reservation.WithOwner().HasForeignKey("workflow_id");
            reservation.HasKey(item => item.Id);
            reservation.Property(item => item.Id).ValueGeneratedNever();
            reservation.Property(item => item.ReservationId).IsRequired();
            reservation.Property(item => item.Sku).HasMaxLength(64).IsRequired();
            reservation.Property(item => item.Quantity).IsRequired();
            reservation.HasIndex(item => item.ReservationId).IsUnique();
        });
        builder.Navigation(workflow => workflow.ReceivedReservations).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}