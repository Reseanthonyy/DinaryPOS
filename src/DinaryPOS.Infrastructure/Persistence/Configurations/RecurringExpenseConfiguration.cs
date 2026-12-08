using DinaryPOS.Domain.Expenses;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DinaryPOS.Infrastructure.Persistence.Configurations;

internal sealed class RecurringExpenseConfiguration : IEntityTypeConfiguration<RecurringExpense>
{
    public void Configure(EntityTypeBuilder<RecurringExpense> builder)
    {
        builder.ToTable("RecurringExpenses");
        builder.HasKey(r => r.Id);

        builder.Property(r => r.Concept)
            .IsRequired()
            .HasMaxLength(150);

        builder.Property(r => r.DefaultAmount)
            .HasPrecision(18, 2);

        builder.Property(r => r.Notes)
            .HasMaxLength(500);

        builder.Property(r => r.CreatedAtUtc)
            .HasConversion(
                v => v.UtcDateTime,
                v => new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)));

        builder.Property(r => r.UpdatedAtUtc)
            .HasConversion(
                v => v.UtcDateTime,
                v => new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)));

        builder.HasIndex(r => new { r.IsActive, r.NextDueDate });

        builder.HasOne<ExpenseCategory>()
            .WithMany()
            .HasForeignKey(r => r.ExpenseCategoryId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
