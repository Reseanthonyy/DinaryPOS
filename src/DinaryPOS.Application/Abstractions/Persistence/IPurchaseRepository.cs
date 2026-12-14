using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Purchases.GetPurchaseCatalog;
using DinaryPOS.Application.Features.Purchases.GetPurchaseDetail;
using DinaryPOS.Application.Features.Purchases.GetPurchases;
using DinaryPOS.Application.Features.Purchases.SavePurchase;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Purchases;

namespace DinaryPOS.Application.Abstractions.Persistence;

public interface IPurchaseRepository
{
    Task<PagedResult<PurchaseCatalogProductDto>> GetCatalogPageAsync(
        PurchaseCatalogFilter filter,
        PageRequest pageRequest,
        CancellationToken cancellationToken = default);

    Task<PurchaseCatalogProductDto?> FindActiveProductByBarcodeAsync(
        string barcode,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, PurchaseCatalogProductDto>> GetActiveProductsByIdsAsync(
        IReadOnlyCollection<Guid> productIds,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PurchaseSummaryDto>> GetPurchasesAsync(
        PurchaseStatus status,
        string? searchText = null,
        CancellationToken cancellationToken = default);

    Task<PagedResult<PurchaseSummaryDto>> GetPurchasesPageAsync(
        PurchaseStatus status,
        PageRequest pageRequest,
        string? searchText = null,
        CancellationToken cancellationToken = default);

    Task<PurchaseDetailDto?> GetPurchaseDetailAsync(
        Guid purchaseId,
        CancellationToken cancellationToken = default);

    Task<Result<SavedPurchaseDto>> SavePurchaseAsync(
        SavePurchaseRequest request,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteDraftAsync(
        Guid purchaseId,
        CancellationToken cancellationToken = default);
}
