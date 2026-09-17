using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderLab.Inventory.Domain.Stock;

namespace OrderLab.Inventory.Infrastructure.Persistence;

internal sealed class StockItemConfiguration : IEntityTypeConfiguration<StockItem>
{
    public void Configure(EntityTypeBuilder<StockItem> builder)
    {
        builder.ToTable("stock_items");
        builder.HasKey(stockItem => stockItem.Id);
        builder.Property(stockItem => stockItem.Sku).HasMaxLength(64).IsRequired();
        builder.HasIndex(stockItem => stockItem.Sku).IsUnique();
        builder.Property(stockItem => stockItem.AvailableQuantity).IsRequired();
        builder.Property(stockItem => stockItem.Version).IsConcurrencyToken().ValueGeneratedNever();
        builder.OwnsMany(stockItem => stockItem.Reservations, reservation =>
        {
            reservation.ToTable("reservations");
            reservation.WithOwner().HasForeignKey("stock_item_id");
            reservation.HasKey(candidate => candidate.Id);
            reservation.Property(candidate => candidate.Id).ValueGeneratedNever();
            reservation.Property(candidate => candidate.OrderId).IsRequired();
            reservation.Property(candidate => candidate.Quantity).IsRequired();
            reservation.Property(candidate => candidate.IsReleased).IsRequired();
            reservation.HasIndex(candidate => candidate.OrderId).IsUnique();
        });
        builder.Navigation(stockItem => stockItem.Reservations).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}