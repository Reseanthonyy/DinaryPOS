using DinaryPOS.Domain.Shrinkages;
using DinaryPOS.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DinaryPOS.Infrastructure.Persistence.Configurations;

internal sealed class ShrinkageConfiguration : IEntityTypeConfiguration<Shrinkage>
{
    public void Configure(EntityTypeBuilder<Shrinkage> builder)
    {
        builder.ToTable("Shrinkages");
        builder.HasKey(s => s.Id);

        builder.Property(s => s.Folio).IsRequired();
        builder.HasIndex(s => s.Folio).IsUnique();

        builder.Property(s => s.CreatedAtUtc)
            .HasConversion(
                v => v.UtcDateTime,
                v => new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)));

        builder.Property(s => s.UpdatedAtUtc)
            .HasConversion(
                v => v.UtcDateTime,
                v => new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)));

        builder.Property(s => s.CompletedAtUtc)
            .HasConversion(
                v => v.HasValue ? v.Value.UtcDateTime : (DateTime?)null,
                v => v.HasValue ? new DateTimeOffset(DateTime.SpecifyKind(v.Value, DateTimeKind.Utc)) : null);

        builder.HasIndex(s => new { s.Status, s.CompletedAtUtc });
        builder.HasIndex(s => new { s.Status, s.UpdatedAtUtc });
        builder.HasIndex(s => s.UserId);

        builder.Property(s => s.TotalUnits).HasPrecision(18, 4);
        builder.Property(s => s.TotalCost).HasPrecision(18, 2);

        builder.Property(s => s.UserNameSnapshot).HasMaxLength(150);
        builder.Property(s => s.Notes).HasMaxLength(500);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(s => s.UserId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasMany(s => s.Items)
            .WithOne()
            .HasForeignKey(i => i.ShrinkageId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(s => s.Items)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
