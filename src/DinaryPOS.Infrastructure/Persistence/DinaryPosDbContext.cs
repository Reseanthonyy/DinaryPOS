using DinaryPOS.Domain.Inventory;
using DinaryPOS.Domain.Purchases;
using DinaryPOS.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace DinaryPOS.Infrastructure.Persistence;

public sealed class DinaryPosDbContext : DbContext
{
    public DinaryPosDbContext(DbContextOptions<DinaryPosDbContext> options)
        : base(options)
    {
    }

    public DbSet<Product> Products => Set<Product>();

    public DbSet<UnitOfMeasure> UnitsOfMeasure => Set<UnitOfMeasure>();

    public DbSet<Category> Categories => Set<Category>();

    public DbSet<Supplier> Suppliers => Set<Supplier>();

    public DbSet<SalesGroup> SalesGroups => Set<SalesGroup>();

    public DbSet<SalesGroupProduct> SalesGroupProducts => Set<SalesGroupProduct>();

    public DbSet<Sale> Sales => Set<Sale>();

    public DbSet<SaleItem> SaleItems => Set<SaleItem>();

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<Purchase> Purchases => Set<Purchase>();

    public DbSet<PurchaseItem> PurchaseItems => Set<PurchaseItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(DinaryPosDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}
