using DinaryPOS.Domain.CashRegister;
using DinaryPOS.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DinaryPOS.Infrastructure.Persistence.Configurations;

internal sealed class CashRegisterShiftConfiguration : IEntityTypeConfiguration<CashRegisterShift>
{
    public void Configure(EntityTypeBuilder<CashRegisterShift> builder)
    {
        builder.ToTable("CashRegisterShifts");
        builder.HasKey(s => s.Id);

        builder.Property(s => s.Folio).IsRequired();
        builder.HasIndex(s => s.Folio).IsUnique();

        builder.Property(s => s.UserNameSnapshot).HasMaxLength(150);
        builder.Property(s => s.ClosingNotes).HasMaxLength(500);

        builder.Property(s => s.OpeningFund).HasPrecision(18, 2);
        builder.Property(s => s.ExpectedCash).HasPrecision(18, 2);
        builder.Property(s => s.ExpectedCard).HasPrecision(18, 2);
        builder.Property(s => s.ExpectedTransfer).HasPrecision(18, 2);
        builder.Property(s => s.CountedCash).HasPrecision(18, 2);
        builder.Property(s => s.CountedCard).HasPrecision(18, 2);
        builder.Property(s => s.CountedTransfer).HasPrecision(18, 2);
        builder.Property(s => s.CashDifference).HasPrecision(18, 2);
        builder.Property(s => s.CardDifference).HasPrecision(18, 2);
        builder.Property(s => s.TransferDifference).HasPrecision(18, 2);

        builder.Property(s => s.OpenedAtUtc)
            .HasConversion(
                v => v.UtcDateTime,
                v => new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)));

        builder.Property(s => s.ClosedAtUtc)
            .HasConversion(
                v => v.HasValue ? v.Value.UtcDateTime : (DateTime?)null,
                v => v.HasValue ? new DateTimeOffset(DateTime.SpecifyKind(v.Value, DateTimeKind.Utc)) : null);

        builder.HasIndex(s => s.Status);
        builder.HasIndex(s => s.UserId);
        builder.HasIndex(s => s.OpenedAtUtc);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(s => s.UserId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasMany(s => s.Movements)
            .WithOne()
            .HasForeignKey(m => m.CashRegisterShiftId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(s => s.Movements)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
