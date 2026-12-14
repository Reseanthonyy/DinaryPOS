using System.Globalization;
using System.Linq.Expressions;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Purchases.GetPurchaseCatalog;
using DinaryPOS.Application.Features.Purchases.GetPurchaseDetail;
using DinaryPOS.Application.Features.Purchases.GetPurchases;
using DinaryPOS.Application.Features.Purchases.SavePurchase;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Inventory;
using DinaryPOS.Domain.Purchases;
using Microsoft.EntityFrameworkCore;

namespace DinaryPOS.Infrastructure.Persistence.Repositories;

internal sealed class PurchaseRepository : IPurchaseRepository
{
    private const int SqlChunkSize = 500;

    private static readonly Expression<Func<Product, PurchaseCatalogProductDto>> ToCatalogDto = p =>
        new PurchaseCatalogProductDto(
            p.Id,
            p.Name,
            p.Barcode,
            p.UnitOfMeasure != null ? p.UnitOfMeasure.Symbol : "pz",
            p.CurrentStock,
            p.MinStock,
            p.SupplierId,
            p.Supplier != null ? p.Supplier.Name : null,
            p.Category != null ? p.Category.Name : null,
            p.PurchasePrice,
            p.SalePrice);

    private readonly IDbContextFactory<DinaryPosDbContext> _dbContextFactory;

    public PurchaseRepository(IDbContextFactory<DinaryPosDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    private sealed record PurchaseSearchCandidate(
        Guid Id,
        string Name,
        string? Barcode,
        string? CategoryName,
        string? SupplierName);

    public async Task<PagedResult<PurchaseCatalogProductDto>> GetCatalogPageAsync(
        PurchaseCatalogFilter filter,
        PageRequest pageRequest,
        CancellationToken cancellationToken = default)
    {
        return await Task.Run(async () =>
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

            var baseQuery = db.Products
                .AsNoTracking()
                .Where(p => p.IsActive);

            if (filter.SupplierId.HasValue)
            {
                var supplierId = filter.SupplierId.Value;
                baseQuery = baseQuery.Where(p => p.SupplierId == supplierId);
            }

            var pageSize = pageRequest.NormalizedPageSize;
            var requestedPage = pageRequest.NormalizedPageNumber;

            if (!string.IsNullOrWhiteSpace(filter.SearchText))
            {
                var term = SearchTextHelper.Normalize(filter.SearchText);

                var candidates = await baseQuery
                    .OrderBy(p => EF.Functions.Collate(p.Name, "NOCASE"))
                    .ThenBy(p => p.Id)
                    .Select(p => new PurchaseSearchCandidate(
                        p.Id,
                        p.Name,
                        p.Barcode,
                        p.Category != null ? p.Category.Name : null,
                        p.Supplier != null ? p.Supplier.Name : null))
                    .ToListAsync(cancellationToken);

                cancellationToken.ThrowIfCancellationRequested();

                var matched = candidates
                    .Where(c => MatchesCandidate(c, term))
                    .ToList();

                var totalMatched = matched.Count;
                var totalMatchedPages = pageSize is > 0
                    ? Math.Max(1, (int)Math.Ceiling(totalMatched / (double)pageSize.Value))
                    : 1;
                var clampedMatchedPage = Math.Clamp(requestedPage, 1, totalMatchedPages);

                IEnumerable<PurchaseSearchCandidate> pagedCandidates = matched;
                if (pageSize is > 0)
                {
                    pagedCandidates = matched
                        .Skip((clampedMatchedPage - 1) * pageSize.Value)
                        .Take(pageSize.Value);
                }

                var pageIds = pagedCandidates.Select(c => c.Id).ToList();
                if (pageIds.Count == 0)
                {
                    return new PagedResult<PurchaseCatalogProductDto>([], totalMatched, clampedMatchedPage, pageSize);
                }

                var hydratedMap = new Dictionary<Guid, PurchaseCatalogProductDto>(pageIds.Count);
                for (var offset = 0; offset < pageIds.Count; offset += SqlChunkSize)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var chunkIds = pageIds.GetRange(offset, Math.Min(SqlChunkSize, pageIds.Count - offset));
                    var chunkDtos = await db.Products
                        .AsNoTracking()
                        .Where(p => chunkIds.Contains(p.Id))
                        .Select(ToCatalogDto)
                        .ToListAsync(cancellationToken);

                    foreach (var dto in chunkDtos)
                    {
                        hydratedMap[dto.Id] = dto;
                    }
                }

                var orderedItems = new List<PurchaseCatalogProductDto>(pageIds.Count);
                foreach (var id in pageIds)
                {
                    if (hydratedMap.TryGetValue(id, out var dto))
                    {
                        orderedItems.Add(dto);
                    }
                }

                return new PagedResult<PurchaseCatalogProductDto>(orderedItems, totalMatched, clampedMatchedPage, pageSize);
            }

            var totalCount = await baseQuery.CountAsync(cancellationToken);
            var totalPages = pageSize is > 0
                ? Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize.Value))
                : 1;
            var clampedPage = Math.Clamp(requestedPage, 1, totalPages);

