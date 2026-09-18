using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace OrderLab.Ordering.Infrastructure.Persistence;

internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("audit_entries");
        builder.HasKey(entry => entry.Id);
        builder.Property(entry => entry.Action).HasMaxLength(128).IsRequired();
        builder.Property(entry => entry.ActorId).HasMaxLength(128).IsRequired();
        builder.Property(entry => entry.ActorRole).HasMaxLength(64).IsRequired();
        builder.Property(entry => entry.CorrelationId).HasMaxLength(255);
        builder.Property(entry => entry.OccurredAt).IsRequired();
        builder.HasIndex(entry => entry.OrderId);
        builder.HasIndex(entry => entry.OccurredAt);
    }
}