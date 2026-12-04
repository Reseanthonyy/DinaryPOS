using DinaryPOS.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DinaryPOS.Infrastructure.Persistence.Configurations;

internal sealed class SalesGroupConfiguration : IEntityTypeConfiguration<SalesGroup>
{
    public void Configure(EntityTypeBuilder<SalesGroup> builder)
    {
        builder.ToTable("SalesGroups");
        builder.HasKey(g => g.Id);

        builder.Property(g => g.Name)
            .IsRequired()
            .HasMaxLength(80);

        builder.Property(g => g.ColorHex)
            .HasMaxLength(16);

        builder.HasIndex(g => g.Name)
            .IsUnique();

        builder.Navigation(g => g.Products)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
