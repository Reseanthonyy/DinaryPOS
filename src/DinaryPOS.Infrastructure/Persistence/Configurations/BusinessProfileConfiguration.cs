using DinaryPOS.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DinaryPOS.Infrastructure.Persistence.Configurations;

public sealed class BusinessProfileConfiguration : IEntityTypeConfiguration<BusinessProfile>
{
    public void Configure(EntityTypeBuilder<BusinessProfile> builder)
    {
        builder.ToTable("BusinessProfiles");

        builder.HasKey(p => p.Id);

        builder.Property(p => p.BusinessName)
            .IsRequired()
            .HasMaxLength(BusinessProfile.MaxBusinessNameLength);

        builder.Property(p => p.TaxId)
            .HasMaxLength(BusinessProfile.MaxTaxIdLength);

        builder.Property(p => p.Address)
            .HasMaxLength(BusinessProfile.MaxAddressLength);

        builder.Property(p => p.Phone)
            .HasMaxLength(BusinessProfile.MaxPhoneLength);

        builder.Property(p => p.TicketHeader)
            .HasMaxLength(BusinessProfile.MaxTicketHeaderLength);

        builder.Property(p => p.TicketFooter)
            .HasMaxLength(BusinessProfile.MaxTicketFooterLength);

        builder.Property(p => p.LogoRelativePath)
            .HasMaxLength(BusinessProfile.MaxLogoRelativePathLength);

        builder.Property(p => p.CreatedAtUtc)
            .IsRequired();

        builder.Property(p => p.UpdatedAtUtc)
            .IsRequired();

        builder.Property(p => p.IsActive)
            .IsRequired();
    }
}
