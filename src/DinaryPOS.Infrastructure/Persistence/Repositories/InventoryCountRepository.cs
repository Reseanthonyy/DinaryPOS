using System.Globalization;
using System.Linq.Expressions;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.InventoryCounts.GetInventoryCountCatalog;
using DinaryPOS.Application.Features.InventoryCounts.GetInventoryCountDetail;
using DinaryPOS.Application.Features.InventoryCounts.GetInventoryCounts;
using DinaryPOS.Application.Features.InventoryCounts.SaveInventoryCount;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Inventory;
using DinaryPOS.Domain.InventoryCounts;
using Microsoft.EntityFrameworkCore;

namespace DinaryPOS.Infrastructure.Persistence.Repositories;

internal sealed class InventoryCountRepository : IInventoryCountRepository
{
    private const int SqlChunkSize = 500;

    private static readonly Expression<Func<Product, InventoryCountCatalogProductDto>> ToCatalogDto = p =>
        new InventoryCountCatalogProductDto(
            p.Id,
            p.Name,
            p.Barcode,
            p.UnitOfMeasure != null ? p.UnitOfMeasure.Symbol : "pz",
            p.CurrentStock,
            p.SupplierId,
            p.Supplier != null ? p.Supplier.Name : null,
            p.Category != null ? p.Category.Name : null,
            p.PurchasePrice);

    private readonly IDbContextFactory<DinaryPosDbContext> _dbContextFactory;

