using System.Globalization;
using System.Text;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;
using DinaryPOS.Application.Features.Inventory.GetProducts;
using DinaryPOS.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace DinaryPOS.Infrastructure.Persistence.Repositories;

internal sealed class InventoryRepository : IInventoryRepository
{
    private readonly IDbContextFactory<DinaryPosDbContext> _dbContextFactory;

    public InventoryRepository(IDbContextFactory<DinaryPosDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    public async Task<IReadOnlyList<Product>> GetProductsAsync(
        ProductFilter filter,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        IQueryable<Product> query = db.Products
            .AsNoTracking()
            .AsSplitQuery()
            .Include(p => p.UnitOfMeasure)
            .Include(p => p.Category)
            .Include(p => p.Supplier)
            .Include(p => p.SalesGroupLinks)
                .ThenInclude(l => l.SalesGroup);

        query = filter.Status switch
        {
            ProductStatusFilter.ActiveOnly => query.Where(p => p.IsActive),
            ProductStatusFilter.InactiveOnly => query.Where(p => !p.IsActive),
            ProductStatusFilter.LowStockOnly => query.Where(p => p.IsActive && p.MinStock.HasValue && p.CurrentStock <= p.MinStock.Value),
            _ => query,
        };

        if (filter.CategoryId.HasValue)
        {
            query = query.Where(p => p.CategoryId == filter.CategoryId.Value);
        }

        if (filter.SalesGroupId.HasValue)
        {
            var groupId = filter.SalesGroupId.Value;
            query = query.Where(p => p.SalesGroupLinks.Any(l => l.SalesGroupId == groupId));
        }

        var list = await query
            .OrderByDescending(p => p.IsActive)
            .ThenBy(p => p.Name)
            .ToListAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(filter.SearchText))
        {
            var term = NormalizeSearch(filter.SearchText);
            list = list.Where(p =>
                Matches(p.Name, term) ||
                Matches(p.Barcode, term) ||
                Matches(p.LocationReference, term) ||
                Matches(p.Description, term) ||
                Matches(p.Category?.Name, term) ||
                Matches(p.Supplier?.Name, term))
                .ToList();
        }

        return list;
    }

    public async Task<Product?> GetProductByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        return await db.Products
            .AsNoTracking()
            .Include(p => p.SalesGroupLinks)
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
    }

    public async Task<bool> ActiveBarcodeExistsAsync(
        string barcode,
        Guid? excludeProductId = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var query = db.Products
            .AsNoTracking()
            .Where(p => p.IsActive && p.Barcode == barcode);

        if (excludeProductId.HasValue)
        {
            query = query.Where(p => p.Id != excludeProductId.Value);
        }

        return await query.AnyAsync(cancellationToken);
    }

    public async Task AddProductAsync(Product product, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        db.Products.Add(product);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateProductAsync(Product product, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var existing = await db.Products
            .Include(p => p.SalesGroupLinks)
            .FirstOrDefaultAsync(p => p.Id == product.Id, cancellationToken);

        if (existing is null)
        {
            return;
        }

        db.Entry(existing).CurrentValues.SetValues(product);

        var desiredGroupIds = product.SalesGroupLinks.Select(l => l.SalesGroupId).ToHashSet();
        var toRemove = existing.SalesGroupLinks
            .Where(l => !desiredGroupIds.Contains(l.SalesGroupId))
            .ToList();

        if (toRemove.Count > 0)
        {
            db.SalesGroupProducts.RemoveRange(toRemove);
        }

        var existingGroupIds = existing.SalesGroupLinks.Select(l => l.SalesGroupId).ToHashSet();
        foreach (var link in product.SalesGroupLinks)
        {
            if (!existingGroupIds.Contains(link.SalesGroupId))
            {
                db.SalesGroupProducts.Add(new SalesGroupProduct
                {
                    ProductId = product.Id,
                    SalesGroupId = link.SalesGroupId,
                    DisplayOrder = link.DisplayOrder,
                });
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<InventoryLookupsDto> GetLookupsAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var units = await db.UnitsOfMeasure
            .AsNoTracking()
            .Where(u => u.IsActive)
            .OrderByDescending(u => u.IsDefault)
            .ThenBy(u => u.Name)
            .Select(u => new UnitLookupDto(u.Id, u.Name, u.Symbol, u.IsDefault))
            .ToListAsync(cancellationToken);

        var categories = await db.Categories
            .AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.Name)
            .Select(c => new LookupItemDto(c.Id, c.Name))
            .ToListAsync(cancellationToken);

        var suppliers = await db.Suppliers
            .AsNoTracking()
            .Where(s => s.IsActive)
            .OrderBy(s => s.Name)
            .Select(s => new LookupItemDto(s.Id, s.Name))
            .ToListAsync(cancellationToken);

        var salesGroups = await db.SalesGroups
            .AsNoTracking()
            .Where(g => g.IsActive)
            .OrderBy(g => g.DisplayOrder)
            .ThenBy(g => g.Name)
            .Select(g => new SalesGroupLookupDto(g.Id, g.Name, g.ColorHex, g.IsSystem))
            .ToListAsync(cancellationToken);

        return new InventoryLookupsDto(units, categories, suppliers, salesGroups);
    }

    public async Task<Guid> GetDefaultUnitIdAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var defaultId = await db.UnitsOfMeasure
            .AsNoTracking()
            .Where(u => u.IsActive && u.IsDefault)
            .Select(u => u.Id)
            .FirstOrDefaultAsync(cancellationToken);

        return defaultId != Guid.Empty ? defaultId : DatabaseInitializer.DefaultPieceUnitId;
    }

    public async Task<bool> CategoryNameExistsAsync(string name, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        var normalized = NormalizeSearch(name);
        var names = await db.Categories.AsNoTracking().Select(c => c.Name).ToListAsync(cancellationToken);
        return names.Any(n => NormalizeSearch(n) == normalized);
    }

    public async Task AddCategoryAsync(Category category, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        db.Categories.Add(category);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> SupplierNameExistsAsync(string name, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        var normalized = NormalizeSearch(name);
        var names = await db.Suppliers.AsNoTracking().Select(s => s.Name).ToListAsync(cancellationToken);
        return names.Any(n => NormalizeSearch(n) == normalized);
    }

    public async Task AddSupplierAsync(Supplier supplier, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        db.Suppliers.Add(supplier);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> SalesGroupNameExistsAsync(string name, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        var normalized = NormalizeSearch(name);
        var names = await db.SalesGroups.AsNoTracking().Select(g => g.Name).ToListAsync(cancellationToken);
        return names.Any(n => NormalizeSearch(n) == normalized);
    }

    public async Task<int> GetNextSalesGroupDisplayOrderAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        var max = await db.SalesGroups
            .AsNoTracking()
            .Select(g => (int?)g.DisplayOrder)
            .MaxAsync(cancellationToken);
        return (max ?? -1) + 1;
    }

    public async Task AddSalesGroupAsync(SalesGroup salesGroup, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        db.SalesGroups.Add(salesGroup);
        await db.SaveChangesAsync(cancellationToken);
    }

    private static bool Matches(string? value, string normalizedTerm)
        => !string.IsNullOrWhiteSpace(value) &&
           NormalizeSearch(value).Contains(normalizedTerm, StringComparison.Ordinal);

    private static string NormalizeSearch(string text)
    {
        var decomposed = text.Trim().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(char.ToLowerInvariant(ch));
            }
        }

        return sb.ToString();
    }
}
