using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Shrinkage;

namespace DinaryPOS.Application.Features.Shrinkage.GetShrinkages;

public sealed record ShrinkageSummaryDto(
    Guid Id,
    long Folio,
    string FolioDisplay,
    ShrinkageStatus Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    int ItemsCount,
    decimal TotalUnits,
    decimal TotalCostLoss,
    decimal TotalSaleValueLoss);

public sealed record ShrinkageDetailItemDto(
    Guid Id,
    Guid ProductId,
    string ProductName,
    string? BarcodeSnapshot,
    string? SupplierNameSnapshot,
    string UnitSymbol,
    decimal Quantity,
    decimal UnitCostSnapshot,
    decimal UnitSalePriceSnapshot,
    decimal TotalCostLoss,
    decimal TotalSaleValueLoss,
    decimal? PreviousStockSnapshot,
    decimal? ActualStockDeducted,
    bool IsProductActive);

public sealed record ShrinkageDetailDto(
    Guid Id,
    long Folio,
    string FolioDisplay,
    ShrinkageStatus Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    decimal TotalUnits,
    decimal TotalCostLoss,
    decimal TotalSaleValueLoss,
    IReadOnlyList<ShrinkageDetailItemDto> Items);

public sealed class GetShrinkagesHandler
{
    private readonly IShrinkageRepository _repository;

    public GetShrinkagesHandler(IShrinkageRepository repository)
    {
        _repository = repository;
    }

    public Task<IReadOnlyList<ShrinkageSummaryDto>> GetDraftsAsync(
        string? searchText = null,
        CancellationToken cancellationToken = default)
        => _repository.GetShrinkagesAsync(
            ShrinkageStatus.Draft,
            fromUtc: null,
            toUtc: null,
            searchText: searchText,
            cancellationToken: cancellationToken);

    public Task<IReadOnlyList<ShrinkageSummaryDto>> GetCompletedAsync(
        DateTimeOffset? fromUtc = null,
        DateTimeOffset? toUtc = null,
        string? searchText = null,
        CancellationToken cancellationToken = default)
        => _repository.GetShrinkagesAsync(
            ShrinkageStatus.Completed,
            fromUtc: fromUtc,
            toUtc: toUtc,
            searchText: searchText,
            cancellationToken: cancellationToken);

    public Task<ShrinkageDetailDto?> GetDetailAsync(
        Guid shrinkageId,
        CancellationToken cancellationToken = default)
        => _repository.GetShrinkageDetailAsync(shrinkageId, cancellationToken);
}
