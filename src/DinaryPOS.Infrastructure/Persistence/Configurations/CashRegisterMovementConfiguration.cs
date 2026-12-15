using DinaryPOS.Domain.CashRegister;
using DinaryPOS.Domain.Expenses;
using DinaryPOS.Domain.Purchases;
using DinaryPOS.Domain.Sales;
using DinaryPOS.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DinaryPOS.Infrastructure.Persistence.Configurations;

internal sealed class CashRegisterMovementConfiguration : IEntityTypeConfiguration<CashRegisterMovement>
{
    public void Configure(EntityTypeBuilder<CashRegisterMovement> builder)
    {
        builder.ToTable("CashRegisterMovements");
        builder.HasKey(m => m.Id);

        builder.Property(m => m.Amount).HasPrecision(18, 2);
        builder.Property(m => m.Concept).IsRequired().HasMaxLength(150);
        builder.Property(m => m.Notes).HasMaxLength(500);
        builder.Property(m => m.PurchaseFolioSnapshot).HasMaxLength(32);
        builder.Property(m => m.ExpenseCategoryNameSnapshot).HasMaxLength(80);
        builder.Property(m => m.SaleFolioSnapshot).HasMaxLength(32);
        builder.Property(m => m.UserNameSnapshot).HasMaxLength(150);

        builder.Property(m => m.OccurredAtUtc)
            .HasConversion(
                v => v.UtcDateTime,
                v => new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)));

        builder.HasIndex(m => m.CashRegisterShiftId);
        builder.HasIndex(m => m.Type);
        builder.HasIndex(m => m.PurchaseId)
            .IsUnique()
            .HasFilter("\"PurchaseId\" IS NOT NULL");
        builder.HasIndex(m => m.ExpenseId);
        builder.HasIndex(m => m.SaleId);

        builder.HasOne<Purchase>()
            .WithMany()
            .HasForeignKey(m => m.PurchaseId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne<Expense>()
            .WithMany()
            .HasForeignKey(m => m.ExpenseId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne<Sale>()
            .WithMany()
            .HasForeignKey(m => m.SaleId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(m => m.UserId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
