using DinaryPOS.Domain.Shrinkage;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DinaryPOS.Infrastructure.Persistence.Configurations;

internal sealed class ShrinkageItemConfiguration : IEntityTypeConfiguration<ShrinkageItem>
{
    public void Configure(EntityTypeBuilder<ShrinkageItem> builder)
    {
        builder.ToTable("ShrinkageItems");
        builder.HasKey(i => i.Id);

        builder.Property(i => i.ProductName)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(i => i.BarcodeSnapshot)
            .HasMaxLength(80);

        builder.Property(i => i.SupplierNameSnapshot)
            .HasMaxLength(150);

        builder.Property(i => i.UnitSymbol)
            .IsRequired()
            .HasMaxLength(20);

        builder.Property(i => i.Quantity).HasPrecision(18, 4);
        builder.Property(i => i.UnitCostSnapshot).HasPrecision(18, 2);
        builder.Property(i => i.UnitSalePriceSnapshot).HasPrecision(18, 2);
        builder.Property(i => i.TotalCostLoss).HasPrecision(18, 2);
        builder.Property(i => i.TotalSaleValueLoss).HasPrecision(18, 2);
        builder.Property(i => i.PreviousStockSnapshot).HasPrecision(18, 4);
        builder.Property(i => i.ActualStockDeducted).HasPrecision(18, 4);

        builder.HasIndex(i => i.ShrinkageId);
        builder.HasIndex(i => i.ProductId);
    }
}
