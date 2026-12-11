using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.InventoryCounts;

namespace DinaryPOS.Application.Features.InventoryCounts.GetInventoryCounts;

public sealed record InventoryCountSummaryDto(
    Guid Id,
    long Folio,
    string FolioDisplay,
    InventoryCountStatus Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    string? Notes,
    int ItemsCount,
    int AdjustedItemsCount,
    decimal TotalOverageUnits,
    decimal TotalShortageUnits,
    decimal NetUnitDifference,
    decimal TotalCostDifference,
    string? UserName = null);

public sealed record InventoryCountDetailItemDto(
    Guid Id,
    Guid ProductId,
    string ProductName,
    string? BarcodeSnapshot,
    string? SupplierNameSnapshot,
    string UnitSymbol,
    decimal PreviousStockSnapshot,
    decimal CountedQuantity,
    decimal Difference,
    decimal? UnitCostSnapshot,
    decimal CostDifference,
    bool IsProductActive);

public sealed record InventoryCountDetailDto(
    Guid Id,
    long Folio,
    string FolioDisplay,
    InventoryCountStatus Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    string? Notes,
    decimal TotalOverageUnits,
    decimal TotalShortageUnits,
    decimal NetUnitDifference,
    decimal TotalCostDifference,
    IReadOnlyList<InventoryCountDetailItemDto> Items,
    string? UserName = null);

public sealed class GetInventoryCountsHandler
{
    private readonly IInventoryCountRepository _repository;

    public GetInventoryCountsHandler(IInventoryCountRepository repository)
    {
        _repository = repository;
    }

    public Task<IReadOnlyList<InventoryCountSummaryDto>> GetDraftsAsync(
        string? searchText = null,
        CancellationToken cancellationToken = default)
        => _repository.GetInventoryCountsAsync(InventoryCountStatus.Draft, searchText, cancellationToken);

    public Task<IReadOnlyList<InventoryCountSummaryDto>> GetCompletedAsync(
        string? searchText = null,
        CancellationToken cancellationToken = default)
        => _repository.GetInventoryCountsAsync(InventoryCountStatus.Completed, searchText, cancellationToken);

    public Task<InventoryCountDetailDto?> GetDetailAsync(
        Guid inventoryCountId,
        CancellationToken cancellationToken = default)
        => _repository.GetInventoryCountDetailAsync(inventoryCountId, cancellationToken);
}
