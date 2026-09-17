using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OrderLab.BuildingBlocks.Domain;
using OrderLab.Catalog.Domain.Products;

namespace OrderLab.Catalog.Infrastructure.Persistence;

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("products");
        builder.HasKey(product => product.Id);
        builder.Property(product => product.Id)
            .HasConversion(id => id.Value, value => new ProductId(value));
        builder.Property(product => product.Sku).HasMaxLength(64).IsRequired();
        builder.HasIndex(product => product.Sku).IsUnique();
        builder.Property(product => product.Name).HasMaxLength(256).IsRequired();
        builder.Property(product => product.IsSellable).IsRequired();
        builder.OwnsOne(product => product.Price, money =>
        {
            money.Property(value => value.Amount).HasColumnName("price_amount").HasPrecision(18, 2);
            money.Property(value => value.Currency).HasColumnName("price_currency").HasMaxLength(3);
        });
    }
}