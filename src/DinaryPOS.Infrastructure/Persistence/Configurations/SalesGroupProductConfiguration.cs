using DinaryPOS.Domain.Inventory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DinaryPOS.Infrastructure.Persistence.Configurations;

internal sealed class SalesGroupProductConfiguration : IEntityTypeConfiguration<SalesGroupProduct>
{
    public void Configure(EntityTypeBuilder<SalesGroupProduct> builder)
    {
        builder.ToTable("SalesGroupProducts");
        builder.HasKey(x => new { x.SalesGroupId, x.ProductId });

        builder.HasOne(x => x.SalesGroup)
            .WithMany(g => g.Products)
            .HasForeignKey(x => x.SalesGroupId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Product)
            .WithMany(p => p.SalesGroupLinks)
            .HasForeignKey(x => x.ProductId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
