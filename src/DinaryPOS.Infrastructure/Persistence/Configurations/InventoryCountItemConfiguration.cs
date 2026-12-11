using DinaryPOS.Domain.InventoryCounts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DinaryPOS.Infrastructure.Persistence.Configurations;

internal sealed class InventoryCountItemConfiguration : IEntityTypeConfiguration<InventoryCountItem>
{
    public void Configure(EntityTypeBuilder<InventoryCountItem> builder)
    {
        builder.ToTable("InventoryCountItems");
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

        builder.Property(i => i.PreviousStockSnapshot).HasPrecision(18, 4);
        builder.Property(i => i.CountedQuantity).HasPrecision(18, 4);
        builder.Property(i => i.Difference).HasPrecision(18, 4);
        builder.Property(i => i.UnitCostSnapshot).HasPrecision(18, 2);
        builder.Property(i => i.CostDifference).HasPrecision(18, 2);

        builder.HasIndex(i => i.InventoryCountId);
        builder.HasIndex(i => i.ProductId);
    }
}
