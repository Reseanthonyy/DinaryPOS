using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;
using DinaryPOS.Application.Features.Sales.CompleteSale;
using DinaryPOS.Application.Features.Sales.GetPosCatalog;
using DinaryPOS.Domain.CashRegister;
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

    public Task<PosCatalogDto> GetPosCatalogAsync(
        string? searchText = null,
        Guid? salesGroupId = null,
        bool defaultToFirstGroup = false,
        CancellationToken cancellationToken = default)
        => Task.Run(async () =>
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

            var groups = await db.SalesGroups
                .AsNoTracking()
                .Where(g => g.IsActive)
                .OrderBy(g => g.DisplayOrder)
                .ThenBy(g => EF.Functions.Collate(g.Name, "NOCASE"))
                .Select(g => new SalesGroupLookupDto(g.Id, g.Name, g.ColorHex, g.IsSystem))
                .ToListAsync(cancellationToken);

            Guid? effectiveGroupId = salesGroupId.HasValue && groups.Any(g => g.Id == salesGroupId.Value)
                ? salesGroupId
                : defaultToFirstGroup
                    ? (groups.Count > 0 ? groups[0].Id : null)
                    : salesGroupId;

            if (defaultToFirstGroup && effectiveGroupId is null)
            {
                return new PosCatalogDto(groups, [], null);
            }

            IQueryable<Product> query = db.Products
                .AsNoTracking()
                .Where(p => p.IsActive);

            if (effectiveGroupId.HasValue)
            {
                var groupId = effectiveGroupId.Value;
                query = query.Where(p => p.SalesGroupLinks.Any(l => l.SalesGroupId == groupId));
            }

            var products = await query
                .OrderBy(p => EF.Functions.Collate(p.Name, "NOCASE"))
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

            return new PosCatalogDto(groups, products, effectiveGroupId);
        }, cancellationToken);

    public Task<IReadOnlyList<PosProductDto>> SearchPosProductsAsync(
        string searchText,
        int limit = 12,
        CancellationToken cancellationToken = default)
    {
        var trimmed = searchText?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmed) || limit <= 0)
        {
            return Task.FromResult<IReadOnlyList<PosProductDto>>([]);
        }

        return Task.Run<IReadOnlyList<PosProductDto>>(async () =>
        {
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
                .OrderBy(p => EF.Functions.Collate(p.Name, "NOCASE"))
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
                .OrderBy(p => EF.Functions.Collate(p.Name, "NOCASE"))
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
                    .OrderBy(p => EF.Functions.Collate(p.Name, "NOCASE"))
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
        }, cancellationToken);
    }

    public Task<PosProductDto?> FindActiveProductByBarcodeAsync(
        string barcode,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(barcode))
        {
            return Task.FromResult<PosProductDto?>(null);
        }

        return Task.Run(async () =>
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

            return await db.Products
                .AsNoTracking()
                .Where(p => p.IsActive && p.Barcode != null && EF.Functions.Collate(p.Barcode, "NOCASE") == barcode)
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
        }, cancellationToken);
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

        Guid? effectiveShiftId = request.CashRegisterShiftId;
        if (!effectiveShiftId.HasValue && request.UserId.HasValue)
        {
            effectiveShiftId = await db.CashRegisterShifts
                .AsNoTracking()
                .Where(s => s.Status == CashRegisterShiftStatus.Open && s.UserId == request.UserId.Value)
                .OrderByDescending(s => s.OpenedAtUtc)
                .Select(s => (Guid?)s.Id)
                .FirstOrDefaultAsync(cancellationToken);
        }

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
            userNameSnapshot: request.UserNameSnapshot,
            cashRegisterShiftId: effectiveShiftId);

        if (saleResult.IsFailure)
        {
            return Result.Failure<CompletedSaleDto>(saleResult.Error);
        }

        var sale = saleResult.Value;
        db.Sales.Add(sale);

        if (request.SourceQuotationId.HasValue)
        {
            var sourceQuotation = await db.Quotations
                .FirstOrDefaultAsync(q => q.Id == request.SourceQuotationId.Value, cancellationToken);
            if (sourceQuotation is null)
            {
                return Result.Failure<CompletedSaleDto>(
                    DomainError.NotFound("Quotation.NotFound", "La cotización de origen ya no existe."));
            }

            var completeQuotationResult = sourceQuotation.MarkCompleted(sale.Id, sale.FolioDisplay, utcNow);
            if (completeQuotationResult.IsFailure)
            {
                return Result.Failure<CompletedSaleDto>(completeQuotationResult.Error);
            }
        }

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
}
