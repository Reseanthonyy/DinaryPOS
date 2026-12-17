using System.Globalization;
using System.Linq.Expressions;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Reports.GetShrinkageReport;
using DinaryPOS.Application.Features.Shrinkages.GetShrinkageCatalog;
using DinaryPOS.Application.Features.Shrinkages.GetShrinkageDetail;
using DinaryPOS.Application.Features.Shrinkages.GetShrinkages;
using DinaryPOS.Application.Features.Shrinkages.SaveShrinkage;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Inventory;
using DinaryPOS.Domain.Shrinkages;
using Microsoft.EntityFrameworkCore;

namespace DinaryPOS.Infrastructure.Persistence.Repositories;

internal sealed class ShrinkageRepository : IShrinkageRepository
{
    private const int SqlChunkSize = 500;

    private static readonly Expression<Func<Product, ShrinkageCatalogProductDto>> ToCatalogDto = p =>
        new ShrinkageCatalogProductDto(
            p.Id,
            p.Name,
            p.Barcode,
            p.UnitOfMeasure != null ? p.UnitOfMeasure.Symbol : "pz",
            p.CurrentStock,
            p.SupplierId,
            p.Supplier != null ? p.Supplier.Name : null,
            p.Category != null ? p.Category.Name : null,
            p.SalePrice,
            p.PurchasePrice);

    private readonly IDbContextFactory<DinaryPosDbContext> _dbContextFactory;

    public ShrinkageRepository(IDbContextFactory<DinaryPosDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    private sealed record ShrinkageSearchCandidate(
        Guid Id,
        string Name,
        string? Barcode,
        string? CategoryName,
        string? SupplierName);

    private sealed record ShrinkageListSearchCandidate(
        Guid Id,
        long Folio,
        string? UserName,
        string? Notes,
        decimal TotalUnits,
        decimal TotalCost,
        int ItemsWithoutCostCount);

    private sealed record ProductReportMetadata(
        Guid Id,
        string Name,
        string? Barcode,
        bool IsActive);

    public async Task<PagedResult<ShrinkageCatalogProductDto>> GetCatalogPageAsync(
        ShrinkageCatalogFilter filter,
        PageRequest pageRequest,
        CancellationToken cancellationToken = default)
    {
        return await Task.Run(async () =>
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

            var baseQuery = db.Products
                .AsNoTracking()
                .Where(p => p.IsActive);

            if (filter.WithoutSupplierOnly)
            {
                baseQuery = baseQuery.Where(p => p.SupplierId == null);
            }
            else if (filter.SupplierId.HasValue)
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
                    .Select(p => new ShrinkageSearchCandidate(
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

                IEnumerable<ShrinkageSearchCandidate> pagedCandidates = matched;
                if (pageSize is > 0)
                {
                    pagedCandidates = matched
                        .Skip((clampedMatchedPage - 1) * pageSize.Value)
                        .Take(pageSize.Value);
                }

                var pageIds = pagedCandidates.Select(c => c.Id).ToList();
                if (pageIds.Count == 0)
                {
                    return new PagedResult<ShrinkageCatalogProductDto>([], totalMatched, clampedMatchedPage, pageSize);
                }

                var hydratedMap = new Dictionary<Guid, ShrinkageCatalogProductDto>(pageIds.Count);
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

                var orderedItems = new List<ShrinkageCatalogProductDto>(pageIds.Count);
                foreach (var id in pageIds)
                {
                    if (hydratedMap.TryGetValue(id, out var dto))
                    {
                        orderedItems.Add(dto);
                    }
                }

                return new PagedResult<ShrinkageCatalogProductDto>(orderedItems, totalMatched, clampedMatchedPage, pageSize);
            }

            var totalCount = await baseQuery.CountAsync(cancellationToken);
            var totalPages = pageSize is > 0
                ? Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize.Value))
                : 1;
            var clampedPage = Math.Clamp(requestedPage, 1, totalPages);

            if (totalCount == 0)
            {
                return new PagedResult<ShrinkageCatalogProductDto>([], 0, clampedPage, pageSize);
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

            return new PagedResult<ShrinkageCatalogProductDto>(items, totalCount, clampedPage, pageSize);
        }, cancellationToken);
    }

