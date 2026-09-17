using Microsoft.EntityFrameworkCore;
using OrderLab.BuildingBlocks.Outbox;
using PaymentAttempt = OrderLab.Payment.Domain.Payments.Payment;

namespace OrderLab.Payment.Infrastructure.Persistence;

public sealed class PaymentDbContext(DbContextOptions<PaymentDbContext> options) : DbContext(options)
{
    public DbSet<PaymentAttempt> Payments => Set<PaymentAttempt>();

    public DbSet<ReservationWorkflow> ReservationWorkflows => Set<ReservationWorkflow>();

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<InboxMessage> InboxMessages => Set<InboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("payment");
        modelBuilder.ApplyConfiguration(new PaymentConfiguration());
        modelBuilder.ApplyConfiguration(new ReservationWorkflowConfiguration());
        modelBuilder.ApplyConfiguration(new OutboxMessageConfiguration());
        modelBuilder.ApplyConfiguration(new InboxMessageConfiguration());
    }
}