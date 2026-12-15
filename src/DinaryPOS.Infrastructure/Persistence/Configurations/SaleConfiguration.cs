using DinaryPOS.Domain.CashRegister;
using DinaryPOS.Domain.Sales;
using DinaryPOS.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DinaryPOS.Infrastructure.Persistence.Configurations;

internal sealed class SaleConfiguration : IEntityTypeConfiguration<Sale>
{
    public void Configure(EntityTypeBuilder<Sale> builder)
    {
        builder.ToTable("Sales");
        builder.HasKey(s => s.Id);

        builder.Property(s => s.Folio).IsRequired();
        builder.HasIndex(s => s.Folio).IsUnique();

        // Store UTC DateTime in SQLite so range queries (>= / <=) and ORDER BY translate natively and use IX_Sales_SoldAtUtc
        builder.Property(s => s.SoldAtUtc)
            .HasConversion(
                v => v.UtcDateTime,
                v => new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)));
        builder.HasIndex(s => s.SoldAtUtc);

        builder.Property(s => s.Subtotal).HasPrecision(18, 2);
        builder.Property(s => s.TaxTotal).HasPrecision(18, 2);
        builder.Property(s => s.DiscountTotal).HasPrecision(18, 2);
        builder.Property(s => s.Total).HasPrecision(18, 2);
        builder.Property(s => s.CashAmount).HasPrecision(18, 2);
        builder.Property(s => s.CardAmount).HasPrecision(18, 2);
        builder.Property(s => s.TransferAmount).HasPrecision(18, 2);
        builder.Property(s => s.ChangeAmount).HasPrecision(18, 2);
        builder.Property(s => s.RefundedAmount).HasPrecision(18, 2);
        builder.Property(s => s.TotalProfit).HasPrecision(18, 2);

        builder.Property(s => s.CustomerNameSnapshot).HasMaxLength(150);
        builder.Property(s => s.UserNameSnapshot).HasMaxLength(150);
        builder.Property(s => s.Notes).HasMaxLength(500);

        builder.HasIndex(s => s.CustomerId);
        builder.HasIndex(s => s.UserId);
        builder.HasIndex(s => s.CashRegisterShiftId);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(s => s.UserId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne<CashRegisterShift>()
            .WithMany()
            .HasForeignKey(s => s.CashRegisterShiftId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasMany(s => s.Items)
            .WithOne()
            .HasForeignKey(i => i.SaleId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(s => s.Items)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
