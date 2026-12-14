using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.InventoryCounts;

namespace DinaryPOS.Application.Features.InventoryCounts.GetInventoryCountDetail;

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

public sealed class GetInventoryCountDetailHandler
{
    private readonly IInventoryCountRepository _repository;

    public GetInventoryCountDetailHandler(IInventoryCountRepository repository)
    {
        _repository = repository;
    }

    public Task<InventoryCountDetailDto?> HandleAsync(
        Guid inventoryCountId,
        CancellationToken cancellationToken = default)
        => _repository.GetInventoryCountDetailAsync(inventoryCountId, cancellationToken);
}
