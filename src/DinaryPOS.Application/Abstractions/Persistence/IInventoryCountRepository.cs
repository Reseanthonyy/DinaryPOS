using DinaryPOS.Application.Features.InventoryCounts.GetInventoryCounts;
using DinaryPOS.Application.Features.InventoryCounts.SaveInventoryCount;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.InventoryCounts;

namespace DinaryPOS.Application.Abstractions.Persistence;

public interface IInventoryCountRepository
{
    Task<IReadOnlyList<InventoryCountSummaryDto>> GetInventoryCountsAsync(
        InventoryCountStatus status,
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
