using System.Globalization;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.InventoryCounts.GetInventoryCounts;
using DinaryPOS.Application.Features.InventoryCounts.SaveInventoryCount;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.InventoryCounts;
using Microsoft.EntityFrameworkCore;

namespace DinaryPOS.Infrastructure.Persistence.Repositories;

internal sealed class InventoryCountRepository : IInventoryCountRepository
{
    private readonly IDbContextFactory<DinaryPosDbContext> _dbContextFactory;

    public InventoryCountRepository(IDbContextFactory<DinaryPosDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    public async Task<IReadOnlyList<InventoryCountSummaryDto>> GetInventoryCountsAsync(
        InventoryCountStatus status,
        string? searchText = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var raw = await db.InventoryCounts
            .AsNoTracking()
            .Where(c => c.Status == status)
            .OrderByDescending(c => c.CompletedAtUtc ?? c.UpdatedAtUtc)
            .ThenByDescending(c => c.Folio)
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
                Items = c.Items.Select(i => i.Difference).ToList(),
            })
            .ToListAsync(cancellationToken);

        var summaries = raw.Select(c => new InventoryCountSummaryDto(
            Id: c.Id,
            Folio: c.Folio,
            FolioDisplay: $"#I{c.Folio:D5}",
            Status: c.Status,
            CreatedAtUtc: c.CreatedAtUtc,
            UpdatedAtUtc: c.UpdatedAtUtc,
            CompletedAtUtc: c.CompletedAtUtc,
            Notes: c.Notes,
            ItemsCount: c.Items.Count,
            AdjustedItemsCount: c.Items.Count(d => d != 0m),
            TotalOverageUnits: c.TotalOverageUnits,
            TotalShortageUnits: c.TotalShortageUnits,
            NetUnitDifference: c.NetUnitDifference,
            TotalCostDifference: c.TotalCostDifference,
            UserName: c.UserNameSnapshot))
            .ToList();

        if (!string.IsNullOrWhiteSpace(searchText))
        {
            var term = SearchTextHelper.Normalize(searchText);
            summaries = summaries.Where(s =>
                SearchTextHelper.Matches(s.FolioDisplay, term) ||
                SearchTextHelper.Matches(s.Folio.ToString(CultureInfo.InvariantCulture), term) ||
                SearchTextHelper.Matches(s.UserName, term) ||
                SearchTextHelper.Matches(s.Notes, term))
                .ToList();
        }

        return summaries;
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
