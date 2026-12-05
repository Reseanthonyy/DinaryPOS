using System.Globalization;
using System.Text;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;
using DinaryPOS.Application.Features.Sales.GetPosCatalog;
using DinaryPOS.Domain.Inventory;
using DinaryPOS.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace DinaryPOS.Infrastructure.Persistence.Repositories;

internal sealed class SaleRepository : ISaleRepository
{
    private readonly IDbContextFactory<DinaryPosDbContext> _dbContextFactory;

    public SaleRepository(IDbContextFactory<DinaryPosDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    public async Task<PosCatalogDto> GetPosCatalogAsync(
        string? searchText = null,
        Guid? salesGroupId = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var groups = await db.SalesGroups
            .AsNoTracking()
            .Where(g => g.IsActive)
            .OrderBy(g => g.DisplayOrder)
            .ThenBy(g => g.Name)
            .Select(g => new SalesGroupLookupDto(g.Id, g.Name, g.ColorHex, g.IsSystem))
            .ToListAsync(cancellationToken);

        IQueryable<Product> query = db.Products
            .AsNoTracking()
            .Where(p => p.IsActive);

        if (salesGroupId.HasValue)
        {
            var groupId = salesGroupId.Value;
            query = query.Where(p => p.SalesGroupLinks.Any(l => l.SalesGroupId == groupId));
        }

        var products = await query
            .OrderBy(p => p.Name)
            .Select(p => new PosProductDto(
                p.Id,
                p.Name,
                p.Barcode,
                p.UnitOfMeasure != null ? p.UnitOfMeasure.Symbol : "pz",
                p.CurrentStock,
                p.SalePrice,
                p.WholesaleMinQuantity,
                p.WholesalePrice,
                p.TaxRate,
                p.ImagePath,
                null))
            .ToListAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(searchText))
        {
            var term = NormalizeSearch(searchText);
            products = products.Where(p =>
                Matches(p.Name, term) ||
                Matches(p.Barcode, term))
                .ToList();
        }

        return new PosCatalogDto(groups, products);
    }

    public async Task<PosProductDto?> FindActiveProductByBarcodeAsync(
        string barcode,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        return await db.Products
            .AsNoTracking()
            .Where(p => p.IsActive && p.Barcode == barcode)
            .Select(p => new PosProductDto(
                p.Id,
                p.Name,
                p.Barcode,
                p.UnitOfMeasure != null ? p.UnitOfMeasure.Symbol : "pz",
                p.CurrentStock,
                p.SalePrice,
                p.WholesaleMinQuantity,
                p.WholesalePrice,
                p.TaxRate,
                p.ImagePath,
                null))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, Product>> GetProductsForSaleAsync(
        IReadOnlyCollection<Guid> productIds,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var products = await db.Products
            .AsNoTracking()
            .Include(p => p.UnitOfMeasure)
            .Where(p => productIds.Contains(p.Id))
            .ToListAsync(cancellationToken);

        return products.ToDictionary(p => p.Id);
    }

    public async Task<long> GetNextFolioAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var maxFolio = await db.Sales
            .AsNoTracking()
            .Select(s => (long?)s.Folio)
            .MaxAsync(cancellationToken);

        return (maxFolio ?? 0L) + 1L;
    }

    public async Task SaveSaleAndDeductStockAsync(
        Sale sale,
        IReadOnlyDictionary<Guid, decimal> stockDeductions,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        db.Sales.Add(sale);

        var productIds = stockDeductions.Keys.ToList();
        var trackedProducts = await db.Products
            .Where(p => productIds.Contains(p.Id))
            .ToListAsync(cancellationToken);

        foreach (var product in trackedProducts)
        {
            if (stockDeductions.TryGetValue(product.Id, out var qty))
            {
                product.AdjustStockBy(-qty, utcNow);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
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