    public InventoryCountRepository(IDbContextFactory<DinaryPosDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    private sealed record InventoryCountSearchCandidate(
        Guid Id,
        string Name,
        string? Barcode,
        string? CategoryName,
        string? SupplierName);

    public async Task<PagedResult<InventoryCountCatalogProductDto>> GetCatalogPageAsync(
        InventoryCountCatalogFilter filter,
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
                    .Select(p => new InventoryCountSearchCandidate(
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

                IEnumerable<InventoryCountSearchCandidate> pagedCandidates = matched;
                if (pageSize is > 0)
                {
                    pagedCandidates = matched
                        .Skip((clampedMatchedPage - 1) * pageSize.Value)
                        .Take(pageSize.Value);
                }

                var pageIds = pagedCandidates.Select(c => c.Id).ToList();
                if (pageIds.Count == 0)
                {
                    return new PagedResult<InventoryCountCatalogProductDto>([], totalMatched, clampedMatchedPage, pageSize);
                }

                var hydratedMap = new Dictionary<Guid, InventoryCountCatalogProductDto>(pageIds.Count);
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

                var orderedItems = new List<InventoryCountCatalogProductDto>(pageIds.Count);
                foreach (var id in pageIds)
                {
                    if (hydratedMap.TryGetValue(id, out var dto))
                    {
                        orderedItems.Add(dto);
                    }
                }

                return new PagedResult<InventoryCountCatalogProductDto>(orderedItems, totalMatched, clampedMatchedPage, pageSize);
            }

            var totalCount = await baseQuery.CountAsync(cancellationToken);
            var totalPages = pageSize is > 0
                ? Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize.Value))
                : 1;
            var clampedPage = Math.Clamp(requestedPage, 1, totalPages);

            if (totalCount == 0)
            {
                return new PagedResult<InventoryCountCatalogProductDto>([], 0, clampedPage, pageSize);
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

            return new PagedResult<InventoryCountCatalogProductDto>(items, totalCount, clampedPage, pageSize);
        }, cancellationToken);
    }

    public async Task<InventoryCountCatalogProductDto?> FindActiveProductByBarcodeAsync(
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

    public async Task<IReadOnlyDictionary<Guid, InventoryCountCatalogProductDto>> GetActiveProductsByIdsAsync(
        IReadOnlyCollection<Guid> productIds,
        CancellationToken cancellationToken = default)
    {
        if (productIds.Count == 0)
        {
            return new Dictionary<Guid, InventoryCountCatalogProductDto>();
        }

        var distinctIds = productIds.Distinct().ToList();
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var result = new Dictionary<Guid, InventoryCountCatalogProductDto>(distinctIds.Count);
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

    private static bool MatchesCandidate(InventoryCountSearchCandidate c, string term) =>
        SearchTextHelper.Matches(c.Name, term) ||
        SearchTextHelper.Matches(c.Barcode, term) ||
        SearchTextHelper.Matches(c.CategoryName, term) ||
        SearchTextHelper.Matches(c.SupplierName, term);

    private sealed record InventoryCountListSearchCandidate(
        Guid Id,
        long Folio,
        string? UserName,
        string? Notes);

    public async Task<IReadOnlyList<InventoryCountSummaryDto>> GetInventoryCountsAsync(
        InventoryCountStatus status,
        string? searchText = null,
        CancellationToken cancellationToken = default)
    {
        var page = await GetInventoryCountsPageAsync(status, new PageRequest(1, null), searchText, cancellationToken);
        return page.Items;
    }

    public async Task<PagedResult<InventoryCountSummaryDto>> GetInventoryCountsPageAsync(
        InventoryCountStatus status,
        PageRequest pageRequest,
        string? searchText = null,
        CancellationToken cancellationToken = default)
    {
        return await Task.Run(async () =>
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

            var baseQuery = db.InventoryCounts
                .AsNoTracking()
                .Where(c => c.Status == status);

            var pageSize = pageRequest.NormalizedPageSize;
            var requestedPage = pageRequest.NormalizedPageNumber;

            if (!string.IsNullOrWhiteSpace(searchText))
            {
                var term = SearchTextHelper.Normalize(searchText);

                var candidates = await baseQuery
                    .OrderByDescending(c => c.CompletedAtUtc ?? c.UpdatedAtUtc)
                    .ThenByDescending(c => c.Folio)
                    .ThenByDescending(c => c.Id)
                    .Select(c => new InventoryCountListSearchCandidate(
                        c.Id,
                        c.Folio,
                        c.UserNameSnapshot,
                        c.Notes))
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

                IEnumerable<InventoryCountListSearchCandidate> pagedCandidates = matched;
                if (pageSize is > 0)
                {
                    pagedCandidates = matched
                        .Skip((clampedMatchedPage - 1) * pageSize.Value)
                        .Take(pageSize.Value);
                }

                var pageIds = pagedCandidates.Select(c => c.Id).ToList();
                if (pageIds.Count == 0)
                {
                    return new PagedResult<InventoryCountSummaryDto>([], totalMatched, clampedMatchedPage, pageSize);
                }

                var hydratedMap = new Dictionary<Guid, InventoryCountSummaryDto>(pageIds.Count);
                for (var offset = 0; offset < pageIds.Count; offset += SqlChunkSize)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var chunkIds = pageIds.GetRange(offset, Math.Min(SqlChunkSize, pageIds.Count - offset));
                    var chunkDtos = await ProjectInventoryCountSummariesAsync(
                        db.InventoryCounts.AsNoTracking().Where(c => chunkIds.Contains(c.Id)),
                        cancellationToken);

                    foreach (var dto in chunkDtos)
                    {
                        hydratedMap[dto.Id] = dto;
                    }
                }

                var orderedItems = new List<InventoryCountSummaryDto>(pageIds.Count);
                foreach (var id in pageIds)
                {
                    if (hydratedMap.TryGetValue(id, out var dto))
                    {
                        orderedItems.Add(dto);
                    }
                }

                return new PagedResult<InventoryCountSummaryDto>(orderedItems, totalMatched, clampedMatchedPage, pageSize);
            }

            var totalCount = await baseQuery.CountAsync(cancellationToken);
            var totalPages = pageSize is > 0
                ? Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize.Value))
                : 1;
            var clampedPage = Math.Clamp(requestedPage, 1, totalPages);

            if (totalCount == 0)
            {
                return new PagedResult<InventoryCountSummaryDto>([], 0, clampedPage, pageSize);
            }

            IQueryable<InventoryCount> sortedQuery = baseQuery
                .OrderByDescending(c => c.CompletedAtUtc ?? c.UpdatedAtUtc)
                .ThenByDescending(c => c.Folio)
                .ThenByDescending(c => c.Id);

            if (pageSize is > 0)
            {
                sortedQuery = sortedQuery
                    .Skip((clampedPage - 1) * pageSize.Value)
                    .Take(pageSize.Value);
            }

            var items = await ProjectInventoryCountSummariesAsync(sortedQuery, cancellationToken);
            return new PagedResult<InventoryCountSummaryDto>(items, totalCount, clampedPage, pageSize);
        }, cancellationToken);
    }

    private static async Task<List<InventoryCountSummaryDto>> ProjectInventoryCountSummariesAsync(
        IQueryable<InventoryCount> query,
        CancellationToken cancellationToken)
    {
        var raw = await query
            .Select(c => new
            {
                c.Id,
                c.Folio,
                c.Status,
                c.CreatedAtUtc,
                c.UpdatedAtUtc,
                c.CompletedAtUtc,
                c.Notes,
                c.TotalOverageUnits,
                c.TotalShortageUnits,
                c.NetUnitDifference,
                c.TotalCostDifference,
                c.UserNameSnapshot,
                ItemsCount = c.Items.Count(),
                AdjustedItemsCount = c.Items.Count(i => i.Difference != 0m),
            })
            .ToListAsync(cancellationToken);

        return raw.Select(c => new InventoryCountSummaryDto(
            Id: c.Id,
            Folio: c.Folio,
            FolioDisplay: $"#I{c.Folio:D5}",
            Status: c.Status,
            CreatedAtUtc: c.CreatedAtUtc,
            UpdatedAtUtc: c.UpdatedAtUtc,
            CompletedAtUtc: c.CompletedAtUtc,
            Notes: c.Notes,
            ItemsCount: c.ItemsCount,
            AdjustedItemsCount: c.AdjustedItemsCount,
            TotalOverageUnits: c.TotalOverageUnits,
            TotalShortageUnits: c.TotalShortageUnits,
            NetUnitDifference: c.NetUnitDifference,
            TotalCostDifference: c.TotalCostDifference,
            UserName: c.UserNameSnapshot))
            .ToList();
    }

    private static bool MatchesListCandidate(InventoryCountListSearchCandidate c, string term)
    {
        var folioDisplay = $"#I{c.Folio:D5}";
        return SearchTextHelper.Matches(folioDisplay, term) ||
               SearchTextHelper.Matches(c.Folio.ToString(CultureInfo.InvariantCulture), term) ||
               SearchTextHelper.Matches(c.UserName, term) ||
               SearchTextHelper.Matches(c.Notes, term);
    }

    public async Task<InventoryCountDetailDto?> GetInventoryCountDetailAsync(
        Guid inventoryCountId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var count = await db.InventoryCounts
            .AsNoTracking()
            .Include(c => c.Items)
            .FirstOrDefaultAsync(c => c.Id == inventoryCountId, cancellationToken);

        if (count is null)
        {
            return null;
        }

        var productIds = count.Items.Select(i => i.ProductId).Distinct().ToList();
        var productsById = await db.Products
            .AsNoTracking()
            .Where(p => productIds.Contains(p.Id))
            .Select(p => new
            {
                p.Id,
                p.IsActive,
                p.CurrentStock,
                p.PurchasePrice,
            })
            .ToDictionaryAsync(p => p.Id, cancellationToken);

        var isDraft = count.Status == InventoryCountStatus.Draft;
        var items = count.Items
            .OrderBy(i => i.ProductName, StringComparer.CurrentCultureIgnoreCase)
            .Select(i =>
            {
                var foundProduct = productsById.TryGetValue(i.ProductId, out var liveProduct);
                var isProductActive = foundProduct && liveProduct!.IsActive;

                decimal previousStock;
                decimal? unitCost;
                decimal difference;
                decimal costDifference;

                if (isDraft && isProductActive)
                {
                    previousStock = Math.Round(liveProduct!.CurrentStock, 4, MidpointRounding.AwayFromZero);
                    unitCost = liveProduct.PurchasePrice.HasValue
                        ? Math.Round(liveProduct.PurchasePrice.Value, 2, MidpointRounding.AwayFromZero)
                        : null;
                    difference = Math.Round(i.CountedQuantity - previousStock, 4, MidpointRounding.AwayFromZero);
                    costDifference = unitCost.HasValue
                        ? Math.Round(difference * unitCost.Value, 2, MidpointRounding.AwayFromZero)
                        : 0m;
                }
                else
                {
                    previousStock = i.PreviousStockSnapshot;
                    unitCost = i.UnitCostSnapshot;
                    difference = i.Difference;
                    costDifference = i.CostDifference;
                }

                return new InventoryCountDetailItemDto(
                    Id: i.Id,
                    ProductId: i.ProductId,
                    ProductName: i.ProductName,
                    BarcodeSnapshot: i.BarcodeSnapshot,
                    SupplierNameSnapshot: i.SupplierNameSnapshot,
                    UnitSymbol: i.UnitSymbol,
                    PreviousStockSnapshot: previousStock,
                    CountedQuantity: i.CountedQuantity,
                    Difference: difference,
                    UnitCostSnapshot: unitCost,
                    CostDifference: costDifference,
                    IsProductActive: isProductActive);
            })
            .ToList();

        var totalOverage = isDraft
            ? Math.Round(items.Where(i => i.Difference > 0m).Sum(i => i.Difference), 4, MidpointRounding.AwayFromZero)
            : count.TotalOverageUnits;
        var totalShortage = isDraft
            ? Math.Round(items.Where(i => i.Difference < 0m).Sum(i => Math.Abs(i.Difference)), 4, MidpointRounding.AwayFromZero)
            : count.TotalShortageUnits;
        var netUnitDifference = isDraft
            ? Math.Round(totalOverage - totalShortage, 4, MidpointRounding.AwayFromZero)
            : count.NetUnitDifference;
        var totalCostDifference = isDraft
            ? Math.Round(items.Sum(i => i.CostDifference), 2, MidpointRounding.AwayFromZero)
            : count.TotalCostDifference;

        return new InventoryCountDetailDto(
            Id: count.Id,
            Folio: count.Folio,
            FolioDisplay: count.FolioDisplay,
            Status: count.Status,
            CreatedAtUtc: count.CreatedAtUtc,
            UpdatedAtUtc: count.UpdatedAtUtc,
            CompletedAtUtc: count.CompletedAtUtc,
            Notes: count.Notes,
            TotalOverageUnits: totalOverage,
            TotalShortageUnits: totalShortage,
            NetUnitDifference: netUnitDifference,
            TotalCostDifference: totalCostDifference,
            Items: items,
            UserName: count.UserNameSnapshot);
    }

    public async Task<Result<SavedInventoryCountDto>> SaveInventoryCountAsync(
        SaveInventoryCountRequest request,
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

        var drafts = new List<InventoryCountItemDraft>(request.Items.Count);
        foreach (var itemReq in request.Items)
        {
            if (!trackedProducts.TryGetValue(itemReq.ProductId, out var product))
            {
                return Result.Failure<SavedInventoryCountDto>(
                    DomainError.NotFound("InventoryCount.ProductNotFound", "Uno de los productos del conteo ya no existe."));
            }

            if (request.CompleteNow && !product.IsActive)
            {
                return Result.Failure<SavedInventoryCountDto>(
                    DomainError.Validation(
                        "InventoryCount.InactiveProduct",
                        $"El producto \"{product.Name}\" fue eliminado y no puede inventariarse. Quítalo del conteo antes de concluir."));
            }

            drafts.Add(new InventoryCountItemDraft(
                ProductId: product.Id,
                ProductName: product.Name,
                BarcodeSnapshot: product.Barcode,
                SupplierNameSnapshot: product.Supplier?.Name,
                UnitSymbol: product.UnitOfMeasure?.Symbol ?? "pz",
                PreviousStockSnapshot: product.CurrentStock,
                CountedQuantity: itemReq.CountedQuantity,
                UnitCostSnapshot: product.PurchasePrice));
        }

        InventoryCount count;
        if (request.InventoryCountId.HasValue)
        {
            var existing = await db.InventoryCounts
                .Include(c => c.Items)
                .FirstOrDefaultAsync(c => c.Id == request.InventoryCountId.Value, cancellationToken);

            if (existing is null)
            {
                return Result.Failure<SavedInventoryCountDto>(
                    DomainError.NotFound("InventoryCount.NotFound", "No se encontró el borrador de inventario."));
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
                return Result.Failure<SavedInventoryCountDto>(updateResult.Error);
            }

            // Explicitly delete previous child rows and register new ones so EF Core SQLite tracks replacement cleanly
            db.InventoryCountItems.RemoveRange(previousItems);
            db.InventoryCountItems.AddRange(existing.Items);
            count = existing;
        }
        else
        {
            var maxFolio = await db.InventoryCounts
                .AsNoTracking()
                .Select(c => (long?)c.Folio)
                .MaxAsync(cancellationToken);
            var nextFolio = (maxFolio ?? 0L) + 1L;

            var createResult = InventoryCount.CreateDraft(
                folio: nextFolio,
                notes: request.Notes,
                itemDrafts: drafts,
                utcNow: utcNow,
                userId: request.UserId,
                userNameSnapshot: request.UserNameSnapshot);

            if (createResult.IsFailure)
            {
                return Result.Failure<SavedInventoryCountDto>(createResult.Error);
            }

            count = createResult.Value;
            db.InventoryCounts.Add(count);
        }

        if (request.CompleteNow)
        {
            foreach (var item in count.Items)
            {
                var product = trackedProducts[item.ProductId];
                item.ApplyCompletionSnapshot(product.CurrentStock, product.PurchasePrice);
                product.SetStock(item.CountedQuantity, utcNow);
            }

            var completeResult = count.Complete(utcNow, request.UserId, request.UserNameSnapshot);
            if (completeResult.IsFailure)
            {
                return Result.Failure<SavedInventoryCountDto>(completeResult.Error);
            }
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Result.Success(new SavedInventoryCountDto(
            InventoryCountId: count.Id,
            Folio: count.Folio,
            FolioDisplay: count.FolioDisplay,
            Status: count.Status,
            ItemsCount: count.Items.Count,
            NetUnitDifference: count.NetUnitDifference,
            TotalCostDifference: count.TotalCostDifference));
    }

    public async Task<Result<SavedInventoryCountDto>> CompleteDraftAsync(
        Guid inventoryCountId,
        DateTimeOffset utcNow,
        Guid? userId = null,
        string? userNameSnapshot = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var count = await db.InventoryCounts
            .Include(c => c.Items)
            .FirstOrDefaultAsync(c => c.Id == inventoryCountId, cancellationToken);

        if (count is null)
        {
            return Result.Failure<SavedInventoryCountDto>(
                DomainError.NotFound("InventoryCount.NotFound", "No se encontró el borrador de inventario."));
        }

        if (count.Status != InventoryCountStatus.Draft)
        {
            return Result.Failure<SavedInventoryCountDto>(
                DomainError.Conflict("InventoryCount.AlreadyCompleted", "Este inventario ya fue concluido."));
        }

        if (count.Items.Count == 0)
        {
            return Result.Failure<SavedInventoryCountDto>(
                DomainError.Validation("InventoryCount.EmptyItems", "Captura al menos un producto antes de concluir el inventario."));
        }

        var distinctProductIds = count.Items.Select(i => i.ProductId).Distinct().ToList();
        var trackedProducts = await db.Products
            .Where(p => distinctProductIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);

        foreach (var item in count.Items)
        {
            if (!trackedProducts.TryGetValue(item.ProductId, out var product))
            {
                return Result.Failure<SavedInventoryCountDto>(
                    DomainError.NotFound("InventoryCount.ProductNotFound", "Uno de los productos del conteo ya no existe."));
            }

            if (!product.IsActive)
            {
                return Result.Failure<SavedInventoryCountDto>(
                    DomainError.Validation(
                        "InventoryCount.InactiveProduct",
                        $"El producto \"{product.Name}\" fue eliminado y no puede inventariarse. Quítalo del conteo antes de concluir."));
            }
        }

        foreach (var item in count.Items)
        {
            var product = trackedProducts[item.ProductId];
            item.ApplyCompletionSnapshot(product.CurrentStock, product.PurchasePrice);
            product.SetStock(item.CountedQuantity, utcNow);
        }

        var completeResult = count.Complete(utcNow, userId, userNameSnapshot);
        if (completeResult.IsFailure)
        {
            return Result.Failure<SavedInventoryCountDto>(completeResult.Error);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Result.Success(new SavedInventoryCountDto(
            InventoryCountId: count.Id,
            Folio: count.Folio,
            FolioDisplay: count.FolioDisplay,
            Status: count.Status,
            ItemsCount: count.Items.Count,
            NetUnitDifference: count.NetUnitDifference,
            TotalCostDifference: count.TotalCostDifference));
    }

    public async Task<Result> DeleteDraftAsync(
        Guid inventoryCountId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var count = await db.InventoryCounts
            .FirstOrDefaultAsync(c => c.Id == inventoryCountId, cancellationToken);

        if (count is null)
        {
            return Result.Failure(
                DomainError.NotFound("InventoryCount.NotFound", "No se encontró el borrador de inventario."));
        }

        if (count.Status != InventoryCountStatus.Draft)
        {
            return Result.Failure(
                DomainError.Conflict("InventoryCount.CannotDeleteCompleted", "No se puede eliminar un inventario ya concluido."));
        }

        db.InventoryCounts.Remove(count);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
