using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Shrinkages;

namespace DinaryPOS.Application.Features.Shrinkages.GetShrinkageDetail;

public sealed record ShrinkageDetailItemDto(
    Guid Id,
    Guid ProductId,
    string ProductName,
    string? BarcodeSnapshot,
    string? SupplierNameSnapshot,
    string UnitSymbol,
    decimal Quantity,
    decimal UnitSalePriceSnapshot,
    decimal? UnitCostSnapshot,
    decimal LineTotalCost,
    bool IsProductActive);

public sealed record ShrinkageDetailDto(
    Guid Id,
    long Folio,
    string FolioDisplay,
    ShrinkageStatus Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    string? Notes,
    decimal TotalUnits,
    decimal TotalCost,
    int ItemsWithoutCostCount,
    IReadOnlyList<ShrinkageDetailItemDto> Items,
    string? UserName = null);

public sealed class GetShrinkageDetailHandler
{
    private readonly IShrinkageRepository _repository;

    public GetShrinkageDetailHandler(IShrinkageRepository repository)
    {
        _repository = repository;
    }

    public Task<ShrinkageDetailDto?> HandleAsync(
        Guid shrinkageId,
        CancellationToken cancellationToken = default)
        => _repository.GetShrinkageDetailAsync(shrinkageId, cancellationToken);
}
