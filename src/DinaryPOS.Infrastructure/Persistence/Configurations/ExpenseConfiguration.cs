using DinaryPOS.Domain.Expenses;
using DinaryPOS.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DinaryPOS.Infrastructure.Persistence.Configurations;

internal sealed class ExpenseConfiguration : IEntityTypeConfiguration<Expense>
{
    public void Configure(EntityTypeBuilder<Expense> builder)
    {
        builder.ToTable("Expenses");
        builder.HasKey(e => e.Id);

        builder.Property(e => e.Concept)
            .IsRequired()
            .HasMaxLength(150);

        builder.Property(e => e.Amount)
            .HasPrecision(18, 2);

        builder.Property(e => e.Notes)
            .HasMaxLength(500);

        builder.Property(e => e.UserNameSnapshot)
            .HasMaxLength(150);

        builder.Property(e => e.CashRegisterFolioSnapshot)
            .HasMaxLength(32);

        builder.Property(e => e.CreatedAtUtc)
            .HasConversion(
                v => v.UtcDateTime,
                v => new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)));

        builder.Property(e => e.UpdatedAtUtc)
            .HasConversion(
                v => v.UtcDateTime,
                v => new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)));

        builder.HasIndex(e => e.ExpenseDate);
        builder.HasIndex(e => e.ExpenseCategoryId);
        builder.HasIndex(e => e.UserId);
        builder.HasIndex(e => e.CashRegisterMovementId);
        builder.HasIndex(e => new { e.RecurringExpenseId, e.RecurringPeriodDate })
            .IsUnique();

        builder.HasOne<ExpenseCategory>()
            .WithMany()
            .HasForeignKey(e => e.ExpenseCategoryId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne<RecurringExpense>()
            .WithMany()
            .HasForeignKey(e => e.RecurringExpenseId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(e => e.UserId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
