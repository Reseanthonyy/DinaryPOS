using DinaryPOS.Domain.Purchases;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DinaryPOS.Infrastructure.Persistence.Configurations;

internal sealed class PurchaseItemConfiguration : IEntityTypeConfiguration<PurchaseItem>
{
    public void Configure(EntityTypeBuilder<PurchaseItem> builder)
    {
        builder.ToTable("PurchaseItems");
        builder.HasKey(i => i.Id);

        builder.Property(i => i.ProductName)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(i => i.BarcodeSnapshot)
            .HasMaxLength(80);

        builder.Property(i => i.UnitSymbol)
            .IsRequired()
            .HasMaxLength(20);

        builder.Property(i => i.Quantity).HasPrecision(18, 4);
        builder.Property(i => i.BonusQuantity).HasPrecision(18, 4);
        builder.Property(i => i.UnitCost).HasPrecision(18, 2);
        builder.Property(i => i.EffectiveUnitCost).HasPrecision(18, 2);
        builder.Property(i => i.SalePrice).HasPrecision(18, 2);
        builder.Property(i => i.Subtotal).HasPrecision(18, 2);
        builder.Property(i => i.PreviousStockSnapshot).HasPrecision(18, 4);
        builder.Property(i => i.PreviousPurchasePriceSnapshot).HasPrecision(18, 2);
        builder.Property(i => i.AppliedPurchasePrice).HasPrecision(18, 2);

        builder.HasIndex(i => i.PurchaseId);
        builder.HasIndex(i => i.ProductId);
    }
}
