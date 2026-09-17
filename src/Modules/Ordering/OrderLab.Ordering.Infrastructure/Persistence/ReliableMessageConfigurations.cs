using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderLab.BuildingBlocks.Outbox;

namespace OrderLab.Ordering.Infrastructure.Persistence;

internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("outbox_messages");
        builder.HasKey(message => message.Id);
        builder.HasIndex(message => new { message.ProcessedAt, message.FailedAt, message.NextAttemptAt });
        builder.HasIndex(message => message.EventId);
        builder.Property(message => message.EventType).HasMaxLength(1024).IsRequired();
        builder.Property(message => message.Payload).HasColumnType("jsonb").IsRequired();
        builder.Property(message => message.LastError).HasMaxLength(512);
    }
}

internal sealed class InboxMessageConfiguration : IEntityTypeConfiguration<InboxMessage>
{
    public void Configure(EntityTypeBuilder<InboxMessage> builder)
    {
        builder.ToTable("inbox_messages");
        builder.HasKey(message => new { message.EventId, message.Consumer });
        builder.Property(message => message.Consumer).HasMaxLength(512);
    }
}

internal sealed class DispatchReceiptConfiguration : IEntityTypeConfiguration<DispatchReceipt>
{
    public void Configure(EntityTypeBuilder<DispatchReceipt> builder)
    {
        builder.ToTable("dispatch_receipts");
        builder.HasKey(receipt => receipt.Id);
        builder.HasIndex(receipt => receipt.EventId).IsUnique();
    }
}