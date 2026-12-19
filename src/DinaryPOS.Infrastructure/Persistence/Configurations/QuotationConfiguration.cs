using DinaryPOS.Domain.Quotations;
using DinaryPOS.Domain.Sales;
using DinaryPOS.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DinaryPOS.Infrastructure.Persistence.Configurations;

internal sealed class QuotationConfiguration : IEntityTypeConfiguration<Quotation>
{
    public void Configure(EntityTypeBuilder<Quotation> builder)
    {
        builder.ToTable("Quotations");
        builder.HasKey(q => q.Id);

        builder.Property(q => q.Folio).IsRequired();
        builder.HasIndex(q => q.Folio).IsUnique();

        builder.Property(q => q.Status).IsRequired();

        builder.Property(q => q.CreatedAtUtc)
            .HasConversion(
                v => v.UtcDateTime,
                v => new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)));

        builder.Property(q => q.UpdatedAtUtc)
            .HasConversion(
                v => v.UtcDateTime,
                v => new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc)));

        builder.Property(q => q.CompletedAtUtc)
            .HasConversion(
                v => v.HasValue ? v.Value.UtcDateTime : (DateTime?)null,
                v => v.HasValue ? new DateTimeOffset(DateTime.SpecifyKind(v.Value, DateTimeKind.Utc)) : (DateTimeOffset?)null);

        builder.HasIndex(q => new { q.Status, q.UpdatedAtUtc });
        builder.HasIndex(q => new { q.Status, q.CompletedAtUtc });
        builder.HasIndex(q => q.CustomerId);
        builder.HasIndex(q => q.UserId);
        builder.HasIndex(q => q.ConvertedSaleId);

        builder.Property(q => q.CustomerNameSnapshot).HasMaxLength(Quotation.MaxSnapshotNameLength);
        builder.Property(q => q.UserNameSnapshot).HasMaxLength(Quotation.MaxSnapshotNameLength);
        builder.Property(q => q.Notes).HasMaxLength(Quotation.MaxNotesLength);
        builder.Property(q => q.ConvertedSaleFolioSnapshot).HasMaxLength(Quotation.MaxSaleFolioSnapshotLength);

        builder.Property(q => q.Subtotal).HasPrecision(18, 2);
        builder.Property(q => q.TaxTotal).HasPrecision(18, 2);
        builder.Property(q => q.DiscountTotal).HasPrecision(18, 2);
        builder.Property(q => q.Total).HasPrecision(18, 2);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(q => q.UserId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne<Sale>()
            .WithMany()
            .HasForeignKey(q => q.ConvertedSaleId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasMany(q => q.Items)
            .WithOne()
            .HasForeignKey(i => i.QuotationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(q => q.Items)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
