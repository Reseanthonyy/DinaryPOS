using System.Globalization;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Purchases.GetPurchases;
using DinaryPOS.Application.Features.Purchases.SavePurchase;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Purchases;
using Microsoft.EntityFrameworkCore;

namespace DinaryPOS.Infrastructure.Persistence.Repositories;

internal sealed class PurchaseRepository : IPurchaseRepository
{
    private readonly IDbContextFactory<DinaryPosDbContext> _dbContextFactory;

    public PurchaseRepository(IDbContextFactory<DinaryPosDbContext> dbContextFactory)
    {
        _dbContextFactory = dbContextFactory;
    }

    public async Task<IReadOnlyList<PurchaseSummaryDto>> GetPurchasesAsync(
        PurchaseStatus status,
        string? searchText = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(cancellationToken);

        var raw = await db.Purchases
            .AsNoTracking()
            .Where(p => p.Status == status)
            .OrderByDescending(p => p.CompletedAtUtc ?? p.UpdatedAtUtc)
            .ThenByDescending(p => p.Folio)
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
                Items = p.Items.Select(i => new { i.Quantity, i.BonusQuantity }).ToList(),
            })
            .ToListAsync(cancellationToken);

        var summaries = raw.Select(p => new PurchaseSummaryDto(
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
            ItemsCount: p.Items.Count,
            TotalUnitsReceived: PurchasePricingCalculator.RoundQuantity(p.Items.Sum(i => i.Quantity + i.BonusQuantity)),
            Total: p.Total,
            UserName: p.UserNameSnapshot))
            .ToList();

        if (!string.IsNullOrWhiteSpace(searchText))
        {
            var term = SearchTextHelper.Normalize(searchText);
            summaries = summaries.Where(s =>
                SearchTextHelper.Matches(s.FolioDisplay, term) ||
                SearchTextHelper.Matches(s.Folio.ToString(CultureInfo.InvariantCulture), term) ||
                SearchTextHelper.Matches(s.SupplierName, term) ||
                SearchTextHelper.Matches(s.UserName, term) ||
                SearchTextHelper.Matches(s.Notes, term))
                .ToList();
        }

        return summaries;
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
