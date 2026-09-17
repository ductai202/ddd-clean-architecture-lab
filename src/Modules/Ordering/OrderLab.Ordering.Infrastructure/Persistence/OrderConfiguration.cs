using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderLab.Ordering.Domain.Orders;

namespace OrderLab.Ordering.Infrastructure.Persistence;

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("orders");
        builder.HasKey(order => order.Id);
        builder.Property(order => order.CustomerId).IsRequired();
        builder.Property(order => order.Status).HasConversion<string>().HasMaxLength(64).IsRequired();
        builder.Property(order => order.Version).IsConcurrencyToken().ValueGeneratedNever();
        builder.Property(order => order.ReservationsReleased).IsRequired();
        builder.OwnsOne(order => order.Total, money =>
        {
            money.Property(value => value.Amount).HasColumnName("total_amount").HasPrecision(18, 2);
            money.Property(value => value.Currency).HasColumnName("total_currency").HasMaxLength(3);
        });
        builder.OwnsMany(order => order.Items, item =>
        {
            item.ToTable("order_items");
            item.WithOwner().HasForeignKey("order_id");
            item.Property<Guid>("id");
            item.HasKey("id");
            item.Property(value => value.Sku).HasMaxLength(64).IsRequired();
            item.Property(value => value.ProductName).HasMaxLength(256).IsRequired();
            item.Property(value => value.Quantity).IsRequired();
            item.OwnsOne(value => value.UnitPrice, money =>
            {
                money.Property(price => price.Amount).HasColumnName("unit_price_amount").HasPrecision(18, 2);
                money.Property(price => price.Currency).HasColumnName("unit_price_currency").HasMaxLength(3);
            });
        });
        builder.Navigation(order => order.Items).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}