    public async Task<ShrinkageCatalogProductDto?> FindActiveProductByBarcodeAsync(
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

    public async Task<IReadOnlyDictionary<Guid, ShrinkageCatalogProductDto>> GetActiveProductsByIdsAsync(
        IReadOnlyCollection<Guid> productIds,
        CancellationToken cancellationToken = default)
    {
        if (productIds.Count == 0)
        {
            return new Dictionary<Guid, ShrinkageCatalogProductDto>();
        }

        var distinctIds = productIds.Distinct().ToList();
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var result = new Dictionary<Guid, ShrinkageCatalogProductDto>(distinctIds.Count);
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

    public async Task<ShrinkageListResultDto> GetShrinkagesPageAsync(
        ShrinkageListFilter filter,
        PageRequest pageRequest,
        CancellationToken cancellationToken = default)
    {
        return await Task.Run(async () =>
        {
            var pageSize = pageRequest.NormalizedPageSize;
            var requestedPage = pageRequest.NormalizedPageNumber;

            if (filter.FromUtc.HasValue && filter.ToUtc.HasValue && filter.FromUtc.Value > filter.ToUtc.Value)
            {
                return new ShrinkageListResultDto(
                    new PagedResult<ShrinkageSummaryDto>([], 0, 1, pageSize),
                    0m,
                    0m,
                    0);
            }

            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

            var baseQuery = db.Shrinkages
                .AsNoTracking()
                .Where(s => s.Status == filter.Status);

            if (filter.Status == ShrinkageStatus.Completed)
            {
                if (filter.FromUtc.HasValue)
                {
                    var fromUtc = filter.FromUtc.Value.ToUniversalTime();
                    baseQuery = baseQuery.Where(s => (s.CompletedAtUtc ?? s.UpdatedAtUtc) >= fromUtc);
                }

                if (filter.ToUtc.HasValue)
                {
                    var toUtc = filter.ToUtc.Value.ToUniversalTime();
                    baseQuery = baseQuery.Where(s => (s.CompletedAtUtc ?? s.UpdatedAtUtc) <= toUtc);
                }
            }

            if (!string.IsNullOrWhiteSpace(filter.SearchText))
            {
                var term = SearchTextHelper.Normalize(filter.SearchText);

                var candidates = await baseQuery
                    .OrderByDescending(s => s.CompletedAtUtc ?? s.UpdatedAtUtc)
                    .ThenByDescending(s => s.Folio)
                    .ThenByDescending(s => s.Id)
                    .Select(s => new ShrinkageListSearchCandidate(
                        s.Id,
                        s.Folio,
                        s.UserNameSnapshot,
                        s.Notes,
                        s.TotalUnits,
                        s.TotalCost,
                        s.ItemsWithoutCostCount))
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

                var matchedUnits = ShrinkageItem.RoundQuantity(matched.Sum(c => c.TotalUnits));
                var matchedCost = ShrinkageItem.RoundCurrency(matched.Sum(c => c.TotalCost));
                var matchedMissingCost = matched.Sum(c => c.ItemsWithoutCostCount);

                IEnumerable<ShrinkageListSearchCandidate> pagedCandidates = matched;
                if (pageSize is > 0)
                {
                    pagedCandidates = matched
                        .Skip((clampedMatchedPage - 1) * pageSize.Value)
                        .Take(pageSize.Value);
                }

                var pageIds = pagedCandidates.Select(c => c.Id).ToList();
                if (pageIds.Count == 0)
                {
                    return new ShrinkageListResultDto(
                        new PagedResult<ShrinkageSummaryDto>([], totalMatched, clampedMatchedPage, pageSize),
                        matchedUnits,
                        matchedCost,
                        matchedMissingCost);
                }

                var hydratedMap = new Dictionary<Guid, ShrinkageSummaryDto>(pageIds.Count);
                for (var offset = 0; offset < pageIds.Count; offset += SqlChunkSize)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var chunkIds = pageIds.GetRange(offset, Math.Min(SqlChunkSize, pageIds.Count - offset));
                    var chunkDtos = await ProjectShrinkageSummariesAsync(
                        db.Shrinkages.AsNoTracking().Where(s => chunkIds.Contains(s.Id)),
                        cancellationToken);

                    foreach (var dto in chunkDtos)
                    {
                        hydratedMap[dto.Id] = dto;
                    }
                }

                var orderedItems = new List<ShrinkageSummaryDto>(pageIds.Count);
                foreach (var id in pageIds)
                {
                    if (hydratedMap.TryGetValue(id, out var dto))
                    {
                        orderedItems.Add(dto);
                    }
                }

                return new ShrinkageListResultDto(
                    new PagedResult<ShrinkageSummaryDto>(orderedItems, totalMatched, clampedMatchedPage, pageSize),
                    matchedUnits,
                    matchedCost,
                    matchedMissingCost);
            }

            var aggregates = await baseQuery
                .GroupBy(_ => 1)
                .Select(g => new
                {
                    Count = g.Count(),
                    TotalUnits = g.Sum(s => s.TotalUnits),
                    TotalCost = g.Sum(s => s.TotalCost),
                    MissingCost = g.Sum(s => s.ItemsWithoutCostCount),
                })
                .FirstOrDefaultAsync(cancellationToken);

            var totalCount = aggregates?.Count ?? 0;
            var totalPages = pageSize is > 0
                ? Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize.Value))
                : 1;
            var clampedPage = Math.Clamp(requestedPage, 1, totalPages);

            if (totalCount == 0)
            {
                return new ShrinkageListResultDto(
                    new PagedResult<ShrinkageSummaryDto>([], 0, clampedPage, pageSize),
                    0m,
                    0m,
                    0);
            }

            IQueryable<Shrinkage> sortedQuery = baseQuery
                .OrderByDescending(s => s.CompletedAtUtc ?? s.UpdatedAtUtc)
                .ThenByDescending(s => s.Folio)
                .ThenByDescending(s => s.Id);

            if (pageSize is > 0)
            {
                sortedQuery = sortedQuery
                    .Skip((clampedPage - 1) * pageSize.Value)
                    .Take(pageSize.Value);
            }

            var items = await ProjectShrinkageSummariesAsync(sortedQuery, cancellationToken);
            return new ShrinkageListResultDto(
                new PagedResult<ShrinkageSummaryDto>(items, totalCount, clampedPage, pageSize),
                ShrinkageItem.RoundQuantity(aggregates!.TotalUnits),
                ShrinkageItem.RoundCurrency(aggregates.TotalCost),
                aggregates.MissingCost);
        }, cancellationToken);
    }

    public async Task<ShrinkageDetailDto?> GetShrinkageDetailAsync(
        Guid shrinkageId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var shrinkage = await db.Shrinkages
            .AsNoTracking()
            .Include(s => s.Items)
            .FirstOrDefaultAsync(s => s.Id == shrinkageId, cancellationToken);

        if (shrinkage is null)
        {
            return null;
        }

        var productIds = shrinkage.Items.Select(i => i.ProductId).Distinct().ToList();
        var productsById = await db.Products
            .AsNoTracking()
            .Where(p => productIds.Contains(p.Id))
            .Select(p => new
            {
                p.Id,
                p.IsActive,
                p.SalePrice,
                p.PurchasePrice,
            })
            .ToDictionaryAsync(p => p.Id, cancellationToken);

        var isDraft = shrinkage.Status == ShrinkageStatus.Draft;
        var items = shrinkage.Items
            .OrderBy(i => i.ProductName, StringComparer.CurrentCultureIgnoreCase)
            .Select(i =>
            {
                var foundProduct = productsById.TryGetValue(i.ProductId, out var liveProduct);
                var isProductActive = foundProduct && liveProduct!.IsActive;

                decimal unitSalePrice;
                decimal? unitCost;
                decimal lineTotalCost;

                if (isDraft && isProductActive)
                {
                    unitSalePrice = ShrinkageItem.RoundCurrency(liveProduct!.SalePrice);
                    unitCost = ShrinkageItem.NormalizeCost(liveProduct.PurchasePrice);
                    lineTotalCost = unitCost.HasValue
                        ? ShrinkageItem.RoundCurrency(i.Quantity * unitCost.Value)
                        : 0m;
                }
                else
                {
                    unitSalePrice = i.UnitSalePriceSnapshot;
                    unitCost = i.UnitCostSnapshot;
                    lineTotalCost = i.LineTotalCost;
                }

                return new ShrinkageDetailItemDto(
                    Id: i.Id,
                    ProductId: i.ProductId,
                    ProductName: i.ProductName,
                    BarcodeSnapshot: i.BarcodeSnapshot,
                    SupplierNameSnapshot: i.SupplierNameSnapshot,
                    UnitSymbol: i.UnitSymbol,
                    Quantity: i.Quantity,
                    UnitSalePriceSnapshot: unitSalePrice,
                    UnitCostSnapshot: unitCost,
                    LineTotalCost: lineTotalCost,
                    IsProductActive: isProductActive);
            })
            .ToList();

        var totalUnits = isDraft
            ? ShrinkageItem.RoundQuantity(items.Sum(i => i.Quantity))
            : shrinkage.TotalUnits;
        var totalCost = isDraft
            ? ShrinkageItem.RoundCurrency(items.Sum(i => i.LineTotalCost))
            : shrinkage.TotalCost;
        var missingCostCount = isDraft
            ? items.Count(i => !i.UnitCostSnapshot.HasValue)
            : shrinkage.ItemsWithoutCostCount;

        return new ShrinkageDetailDto(
            Id: shrinkage.Id,
            Folio: shrinkage.Folio,
            FolioDisplay: shrinkage.FolioDisplay,
            Status: shrinkage.Status,
            CreatedAtUtc: shrinkage.CreatedAtUtc,
            UpdatedAtUtc: shrinkage.UpdatedAtUtc,
            CompletedAtUtc: shrinkage.CompletedAtUtc,
            Notes: shrinkage.Notes,
            TotalUnits: totalUnits,
            TotalCost: totalCost,
            ItemsWithoutCostCount: missingCostCount,
            Items: items,
            UserName: shrinkage.UserNameSnapshot);
    }

    public async Task<Result<SavedShrinkageDto>> SaveShrinkageAsync(
        SaveShrinkageRequest request,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var distinctProductIds = request.Items
            .Select(i => i.ProductId)
            .Distinct()
            .ToList();

        var trackedProducts = await db.Products
            .Include(p => p.UnitOfMeasure)
            .Include(p => p.Supplier)
            .Where(p => distinctProductIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);

        var drafts = new List<ShrinkageItemDraft>(request.Items.Count);
        foreach (var itemReq in request.Items)
        {
            if (!trackedProducts.TryGetValue(itemReq.ProductId, out var product))
            {
                return Result.Failure<SavedShrinkageDto>(
                    DomainError.NotFound("Shrinkage.ProductNotFound", "Uno de los productos de la merma ya no existe."));
            }

            if (request.CompleteNow && !product.IsActive)
            {
                return Result.Failure<SavedShrinkageDto>(
                    DomainError.Validation(
                        "Shrinkage.InactiveProduct",
                        $"El producto \"{product.Name}\" fue eliminado y no puede mermarse. Quítalo antes de concluir."));
            }

            drafts.Add(new ShrinkageItemDraft(
                ProductId: product.Id,
                ProductName: product.Name,
                BarcodeSnapshot: product.Barcode,
                SupplierNameSnapshot: product.Supplier?.Name,
                UnitSymbol: product.UnitOfMeasure?.Symbol ?? "pz",
                Quantity: itemReq.Quantity,
                UnitSalePriceSnapshot: product.SalePrice,
                UnitCostSnapshot: product.PurchasePrice));
        }

        Shrinkage shrinkage;
        if (request.ShrinkageId.HasValue)
        {
            var existing = await db.Shrinkages
                .Include(s => s.Items)
                .FirstOrDefaultAsync(s => s.Id == request.ShrinkageId.Value, cancellationToken);

            if (existing is null)
            {
                return Result.Failure<SavedShrinkageDto>(
                    DomainError.NotFound("Shrinkage.NotFound", "No se encontró el borrador de merma."));
            }

            var previousItems = existing.Items.ToList();
            var updateResult = existing.UpdateDraft(
                notes: request.Notes,
                itemDrafts: drafts,
                utcNow: utcNow,
                userId: request.UserId,
                userNameSnapshot: request.UserNameSnapshot);

            if (updateResult.IsFailure)
            {
                return Result.Failure<SavedShrinkageDto>(updateResult.Error);
            }

            // Explicitly replace child rows so EF Core SQLite tracks replacement cleanly
            db.ShrinkageItems.RemoveRange(previousItems);
            db.ShrinkageItems.AddRange(existing.Items);
            shrinkage = existing;
        }
        else
        {
            var maxFolio = await db.Shrinkages
                .AsNoTracking()
                .Select(s => (long?)s.Folio)
                .MaxAsync(cancellationToken);
            var nextFolio = (maxFolio ?? 0L) + 1L;

            var createResult = Shrinkage.CreateDraft(
                folio: nextFolio,
                notes: request.Notes,
                itemDrafts: drafts,
                utcNow: utcNow,
                userId: request.UserId,
                userNameSnapshot: request.UserNameSnapshot);

            if (createResult.IsFailure)
            {
                return Result.Failure<SavedShrinkageDto>(createResult.Error);
            }

            shrinkage = createResult.Value;
            db.Shrinkages.Add(shrinkage);
        }

        if (request.CompleteNow)
        {
            foreach (var item in shrinkage.Items)
            {
                var product = trackedProducts[item.ProductId];
                item.ApplyCompletionSnapshot(product.SalePrice, product.PurchasePrice);
                product.AdjustStockBy(-item.Quantity, utcNow);
            }

            var completeResult = shrinkage.Complete(utcNow, request.UserId, request.UserNameSnapshot);
            if (completeResult.IsFailure)
            {
                return Result.Failure<SavedShrinkageDto>(completeResult.Error);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Result.Success(new SavedShrinkageDto(
            ShrinkageId: shrinkage.Id,
            Folio: shrinkage.Folio,
            FolioDisplay: shrinkage.FolioDisplay,
            Status: shrinkage.Status,
            ItemsCount: shrinkage.Items.Count,
            TotalUnits: shrinkage.TotalUnits,
            TotalCost: shrinkage.TotalCost,
            ItemsWithoutCostCount: shrinkage.ItemsWithoutCostCount));
    }

    public async Task<Result<SavedShrinkageDto>> CompleteDraftAsync(
        Guid shrinkageId,
        DateTimeOffset utcNow,
        Guid? userId = null,
        string? userNameSnapshot = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var shrinkage = await db.Shrinkages
            .Include(s => s.Items)
            .FirstOrDefaultAsync(s => s.Id == shrinkageId, cancellationToken);

        if (shrinkage is null)
        {
            return Result.Failure<SavedShrinkageDto>(
                DomainError.NotFound("Shrinkage.NotFound", "No se encontró el borrador de merma."));
        }

        if (shrinkage.Status != ShrinkageStatus.Draft)
        {
            return Result.Failure<SavedShrinkageDto>(
                DomainError.Conflict("Shrinkage.AlreadyCompleted", "Esta merma ya fue concluida."));
        }

        if (shrinkage.Items.Count == 0)
        {
            return Result.Failure<SavedShrinkageDto>(
                DomainError.Validation("Shrinkage.EmptyItems", "Captura al menos un producto antes de concluir la merma."));
        }

        var distinctProductIds = shrinkage.Items.Select(i => i.ProductId).Distinct().ToList();
        var trackedProducts = await db.Products
            .Where(p => distinctProductIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);

        foreach (var item in shrinkage.Items)
        {
            if (!trackedProducts.TryGetValue(item.ProductId, out var product))
            {
                return Result.Failure<SavedShrinkageDto>(
                    DomainError.NotFound("Shrinkage.ProductNotFound", "Uno de los productos de la merma ya no existe."));
            }

            if (!product.IsActive)
            {
                return Result.Failure<SavedShrinkageDto>(
                    DomainError.Validation(
                        "Shrinkage.InactiveProduct",
                        $"El producto \"{product.Name}\" fue eliminado y no puede mermarse. Quítalo antes de concluir."));
            }
        }

        foreach (var item in shrinkage.Items)
        {
            var product = trackedProducts[item.ProductId];
            item.ApplyCompletionSnapshot(product.SalePrice, product.PurchasePrice);
            product.AdjustStockBy(-item.Quantity, utcNow);
        }

        var completeResult = shrinkage.Complete(utcNow, userId, userNameSnapshot);
        if (completeResult.IsFailure)
        {
            return Result.Failure<SavedShrinkageDto>(completeResult.Error);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Result.Success(new SavedShrinkageDto(
            ShrinkageId: shrinkage.Id,
            Folio: shrinkage.Folio,
            FolioDisplay: shrinkage.FolioDisplay,
            Status: shrinkage.Status,
            ItemsCount: shrinkage.Items.Count,
            TotalUnits: shrinkage.TotalUnits,
            TotalCost: shrinkage.TotalCost,
            ItemsWithoutCostCount: shrinkage.ItemsWithoutCostCount));
    }

    public async Task<Result> DeleteDraftAsync(
        Guid shrinkageId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var shrinkage = await db.Shrinkages
            .FirstOrDefaultAsync(s => s.Id == shrinkageId, cancellationToken);

        if (shrinkage is null)
        {
            return Result.Failure(
                DomainError.NotFound("Shrinkage.NotFound", "No se encontró el borrador de merma."));
        }

        if (shrinkage.Status != ShrinkageStatus.Draft)
        {
            return Result.Failure(
                DomainError.Conflict("Shrinkage.CannotDeleteCompleted", "No se puede eliminar una merma ya concluida."));
        }

        db.Shrinkages.Remove(shrinkage);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    public async Task<ShrinkageReportResultDto> GetShrinkageReportAsync(
        ShrinkageReportFilter filter,
        PageRequest pageRequest,
        CancellationToken cancellationToken = default)
    {
        return await Task.Run(async () =>
        {
            var pageSize = pageRequest.NormalizedPageSize;
            var requestedPage = pageRequest.NormalizedPageNumber;

            if (filter.FromUtc.HasValue && filter.ToUtc.HasValue && filter.FromUtc.Value > filter.ToUtc.Value)
            {
                return EmptyReportResult(pageSize);
            }

            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

            IQueryable<Shrinkage> completedQuery = db.Shrinkages
                .AsNoTracking()
                .Where(s => s.Status == ShrinkageStatus.Completed);

            if (filter.FromUtc.HasValue)
            {
                var fromUtc = filter.FromUtc.Value.ToUniversalTime();
                completedQuery = completedQuery.Where(s => (s.CompletedAtUtc ?? s.UpdatedAtUtc) >= fromUtc);
            }

            if (filter.ToUtc.HasValue)
            {
                var toUtc = filter.ToUtc.Value.ToUniversalTime();
                completedQuery = completedQuery.Where(s => (s.CompletedAtUtc ?? s.UpdatedAtUtc) <= toUtc);
            }

            var rawItems = await db.ShrinkageItems
                .AsNoTracking()
                .Join(
                    completedQuery,
                    i => i.ShrinkageId,
                    s => s.Id,
                    (i, _) => new
                    {
                        i.ProductId,
                        i.ProductName,
                        i.BarcodeSnapshot,
                        i.UnitSymbol,
                        i.Quantity,
                        i.UnitCostSnapshot,
                        i.LineTotalCost,
                    })
                .ToListAsync(cancellationToken);

            if (rawItems.Count == 0)
            {
                return EmptyReportResult(pageSize);
            }

            var productIds = rawItems.Select(i => i.ProductId).Distinct().ToList();
            var metadataById = new Dictionary<Guid, ProductReportMetadata>(productIds.Count);
            foreach (var chunk in productIds.Chunk(SqlChunkSize))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var chunkMeta = await db.Products
                    .AsNoTracking()
                    .Where(p => chunk.Contains(p.Id))
                    .Select(p => new ProductReportMetadata(p.Id, p.Name, p.Barcode, p.IsActive))
                    .ToListAsync(cancellationToken);

                foreach (var meta in chunkMeta)
                {
                    metadataById[meta.Id] = meta;
                }
            }

            var grouped = rawItems
                .GroupBy(i => i.ProductId)
                .Select(g =>
                {
                    var last = g.Last();
                    var hasMeta = metadataById.TryGetValue(g.Key, out var meta);
                    var productName = hasMeta ? meta!.Name : last.ProductName;
                    var barcode = hasMeta ? meta!.Barcode : last.BarcodeSnapshot;
                    var isActive = hasMeta && meta!.IsActive;
                    var totalQty = ShrinkageItem.RoundQuantity(g.Sum(x => x.Quantity));
                    var totalCost = ShrinkageItem.RoundCurrency(g.Sum(x => x.LineTotalCost));
                    var hasMissingCost = g.Any(x => !x.UnitCostSnapshot.HasValue);

                    return new ShrinkageReportProductDto(
                        ProductId: g.Key,
                        ProductName: productName,
                        Barcode: barcode,
                        UnitSymbol: last.UnitSymbol,
                        IsProductActive: isActive,
                        TotalQuantity: totalQty,
                        TotalCost: totalCost,
                        HasMissingCost: hasMissingCost);
                })
                .ToList();

            var summary = new ShrinkageReportSummaryDto(
                ProductsCount: grouped.Count,
                TotalUnits: ShrinkageItem.RoundQuantity(grouped.Sum(p => p.TotalQuantity)),
                TotalCost: ShrinkageItem.RoundCurrency(grouped.Sum(p => p.TotalCost)),
                ItemsWithoutCostCount: rawItems.Count(i => !i.UnitCostSnapshot.HasValue));

            var topChartCount = filter.TopChartCount > 0 ? filter.TopChartCount : 15;
            var chartItems = grouped
                .OrderByDescending(p => p.TotalCost)
                .ThenByDescending(p => p.TotalQuantity)
                .ThenBy(p => p.ProductName, StringComparer.CurrentCultureIgnoreCase)
                .Take(topChartCount)
                .ToList();

            IEnumerable<ShrinkageReportProductDto> tableQuery = grouped;
            if (!string.IsNullOrWhiteSpace(filter.SearchText))
            {
                var term = SearchTextHelper.Normalize(filter.SearchText);
                tableQuery = tableQuery.Where(p =>
                    SearchTextHelper.Matches(p.ProductName, term) ||
                    SearchTextHelper.Matches(p.Barcode, term));
            }

            var sortedTable = SortReportRows(tableQuery, filter.SortBy, filter.SortDescending).ToList();
            var totalCount = sortedTable.Count;
            var totalPages = pageSize is > 0
                ? Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize.Value))
                : 1;
            var clampedPage = Math.Clamp(requestedPage, 1, totalPages);

            var pagedRows = pageSize is > 0
                ? sortedTable.Skip((clampedPage - 1) * pageSize.Value).Take(pageSize.Value).ToList()
                : sortedTable;

            return new ShrinkageReportResultDto(
                Summary: summary,
                ChartItems: chartItems,
                TablePage: new PagedResult<ShrinkageReportProductDto>(pagedRows, totalCount, clampedPage, pageSize));
        }, cancellationToken);
    }

    private static IEnumerable<ShrinkageReportProductDto> SortReportRows(
        IEnumerable<ShrinkageReportProductDto> source,
        ShrinkageReportSortBy sortBy,
        bool descending)
    {
        return (sortBy, descending) switch
        {
            (ShrinkageReportSortBy.ProductName, false) => source
                .OrderBy(p => p.ProductName, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(p => p.ProductId),
            (ShrinkageReportSortBy.ProductName, true) => source
                .OrderByDescending(p => p.ProductName, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(p => p.ProductId),
            (ShrinkageReportSortBy.Quantity, false) => source
                .OrderBy(p => p.TotalQuantity)
                .ThenBy(p => p.ProductName, StringComparer.CurrentCultureIgnoreCase),
            (ShrinkageReportSortBy.Quantity, true) => source
                .OrderByDescending(p => p.TotalQuantity)
                .ThenByDescending(p => p.TotalCost)
                .ThenBy(p => p.ProductName, StringComparer.CurrentCultureIgnoreCase),
            (_, false) => source
                .OrderBy(p => p.TotalCost)
                .ThenBy(p => p.TotalQuantity)
                .ThenBy(p => p.ProductName, StringComparer.CurrentCultureIgnoreCase),
            (_, true) => source
                .OrderByDescending(p => p.TotalCost)
                .ThenByDescending(p => p.TotalQuantity)
                .ThenBy(p => p.ProductName, StringComparer.CurrentCultureIgnoreCase),
        };
    }

    private static ShrinkageReportResultDto EmptyReportResult(int? pageSize)
        => new(
            new ShrinkageReportSummaryDto(0, 0m, 0m, 0),
            [],
            new PagedResult<ShrinkageReportProductDto>([], 0, 1, pageSize));

    private static async Task<List<ShrinkageSummaryDto>> ProjectShrinkageSummariesAsync(
        IQueryable<Shrinkage> query,
        CancellationToken cancellationToken)
    {
        var raw = await query
            .Select(s => new
            {
                s.Id,
                s.Folio,
                s.Status,
                s.CreatedAtUtc,
                s.UpdatedAtUtc,
                s.CompletedAtUtc,
                s.Notes,
                s.TotalUnits,
                s.TotalCost,
                s.ItemsWithoutCostCount,
                s.UserNameSnapshot,
                ItemsCount = s.Items.Count(),
            })
            .ToListAsync(cancellationToken);

        return raw.Select(s => new ShrinkageSummaryDto(
            Id: s.Id,
            Folio: s.Folio,
            FolioDisplay: $"#M{s.Folio:D5}",
            Status: s.Status,
            CreatedAtUtc: s.CreatedAtUtc,
            UpdatedAtUtc: s.UpdatedAtUtc,
            CompletedAtUtc: s.CompletedAtUtc,
            Notes: s.Notes,
            ItemsCount: s.ItemsCount,
            TotalUnits: s.TotalUnits,
            TotalCost: s.TotalCost,
            ItemsWithoutCostCount: s.ItemsWithoutCostCount,
            UserName: s.UserNameSnapshot))
            .ToList();
    }

    private static bool MatchesCandidate(ShrinkageSearchCandidate c, string term) =>
        SearchTextHelper.Matches(c.Name, term) ||
        SearchTextHelper.Matches(c.Barcode, term) ||
        SearchTextHelper.Matches(c.CategoryName, term) ||
        SearchTextHelper.Matches(c.SupplierName, term);

    private static bool MatchesListCandidate(ShrinkageListSearchCandidate c, string term)
    {
        var folioDisplay = $"#M{c.Folio:D5}";
        return SearchTextHelper.Matches(folioDisplay, term) ||
               SearchTextHelper.Matches(c.Folio.ToString(CultureInfo.InvariantCulture), term) ||
               SearchTextHelper.Matches(c.UserName, term) ||
               SearchTextHelper.Matches(c.Notes, term);
    }
}
