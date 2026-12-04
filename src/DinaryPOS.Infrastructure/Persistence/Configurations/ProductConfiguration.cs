using DinaryPOS.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DinaryPOS.Infrastructure.Persistence.Configurations;

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("Products");
        builder.HasKey(p => p.Id);

        builder.Property(p => p.Name)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(p => p.Description)
            .HasMaxLength(1000);

        builder.Property(p => p.LocationReference)
            .HasMaxLength(250);

        builder.Property(p => p.Barcode)
            .HasMaxLength(80);

        builder.Property(p => p.CurrentStock).HasPrecision(18, 4);
        builder.Property(p => p.MinStock).HasPrecision(18, 4);
        builder.Property(p => p.MaxStock).HasPrecision(18, 4);
        builder.Property(p => p.PurchasePrice).HasPrecision(18, 2);
        builder.Property(p => p.SalePrice).HasPrecision(18, 2);
        builder.Property(p => p.WholesaleMinQuantity).HasPrecision(18, 4);
        builder.Property(p => p.WholesalePrice).HasPrecision(18, 2);
        builder.Property(p => p.TaxRate).HasPrecision(5, 2);

        builder.Property(p => p.ImagePath)
            .HasMaxLength(300);

        builder.HasIndex(p => p.Name);

        // Enforce unique barcode only among active products when a barcode is present
        builder.HasIndex(p => p.Barcode)
            .IsUnique()
            .HasFilter("\"Barcode\" IS NOT NULL AND \"IsActive\" = 1");

        builder.HasOne(p => p.UnitOfMeasure)
            .WithMany()
            .HasForeignKey(p => p.UnitOfMeasureId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(p => p.Category)
            .WithMany()
            .HasForeignKey(p => p.CategoryId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(p => p.Supplier)
            .WithMany()
            .HasForeignKey(p => p.SupplierId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.Navigation(p => p.SalesGroupLinks)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
