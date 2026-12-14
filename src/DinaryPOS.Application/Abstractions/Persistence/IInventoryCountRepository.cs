using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.InventoryCounts.GetInventoryCountCatalog;
using DinaryPOS.Application.Features.InventoryCounts.GetInventoryCountDetail;
using DinaryPOS.Application.Features.InventoryCounts.GetInventoryCounts;
using DinaryPOS.Application.Features.InventoryCounts.SaveInventoryCount;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.InventoryCounts;

namespace DinaryPOS.Application.Abstractions.Persistence;

public interface IInventoryCountRepository
{
    Task<PagedResult<InventoryCountCatalogProductDto>> GetCatalogPageAsync(
        InventoryCountCatalogFilter filter,
        PageRequest pageRequest,
        CancellationToken cancellationToken = default);

    Task<InventoryCountCatalogProductDto?> FindActiveProductByBarcodeAsync(
        string barcode,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<Guid, InventoryCountCatalogProductDto>> GetActiveProductsByIdsAsync(
        IReadOnlyCollection<Guid> productIds,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<InventoryCountSummaryDto>> GetInventoryCountsAsync(
        InventoryCountStatus status,
        string? searchText = null,
        CancellationToken cancellationToken = default);

    Task<PagedResult<InventoryCountSummaryDto>> GetInventoryCountsPageAsync(
        InventoryCountStatus status,
        PageRequest pageRequest,
        string? searchText = null,
        CancellationToken cancellationToken = default);

    Task<InventoryCountDetailDto?> GetInventoryCountDetailAsync(
        Guid inventoryCountId,
        CancellationToken cancellationToken = default);

    Task<Result<SavedInventoryCountDto>> SaveInventoryCountAsync(
        SaveInventoryCountRequest request,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default);

    Task<Result<SavedInventoryCountDto>> CompleteDraftAsync(
        Guid inventoryCountId,
        DateTimeOffset utcNow,
        Guid? userId = null,
        string? userNameSnapshot = null,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteDraftAsync(
        Guid inventoryCountId,
        CancellationToken cancellationToken = default);
}
