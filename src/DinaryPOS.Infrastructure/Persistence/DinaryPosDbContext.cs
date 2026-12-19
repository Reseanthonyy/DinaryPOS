using DinaryPOS.Domain.CashRegister;
using DinaryPOS.Domain.Expenses;
using DinaryPOS.Domain.Inventory;
using DinaryPOS.Domain.InventoryCounts;
using DinaryPOS.Domain.Purchases;
using DinaryPOS.Domain.Quotations;
using DinaryPOS.Domain.Sales;
using DinaryPOS.Domain.Settings;
using DinaryPOS.Domain.Shrinkages;
using DinaryPOS.Domain.Users;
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

    public DbSet<Quotation> Quotations => Set<Quotation>();

    public DbSet<QuotationItem> QuotationItems => Set<QuotationItem>();

    public DbSet<Customer> Customers => Set<Customer>();

    public DbSet<CashRegisterShift> CashRegisterShifts => Set<CashRegisterShift>();

    public DbSet<CashRegisterMovement> CashRegisterMovements => Set<CashRegisterMovement>();

    public DbSet<Purchase> Purchases => Set<Purchase>();

    public DbSet<PurchaseItem> PurchaseItems => Set<PurchaseItem>();

    public DbSet<InventoryCount> InventoryCounts => Set<InventoryCount>();

    public DbSet<InventoryCountItem> InventoryCountItems => Set<InventoryCountItem>();

    public DbSet<Shrinkage> Shrinkages => Set<Shrinkage>();

    public DbSet<ShrinkageItem> ShrinkageItems => Set<ShrinkageItem>();

    public DbSet<ExpenseCategory> ExpenseCategories => Set<ExpenseCategory>();

    public DbSet<Expense> Expenses => Set<Expense>();

    public DbSet<User> Users => Set<User>();

    public DbSet<BusinessProfile> BusinessProfiles => Set<BusinessProfile>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(DinaryPosDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}
