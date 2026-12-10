using System.Globalization;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;
using DinaryPOS.Application.Features.Reports.GetSalesReport;
using DinaryPOS.Application.Features.Sales.CompleteSale;
using DinaryPOS.Application.Features.Sales.GetPosCatalog;
using DinaryPOS.Domain.Common;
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
            var term = SearchTextHelper.Normalize(searchText);
            products = products.Where(p =>
                SearchTextHelper.Matches(p.Name, term) ||
                SearchTextHelper.Matches(p.Barcode, term))
                .ToList();
        }

        return new PosCatalogDto(groups, products);
    }

    public async Task<IReadOnlyList<PosProductDto>> SearchPosProductsAsync(
        string searchText,
        int limit = 12,
        CancellationToken cancellationToken = default)
    {
        var trimmed = searchText?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmed) || limit <= 0)
        {
            return [];
        }

        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var escaped = trimmed
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
        var pattern = $"%{escaped}%";

        var results = await db.Products
            .AsNoTracking()
            .Where(p => p.IsActive &&
                (EF.Functions.Like(p.Name, pattern, "\\") ||
                 (p.Barcode != null && EF.Functions.Like(p.Barcode, pattern, "\\"))))
            .OrderBy(p => p.Name)
            .Take(limit)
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

        if (results.Count >= limit)
        {
            return results;
        }

        var normalizedTerm = SearchTextHelper.Normalize(trimmed);
        var alreadyFoundIds = results.Select(r => r.Id).ToHashSet();
        var remaining = limit - results.Count;

        var candidates = await db.Products
            .AsNoTracking()
            .Where(p => p.IsActive && !alreadyFoundIds.Contains(p.Id))
            .OrderBy(p => p.Name)
            .Select(p => new { p.Id, p.Name, p.Barcode })
            .ToListAsync(cancellationToken);

        var extraIds = candidates
            .Where(c => SearchTextHelper.Matches(c.Name, normalizedTerm) || SearchTextHelper.Matches(c.Barcode, normalizedTerm))
            .Take(remaining)
            .Select(c => c.Id)
            .ToList();

        if (extraIds.Count > 0)
        {
            var extraProducts = await db.Products
                .AsNoTracking()
                .Where(p => extraIds.Contains(p.Id))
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

            results.AddRange(extraProducts);
        }

        return results;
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

    public async Task<Result<CompletedSaleDto>> CompleteSaleAsync(
        CompleteSaleRequest request,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var productIds = request.Items.Select(i => i.ProductId).Distinct().ToList();
        var trackedProducts = await db.Products
            .Include(p => p.UnitOfMeasure)
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);

        var drafts = new List<SaleItemDraft>(request.Items.Count);
        var deductions = new Dictionary<Guid, decimal>();

        foreach (var item in request.Items)
        {
            if (!trackedProducts.TryGetValue(item.ProductId, out var product))
            {
                return Result.Failure<CompletedSaleDto>(
                    DomainError.NotFound(
                        "Sale.ProductNotFound",
                        "Uno de los productos del ticket ya no existe en el catálogo."));
            }

            if (!product.IsActive)
            {
                return Result.Failure<CompletedSaleDto>(
                    DomainError.Conflict(
                        "Sale.InactiveProduct",
                        $"El producto \"{product.Name}\" fue eliminado y ya no está disponible para la venta."));
            }

            decimal effectivePrice;
            bool appliedWholesale;
            if (item.CustomUnitPrice.HasValue)
            {
                effectivePrice = item.CustomUnitPrice.Value;
                appliedWholesale = false;
            }
            else
            {
                effectivePrice = product.GetEffectiveUnitPrice(item.Quantity);
                appliedWholesale = product.HasWholesale && item.Quantity >= product.WholesaleMinQuantity!.Value;
            }

            drafts.Add(new SaleItemDraft(
                ProductId: product.Id,
                ProductName: product.Name,
                BarcodeSnapshot: product.Barcode,
                UnitSymbol: product.UnitOfMeasure?.Symbol ?? "pz",
                Quantity: item.Quantity,
                UnitPrice: effectivePrice,
                PurchasePriceSnapshot: product.PurchasePrice,
                AppliedWholesale: appliedWholesale,
                TaxRate: product.TaxRate,
                DiscountPercent: item.DiscountPercent));

            deductions[product.Id] = deductions.GetValueOrDefault(product.Id) + item.Quantity;
        }

        string? customerNameSnapshot = null;
        if (request.CustomerId.HasValue)
        {
            customerNameSnapshot = await db.Customers
                .AsNoTracking()
                .Where(c => c.Id == request.CustomerId.Value)
                .Select(c => c.Name)
                .FirstOrDefaultAsync(cancellationToken);
        }

        var maxFolio = await db.Sales
            .AsNoTracking()
            .Select(s => (long?)s.Folio)
            .MaxAsync(cancellationToken);
        var nextFolio = (maxFolio ?? 0L) + 1L;

        var saleResult = Sale.Create(
            folio: nextFolio,
            soldAtUtc: utcNow,
            itemDrafts: drafts,
            cashAmount: request.CashAmount,
            cardAmount: request.CardAmount,
            transferAmount: request.TransferAmount,
            customerId: request.CustomerId,
            customerNameSnapshot: customerNameSnapshot,
            notes: request.Notes,
            isExactCashPayment: request.IsQuickPayExact,
            userId: request.UserId,
            userNameSnapshot: request.UserNameSnapshot);

        if (saleResult.IsFailure)
        {
            return Result.Failure<CompletedSaleDto>(saleResult.Error);
        }

        var sale = saleResult.Value;
        db.Sales.Add(sale);

        foreach (var (productId, qty) in deductions)
        {
            trackedProducts[productId].AdjustStockBy(-qty, utcNow);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Result.Success(new CompletedSaleDto(
            SaleId: sale.Id,
            Folio: sale.Folio,
            FolioDisplay: sale.FolioDisplay,
            Total: sale.Total,
            ChangeAmount: sale.ChangeAmount,
            PaymentMethod: sale.PaymentMethod));
    }

    public async Task<SalesReportResultDto> GetSalesReportAsync(
        SalesReportFilter filter,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        IQueryable<Sale> query = db.Sales.AsNoTracking();

        // Native SQLite range filtering using IX_Sales_SoldAtUtc
        if (filter.FromUtc.HasValue)
        {
            var fromUtc = filter.FromUtc.Value.ToUniversalTime();
            query = query.Where(s => s.SoldAtUtc >= fromUtc);
        }

        if (filter.ToUtc.HasValue)
        {
            var toUtc = filter.ToUtc.Value.ToUniversalTime();
            query = query.Where(s => s.SoldAtUtc <= toUtc);
        }

        if (filter.UserId.HasValue)
        {
            var userId = filter.UserId.Value;
            query = query.Where(s => s.UserId == userId);
        }

        var rows = await query
            .OrderBy(s => s.SoldAtUtc)
            .ThenBy(s => s.Folio)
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
                s.Total,
                s.RefundedAmount,
                s.TotalProfit,
                s.Items.Count,
                s.Items.Count(i => !i.IsReturned && (i.PurchasePriceSnapshot == null || i.PurchasePriceSnapshot <= 0m)),
                s.Notes,
                s.UserNameSnapshot,
                s.UserId))
            .ToListAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(filter.SearchText))
        {
            var term = SearchTextHelper.Normalize(filter.SearchText);
            rows = rows.Where(r =>
                SearchTextHelper.Matches(r.FolioDisplay, term) ||
                SearchTextHelper.Matches(r.Folio.ToString(CultureInfo.InvariantCulture), term) ||
                SearchTextHelper.Matches(r.CustomerName, term) ||
                SearchTextHelper.Matches(r.UserName, term) ||
                SearchTextHelper.Matches(r.Notes, term))
                .ToList();
        }

        var activeRows = rows.Where(r => r.Status == SaleStatus.Completed).ToList();
        var summary = new SalesReportSummaryDto(
            ActiveTicketsCount: activeRows.Count,
            CancelledTicketsCount: rows.Count - activeRows.Count,
            SubtotalTotal: activeRows.Sum(r => r.Subtotal),
            TaxTotal: activeRows.Sum(r => r.TaxTotal),
            DiscountTotal: activeRows.Sum(r => r.DiscountTotal),
            TotalSold: activeRows.Sum(r => r.Total),
            TotalProfit: activeRows.Where(r => r.TotalProfit.HasValue).Sum(r => r.TotalProfit!.Value),
            ItemsWithoutCostCount: activeRows.Sum(r => r.ItemsWithoutCostCount));

        return new SalesReportResultDto(rows, summary);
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
                i.Id,
                i.ProductName,
                i.BarcodeSnapshot,
                i.UnitSymbol,
                i.Quantity,
                i.ReturnedQuantity,
                i.UnitPrice,
                i.DiscountPercent,
                i.DiscountAmount,
                i.TaxRate,
                i.Subtotal,
                i.TaxAmount,
                i.LineTotal,
                i.Profit,
                i.IsReturned))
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
            sale.Total,
            sale.CashAmount,
            sale.CardAmount,
            sale.TransferAmount,
            sale.ChangeAmount,
            sale.RefundedAmount,
            sale.TotalProfit,
            sale.Notes,
            items,
            sale.UserNameSnapshot);
    }

    public async Task<Result> CancelSaleAsync(
        Guid saleId,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var sale = await db.Sales
            .Include(s => s.Items)
            .FirstOrDefaultAsync(s => s.Id == saleId, cancellationToken);

        if (sale is null)
        {
            return Result.Failure(DomainError.NotFound("Sale.NotFound", "No se encontró el ticket seleccionado."));
        }

        var cancelResult = sale.Cancel(utcNow);
        if (cancelResult.IsFailure)
        {
            return Result.Failure(cancelResult.Error);
        }

        var stockRestores = cancelResult.Value;
        if (stockRestores.Count > 0)
        {
            var productIds = stockRestores.Keys.ToList();
            var trackedProducts = await db.Products
                .Where(p => productIds.Contains(p.Id))
                .ToListAsync(cancellationToken);

            foreach (var product in trackedProducts)
            {
                if (stockRestores.TryGetValue(product.Id, out var qty))
                {
                    product.AdjustStockBy(qty, utcNow);
                }
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<Result<bool>> ReturnSaleItemAsync(
        Guid saleId,
        Guid saleItemId,
        decimal? quantityToReturn,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var sale = await db.Sales
            .Include(s => s.Items)
            .FirstOrDefaultAsync(s => s.Id == saleId, cancellationToken);

        if (sale is null)
        {
            return Result.Failure<bool>(DomainError.NotFound("Sale.NotFound", "No se encontró el ticket seleccionado."));
        }

        var returnResult = sale.ReturnItem(saleItemId, utcNow, quantityToReturn);
        if (returnResult.IsFailure)
        {
            return Result.Failure<bool>(returnResult.Error);
        }

        var (productId, qtyRestored, ticketCancelled) = returnResult.Value;
        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == productId, cancellationToken);
        product?.AdjustStockBy(qtyRestored, utcNow);

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result.Success(ticketCancelled);
    }
}
