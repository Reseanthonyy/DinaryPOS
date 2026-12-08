using System.Globalization;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Shrinkage.GetShrinkages;
using DinaryPOS.Application.Features.Shrinkage.SaveShrinkage;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Shrinkage;
using Microsoft.EntityFrameworkCore;

namespace DinaryPOS.Infrastructure.Persistence.Repositories;

internal sealed class ShrinkageRepository : IShrinkageRepository
{
    private readonly IDbContextFactory<DinaryPosDbContext> _dbContextFactory;

    public ShrinkageRepository(IDbContextFactory<DinaryPosDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    public async Task<IReadOnlyList<ShrinkageSummaryDto>> GetShrinkagesAsync(
        ShrinkageStatus status,
        DateTimeOffset? fromUtc = null,
        DateTimeOffset? toUtc = null,
        string? searchText = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        if (fromUtc.HasValue && toUtc.HasValue && fromUtc.Value > toUtc.Value)
        {
            return [];
        }

        var query = db.Shrinkages
            .AsNoTracking()
            .Where(s => s.Status == status);

        if (status == ShrinkageStatus.Completed)
        {
            if (fromUtc.HasValue)
            {
                var from = fromUtc.Value;
                query = query.Where(s => s.CompletedAtUtc.HasValue && s.CompletedAtUtc.Value >= from);
            }

            if (toUtc.HasValue)
            {
                var to = toUtc.Value;
                query = query.Where(s => s.CompletedAtUtc.HasValue && s.CompletedAtUtc.Value <= to);
            }
        }

        var raw = await query
            .OrderByDescending(s => s.CompletedAtUtc ?? s.UpdatedAtUtc)
            .ThenByDescending(s => s.Folio)
            .Select(s => new
            {
                s.Id,
                s.Folio,
                s.Status,
                s.CreatedAtUtc,
                s.UpdatedAtUtc,
                s.CompletedAtUtc,
                s.TotalUnits,
                s.TotalCostLoss,
                s.TotalSaleValueLoss,
                ItemsCount = s.Items.Count,
                ItemNames = s.Items.Select(i => i.ProductName).ToList(),
            })
            .ToListAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(searchText))
        {
            var term = SearchTextHelper.Normalize(searchText);
            raw = raw.Where(s =>
                SearchTextHelper.Matches($"#M{s.Folio:D5}", term) ||
                SearchTextHelper.Matches(s.Folio.ToString(CultureInfo.InvariantCulture), term) ||
                s.ItemNames.Any(n => SearchTextHelper.Matches(n, term)))
                .ToList();
        }

        return raw.Select(s => new ShrinkageSummaryDto(
            Id: s.Id,
            Folio: s.Folio,
            FolioDisplay: $"#M{s.Folio:D5}",
            Status: s.Status,
            CreatedAtUtc: s.CreatedAtUtc,
            UpdatedAtUtc: s.UpdatedAtUtc,
            CompletedAtUtc: s.CompletedAtUtc,
            ItemsCount: s.ItemsCount,
            TotalUnits: s.TotalUnits,
            TotalCostLoss: s.TotalCostLoss,
            TotalSaleValueLoss: s.TotalSaleValueLoss))
            .ToList();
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
        var activeProductIds = await db.Products
            .AsNoTracking()
            .Where(p => productIds.Contains(p.Id) && p.IsActive)
            .Select(p => p.Id)
            .ToHashSetAsync(cancellationToken);

        var items = shrinkage.Items
            .Select(i => new ShrinkageDetailItemDto(
                Id: i.Id,
                ProductId: i.ProductId,
                ProductName: i.ProductName,
                BarcodeSnapshot: i.BarcodeSnapshot,
                SupplierNameSnapshot: i.SupplierNameSnapshot,
                UnitSymbol: i.UnitSymbol,
                Quantity: i.Quantity,
                UnitCostSnapshot: i.UnitCostSnapshot,
                UnitSalePriceSnapshot: i.UnitSalePriceSnapshot,
                TotalCostLoss: i.TotalCostLoss,
                TotalSaleValueLoss: i.TotalSaleValueLoss,
                PreviousStockSnapshot: i.PreviousStockSnapshot,
                ActualStockDeducted: i.ActualStockDeducted,
                IsProductActive: activeProductIds.Contains(i.ProductId)))
            .ToList();

        return new ShrinkageDetailDto(
            Id: shrinkage.Id,
            Folio: shrinkage.Folio,
            FolioDisplay: shrinkage.FolioDisplay,
            Status: shrinkage.Status,
            CreatedAtUtc: shrinkage.CreatedAtUtc,
            UpdatedAtUtc: shrinkage.UpdatedAtUtc,
            CompletedAtUtc: shrinkage.CompletedAtUtc,
            TotalUnits: shrinkage.TotalUnits,
            TotalCostLoss: shrinkage.TotalCostLoss,
            TotalSaleValueLoss: shrinkage.TotalSaleValueLoss,
            Items: items);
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
                        $"El producto \"{product.Name}\" fue eliminado y no puede concluirse en la merma. Quítalo del borrador antes de continuar."));
            }

            drafts.Add(new ShrinkageItemDraft(
                ProductId: product.Id,
                ProductName: product.Name,
                BarcodeSnapshot: product.Barcode,
                SupplierNameSnapshot: product.Supplier?.Name,
                UnitSymbol: product.UnitOfMeasure?.Symbol ?? "pz",
                Quantity: itemReq.Quantity,
                UnitCost: product.PurchasePrice ?? 0m,
                UnitSalePrice: product.SalePrice));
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
            var updateResult = existing.UpdateDraft(drafts, utcNow);
            if (updateResult.IsFailure)
            {
                return Result.Failure<SavedShrinkageDto>(updateResult.Error);
            }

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

            var createResult = Shrinkage.CreateDraft(nextFolio, drafts, utcNow);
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
                var previousStock = product.CurrentStock;
                var deduction = ShrinkageStockCalculator.ComputeStockDeduction(previousStock, item.Quantity);

                item.ApplyCompletionSnapshot(
                    previousStock: previousStock,
                    actualStockDeducted: deduction,
                    unitCost: product.PurchasePrice ?? 0m,
                    unitSalePrice: product.SalePrice);

                if (deduction > 0m)
                {
                    product.AdjustStockBy(-deduction, utcNow);
                }
            }

            var completeResult = shrinkage.Complete(utcNow);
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
            TotalUnits: shrinkage.TotalUnits,
            TotalCostLoss: shrinkage.TotalCostLoss));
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
}