            if (totalCount == 0)
            {
                return new PagedResult<PurchaseCatalogProductDto>([], 0, clampedPage, pageSize);
            }

            IQueryable<Product> sortedQuery = baseQuery
                .OrderBy(p => EF.Functions.Collate(p.Name, "NOCASE"))
                .ThenBy(p => p.Id);

            if (pageSize is > 0)
            {
                sortedQuery = sortedQuery
                    .Skip((clampedPage - 1) * pageSize.Value)
                    .Take(pageSize.Value);
            }

            var items = await sortedQuery
                .Select(ToCatalogDto)
                .ToListAsync(cancellationToken);

            return new PagedResult<PurchaseCatalogProductDto>(items, totalCount, clampedPage, pageSize);
        }, cancellationToken);
    }

    public async Task<PurchaseCatalogProductDto?> FindActiveProductByBarcodeAsync(
        string barcode,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var exact = await db.Products
            .AsNoTracking()
            .Where(p => p.IsActive && p.Barcode == barcode)
            .Select(ToCatalogDto)
            .FirstOrDefaultAsync(cancellationToken);

        if (exact is not null)
        {
            return exact;
        }

        return await db.Products
            .AsNoTracking()
            .Where(p => p.IsActive && p.Barcode != null && EF.Functions.Collate(p.Barcode, "NOCASE") == barcode)
            .Select(ToCatalogDto)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, PurchaseCatalogProductDto>> GetActiveProductsByIdsAsync(
        IReadOnlyCollection<Guid> productIds,
        CancellationToken cancellationToken = default)
    {
        if (productIds.Count == 0)
        {
            return new Dictionary<Guid, PurchaseCatalogProductDto>();
        }

        var distinctIds = productIds.Distinct().ToList();
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var result = new Dictionary<Guid, PurchaseCatalogProductDto>(distinctIds.Count);
        for (var offset = 0; offset < distinctIds.Count; offset += SqlChunkSize)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var chunkIds = distinctIds.GetRange(offset, Math.Min(SqlChunkSize, distinctIds.Count - offset));
            var chunkDtos = await db.Products
                .AsNoTracking()
                .Where(p => p.IsActive && chunkIds.Contains(p.Id))
                .Select(ToCatalogDto)
                .ToListAsync(cancellationToken);

            foreach (var dto in chunkDtos)
            {
                result[dto.Id] = dto;
            }
        }

        return result;
    }

    private static bool MatchesCandidate(PurchaseSearchCandidate c, string term) =>
        SearchTextHelper.Matches(c.Name, term) ||
        SearchTextHelper.Matches(c.Barcode, term) ||
        SearchTextHelper.Matches(c.CategoryName, term) ||
        SearchTextHelper.Matches(c.SupplierName, term);

    private sealed record PurchaseListSearchCandidate(
        Guid Id,
        long Folio,
        string? SupplierName,
        string? UserName,
        string? Notes);

    public async Task<IReadOnlyList<PurchaseSummaryDto>> GetPurchasesAsync(
        PurchaseStatus status,
        string? searchText = null,
        CancellationToken cancellationToken = default)
    {
        var page = await GetPurchasesPageAsync(status, new PageRequest(1, null), searchText, cancellationToken);
        return page.Items;
    }

    public async Task<PagedResult<PurchaseSummaryDto>> GetPurchasesPageAsync(
        PurchaseStatus status,
        PageRequest pageRequest,
        string? searchText = null,
        CancellationToken cancellationToken = default)
    {
        return await Task.Run(async () =>
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

            var baseQuery = db.Purchases
                .AsNoTracking()
                .Where(p => p.Status == status);

            var pageSize = pageRequest.NormalizedPageSize;
            var requestedPage = pageRequest.NormalizedPageNumber;

            if (!string.IsNullOrWhiteSpace(searchText))
            {
                var term = SearchTextHelper.Normalize(searchText);

                var candidates = await baseQuery
                    .OrderByDescending(p => p.CompletedAtUtc ?? p.UpdatedAtUtc)
                    .ThenByDescending(p => p.Folio)
                    .ThenByDescending(p => p.Id)
                    .Select(p => new PurchaseListSearchCandidate(
                        p.Id,
                        p.Folio,
                        p.SupplierNameSnapshot,
                        p.UserNameSnapshot,
                        p.Notes))
                    .ToListAsync(cancellationToken);

                cancellationToken.ThrowIfCancellationRequested();

                var matched = candidates
                    .Where(c => MatchesListCandidate(c, term))
                    .ToList();

                var totalMatched = matched.Count;
                var totalMatchedPages = pageSize is > 0
                    ? Math.Max(1, (int)Math.Ceiling(totalMatched / (double)pageSize.Value))
                    : 1;
                var clampedMatchedPage = Math.Clamp(requestedPage, 1, totalMatchedPages);

                IEnumerable<PurchaseListSearchCandidate> pagedCandidates = matched;
                if (pageSize is > 0)
                {
                    pagedCandidates = matched
                        .Skip((clampedMatchedPage - 1) * pageSize.Value)
                        .Take(pageSize.Value);
                }

                var pageIds = pagedCandidates.Select(c => c.Id).ToList();
                if (pageIds.Count == 0)
                {
                    return new PagedResult<PurchaseSummaryDto>([], totalMatched, clampedMatchedPage, pageSize);
                }

                var hydratedMap = new Dictionary<Guid, PurchaseSummaryDto>(pageIds.Count);
                for (var offset = 0; offset < pageIds.Count; offset += SqlChunkSize)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var chunkIds = pageIds.GetRange(offset, Math.Min(SqlChunkSize, pageIds.Count - offset));
                    var chunkDtos = await ProjectPurchaseSummariesAsync(
                        db.Purchases.AsNoTracking().Where(p => chunkIds.Contains(p.Id)),
                        cancellationToken);

                    foreach (var dto in chunkDtos)
                    {
                        hydratedMap[dto.Id] = dto;
                    }
                }

                var orderedItems = new List<PurchaseSummaryDto>(pageIds.Count);
                foreach (var id in pageIds)
                {
                    if (hydratedMap.TryGetValue(id, out var dto))
                    {
                        orderedItems.Add(dto);
                    }
                }

                return new PagedResult<PurchaseSummaryDto>(orderedItems, totalMatched, clampedMatchedPage, pageSize);
            }

            var totalCount = await baseQuery.CountAsync(cancellationToken);
            var totalPages = pageSize is > 0
                ? Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize.Value))
                : 1;
            var clampedPage = Math.Clamp(requestedPage, 1, totalPages);

            if (totalCount == 0)
            {
                return new PagedResult<PurchaseSummaryDto>([], 0, clampedPage, pageSize);
            }

            IQueryable<Purchase> sortedQuery = baseQuery
                .OrderByDescending(p => p.CompletedAtUtc ?? p.UpdatedAtUtc)
                .ThenByDescending(p => p.Folio)
                .ThenByDescending(p => p.Id);

            if (pageSize is > 0)
            {
                sortedQuery = sortedQuery
                    .Skip((clampedPage - 1) * pageSize.Value)
                    .Take(pageSize.Value);
            }

            var items = await ProjectPurchaseSummariesAsync(sortedQuery, cancellationToken);
            return new PagedResult<PurchaseSummaryDto>(items, totalCount, clampedPage, pageSize);
        }, cancellationToken);
    }

    private static async Task<List<PurchaseSummaryDto>> ProjectPurchaseSummariesAsync(
        IQueryable<Purchase> query,
        CancellationToken cancellationToken)
    {
        var raw = await query
            .Select(p => new
            {
                p.Id,
                p.Folio,
                p.Status,
                p.CreatedAtUtc,
                p.UpdatedAtUtc,
                p.CompletedAtUtc,
                p.SupplierId,
                p.SupplierNameSnapshot,
                p.UserNameSnapshot,
                p.Notes,
                p.AveragePurchasePrice,
                p.Total,
                ItemsCount = p.Items.Count(),
                TotalUnitsReceived = (p.Items.Sum(i => (decimal?)i.Quantity) ?? 0m) +
                                     (p.Items.Sum(i => (decimal?)i.BonusQuantity) ?? 0m),
            })
            .ToListAsync(cancellationToken);

        return raw.Select(p => new PurchaseSummaryDto(
            Id: p.Id,
            Folio: p.Folio,
            FolioDisplay: $"#C{p.Folio:D5}",
            Status: p.Status,
            CreatedAtUtc: p.CreatedAtUtc,
            UpdatedAtUtc: p.UpdatedAtUtc,
            CompletedAtUtc: p.CompletedAtUtc,
            SupplierId: p.SupplierId,
            SupplierName: p.SupplierNameSnapshot,
            Notes: p.Notes,
            AveragePurchasePrice: p.AveragePurchasePrice,
            ItemsCount: p.ItemsCount,
            TotalUnitsReceived: PurchasePricingCalculator.RoundQuantity(p.TotalUnitsReceived),
            Total: p.Total,
            UserName: p.UserNameSnapshot))
            .ToList();
    }

    private static bool MatchesListCandidate(PurchaseListSearchCandidate c, string term)
    {
        var folioDisplay = $"#C{c.Folio:D5}";
        return SearchTextHelper.Matches(folioDisplay, term) ||
               SearchTextHelper.Matches(c.Folio.ToString(CultureInfo.InvariantCulture), term) ||
               SearchTextHelper.Matches(c.SupplierName, term) ||
               SearchTextHelper.Matches(c.UserName, term) ||
               SearchTextHelper.Matches(c.Notes, term);
    }

    public async Task<PurchaseDetailDto?> GetPurchaseDetailAsync(
        Guid purchaseId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var purchase = await db.Purchases
            .AsNoTracking()
            .Include(p => p.Items)
            .FirstOrDefaultAsync(p => p.Id == purchaseId, cancellationToken);

        if (purchase is null)
        {
            return null;
        }

        var productIds = purchase.Items.Select(i => i.ProductId).Distinct().ToList();
        var activeProductIds = await db.Products
            .AsNoTracking()
            .Where(p => productIds.Contains(p.Id) && p.IsActive)
            .Select(p => p.Id)
            .ToHashSetAsync(cancellationToken);

        var items = purchase.Items
            .Select(i => new PurchaseDetailItemDto(
                Id: i.Id,
                ProductId: i.ProductId,
                ProductName: i.ProductName,
                BarcodeSnapshot: i.BarcodeSnapshot,
                UnitSymbol: i.UnitSymbol,
                Quantity: i.Quantity,
                BonusQuantity: i.BonusQuantity,
                TotalReceivedQuantity: i.TotalReceivedQuantity,
                ProrateBonusIntoCost: i.ProrateBonusIntoCost,
                UnitCost: i.UnitCost,
                EffectiveUnitCost: i.EffectiveUnitCost,
                SalePrice: i.SalePrice,
                Subtotal: i.Subtotal,
                PreviousStockSnapshot: i.PreviousStockSnapshot,
                PreviousPurchasePriceSnapshot: i.PreviousPurchasePriceSnapshot,
                AppliedPurchasePrice: i.AppliedPurchasePrice,
                IsProductActive: activeProductIds.Contains(i.ProductId)))
            .ToList();

        return new PurchaseDetailDto(
            Id: purchase.Id,
            Folio: purchase.Folio,
            FolioDisplay: purchase.FolioDisplay,
            Status: purchase.Status,
            CreatedAtUtc: purchase.CreatedAtUtc,
            UpdatedAtUtc: purchase.UpdatedAtUtc,
            CompletedAtUtc: purchase.CompletedAtUtc,
            SupplierId: purchase.SupplierId,
            SupplierName: purchase.SupplierNameSnapshot,
            Notes: purchase.Notes,
            AveragePurchasePrice: purchase.AveragePurchasePrice,
            Total: purchase.Total,
            Items: items,
            UserName: purchase.UserNameSnapshot);
    }

    public async Task<Result<SavedPurchaseDto>> SavePurchaseAsync(
        SavePurchaseRequest request,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        string? supplierNameSnapshot = null;
        if (request.SupplierId.HasValue)
        {
            var supplier = await db.Suppliers
                .AsNoTracking()
                .Where(s => s.Id == request.SupplierId.Value)
                .Select(s => new { s.Name })
                .FirstOrDefaultAsync(cancellationToken);

            if (supplier is null)
            {
                return Result.Failure<SavedPurchaseDto>(
                    DomainError.NotFound("Purchase.SupplierNotFound", "El proveedor seleccionado ya no existe."));
            }

            supplierNameSnapshot = supplier.Name;
        }

        var distinctProductIds = request.Items
            .Select(i => i.ProductId)
            .Distinct()
            .ToList();

        var trackedProducts = await db.Products
            .Include(p => p.UnitOfMeasure)
            .Where(p => distinctProductIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);

        var drafts = new List<PurchaseItemDraft>(request.Items.Count);
        foreach (var itemReq in request.Items)
        {
            if (!trackedProducts.TryGetValue(itemReq.ProductId, out var product))
            {
                return Result.Failure<SavedPurchaseDto>(
                    DomainError.NotFound("Purchase.ProductNotFound", "Uno de los productos de la compra ya no existe."));
            }

            if (request.CompleteNow && !product.IsActive)
            {
                return Result.Failure<SavedPurchaseDto>(
                    DomainError.Validation(
                        "Purchase.InactiveProduct",
                        $"El producto \"{product.Name}\" fue eliminado y no puede recibir stock. Quítalo de la compra antes de continuar."));
            }

            drafts.Add(new PurchaseItemDraft(
                ProductId: product.Id,
                ProductName: product.Name,
                BarcodeSnapshot: product.Barcode,
                UnitSymbol: product.UnitOfMeasure?.Symbol ?? "pz",
                Quantity: itemReq.Quantity,
                BonusQuantity: itemReq.BonusQuantity,
                ProrateBonusIntoCost: itemReq.ProrateBonusIntoCost,
                UnitCost: itemReq.UnitCost,
                SalePrice: itemReq.SalePrice));
        }

        Purchase purchase;
        if (request.PurchaseId.HasValue)
        {
            var existing = await db.Purchases
                .Include(p => p.Items)
                .FirstOrDefaultAsync(p => p.Id == request.PurchaseId.Value, cancellationToken);

            if (existing is null)
            {
                return Result.Failure<SavedPurchaseDto>(
                    DomainError.NotFound("Purchase.NotFound", "No se encontró el borrador de compra."));
            }

            var previousItems = existing.Items.ToList();
            var updateResult = existing.UpdateDraft(
                supplierId: request.SupplierId,
                supplierNameSnapshot: supplierNameSnapshot,
                notes: request.Notes,
                averagePurchasePrice: request.AveragePurchasePrice,
                itemDrafts: drafts,
                utcNow: utcNow,
                userId: request.UserId,
                userNameSnapshot: request.UserNameSnapshot);

            if (updateResult.IsFailure)
            {
                return Result.Failure<SavedPurchaseDto>(updateResult.Error);
            }

            // Explicitly delete previous child rows and register new ones so EF Core SQLite tracks replacement cleanly
            db.PurchaseItems.RemoveRange(previousItems);
            db.PurchaseItems.AddRange(existing.Items);
            purchase = existing;
        }
        else
        {
            var maxFolio = await db.Purchases
                .AsNoTracking()
                .Select(p => (long?)p.Folio)
                .MaxAsync(cancellationToken);
            var nextFolio = (maxFolio ?? 0L) + 1L;

            var createResult = Purchase.CreateDraft(
                folio: nextFolio,
                supplierId: request.SupplierId,
                supplierNameSnapshot: supplierNameSnapshot,
                notes: request.Notes,
                averagePurchasePrice: request.AveragePurchasePrice,
                itemDrafts: drafts,
                utcNow: utcNow,
                userId: request.UserId,
                userNameSnapshot: request.UserNameSnapshot);

            if (createResult.IsFailure)
            {
                return Result.Failure<SavedPurchaseDto>(createResult.Error);
            }

            purchase = createResult.Value;
            db.Purchases.Add(purchase);
        }

        if (request.CompleteNow)
        {
            foreach (var item in purchase.Items)
            {
                var product = trackedProducts[item.ProductId];
                var appliedPurchasePrice = PurchasePricingCalculator.CalculateWeightedAverageCost(
                    previousStock: product.CurrentStock,
                    previousPurchasePrice: product.PurchasePrice,
                    receivedQuantity: item.TotalReceivedQuantity,
                    effectiveUnitCost: item.EffectiveUnitCost,
                    averagePurchasePrice: purchase.AveragePurchasePrice);

                item.RecordReceiptSnapshots(
                    previousStock: product.CurrentStock,
                    previousPurchasePrice: product.PurchasePrice,
                    appliedPurchasePrice: appliedPurchasePrice);

                var applyResult = product.ApplyPurchaseReceipt(
                    receivedQuantity: item.TotalReceivedQuantity,
                    newPurchasePrice: appliedPurchasePrice,
                    newSalePrice: item.SalePrice,
                    utcNow: utcNow);

                if (applyResult.IsFailure)
                {
                    return Result.Failure<SavedPurchaseDto>(applyResult.Error);
                }
            }

            var completeResult = purchase.Complete(utcNow, request.UserId, request.UserNameSnapshot);
            if (completeResult.IsFailure)
            {
                return Result.Failure<SavedPurchaseDto>(completeResult.Error);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Result.Success(new SavedPurchaseDto(
            PurchaseId: purchase.Id,
            Folio: purchase.Folio,
            FolioDisplay: purchase.FolioDisplay,
            Status: purchase.Status,
            Total: purchase.Total));
    }

    public async Task<Result> DeleteDraftAsync(
        Guid purchaseId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var purchase = await db.Purchases
            .FirstOrDefaultAsync(p => p.Id == purchaseId, cancellationToken);

        if (purchase is null)
        {
            return Result.Failure(
                DomainError.NotFound("Purchase.NotFound", "No se encontró el borrador de compra."));
        }

        if (purchase.Status != PurchaseStatus.Draft)
        {
            return Result.Failure(
                DomainError.Conflict("Purchase.CannotDeleteCompleted", "No se puede eliminar una compra ya concluida."));
        }

        db.Purchases.Remove(purchase);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
