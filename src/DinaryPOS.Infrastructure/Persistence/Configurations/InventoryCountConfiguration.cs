using DinaryPOS.Domain.InventoryCounts;
using DinaryPOS.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DinaryPOS.Infrastructure.Persistence.Configurations;

internal sealed class InventoryCountConfiguration : IEntityTypeConfiguration<InventoryCount>
{
    public void Configure(EntityTypeBuilder<InventoryCount> builder)
    {
        builder.ToTable("InventoryCounts");
        builder.HasKey(c => c.Id);

        builder.Property(c => c.Folio).IsRequired();
        builder.HasIndex(c => c.Folio).IsUnique();

        builder.Property(c => c.CreatedAtUtc)
            .HasConversion(
                v => v.UtcDateTime,
                v => new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)));

        builder.Property(c => c.UpdatedAtUtc)
            .HasConversion(
                v => v.UtcDateTime,
                v => new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)));

        builder.Property(c => c.CompletedAtUtc)
            .HasConversion(
                v => v.HasValue ? v.Value.UtcDateTime : (DateTime?)null,
                v => v.HasValue ? new DateTimeOffset(DateTime.SpecifyKind(v.Value, DateTimeKind.Utc)) : null);

        builder.HasIndex(c => new { c.Status, c.UpdatedAtUtc });
        builder.HasIndex(c => c.CompletedAtUtc);
        builder.HasIndex(c => c.UserId);

        builder.Property(c => c.TotalOverageUnits).HasPrecision(18, 4);
        builder.Property(c => c.TotalShortageUnits).HasPrecision(18, 4);
        builder.Property(c => c.NetUnitDifference).HasPrecision(18, 4);
        builder.Property(c => c.TotalCostDifference).HasPrecision(18, 2);

        builder.Property(c => c.UserNameSnapshot).HasMaxLength(150);
        builder.Property(c => c.Notes).HasMaxLength(500);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(c => c.UserId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasMany(c => c.Items)
            .WithOne()
            .HasForeignKey(i => i.InventoryCountId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(c => c.Items)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
