using System.Globalization;
using System.Text;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;
using DinaryPOS.Application.Features.Reports.GetSalesReport;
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

    public async Task<IReadOnlyList<SaleReportRowDto>> GetSalesReportAsync(
        SalesReportFilter filter,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var rows = await db.Sales
            .AsNoTracking()
            .OrderByDescending(s => s.Folio)
            .Select(s => new SaleReportRowDto(
                s.Id,
                s.Folio,
                $"#{s.Folio:D6}",
                s.SoldAtUtc,
                s.CustomerNameSnapshot,
                s.PaymentMethod,
                s.Status,
                s.Subtotal,
                s.TaxTotal,
                s.DiscountTotal,
                s.TipAmount,
                s.BankCommissionAmount,
                s.Total,
                s.TotalProfit,
                s.Items.Count,
                s.Notes))
            .ToListAsync(cancellationToken);

        if (filter.FromUtc.HasValue)
        {
            rows = rows.Where(r => r.SoldAtUtc >= filter.FromUtc.Value).ToList();
        }

        if (filter.ToUtc.HasValue)
        {
            rows = rows.Where(r => r.SoldAtUtc <= filter.ToUtc.Value).ToList();
        }

        if (!string.IsNullOrWhiteSpace(filter.SearchText))
        {
            var term = NormalizeSearch(filter.SearchText);
            rows = rows.Where(r =>
                Matches(r.FolioDisplay, term) ||
                Matches(r.Folio.ToString(CultureInfo.InvariantCulture), term) ||
                Matches(r.CustomerName, term) ||
                Matches(r.Notes, term))
                .ToList();
        }

        return rows;
    }

    public async Task<SaleDetailDto?> GetSaleDetailAsync(
        Guid saleId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var sale = await db.Sales
            .AsNoTracking()
            .Include(s => s.Items)
            .FirstOrDefaultAsync(s => s.Id == saleId, cancellationToken);

        if (sale is null)
        {
            return null;
        }

        var items = sale.Items
            .Select(i => new SaleDetailItemDto(
                i.ProductName,
                i.BarcodeSnapshot,
                i.UnitSymbol,
                i.Quantity,
                i.UnitPrice,
                i.DiscountPercent,
                i.DiscountAmount,
                i.TaxRate,
                i.Subtotal,
                i.TaxAmount,
                i.LineTotal,
                i.Profit))
            .ToList();

        return new SaleDetailDto(
            sale.Id,
            sale.Folio,
            sale.FolioDisplay,
            sale.SoldAtUtc,
            sale.CustomerNameSnapshot,
            sale.PaymentMethod,
            sale.Status,
            sale.Subtotal,
            sale.TaxTotal,
            sale.DiscountTotal,
            sale.TipAmount,
            sale.BankCommissionAmount,
            sale.Total,
            sale.CashAmount,
            sale.CardAmount,
            sale.TransferAmount,
            sale.ChangeAmount,
            sale.TotalProfit,
            sale.Notes,
            items);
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
