using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;

namespace DinaryPOS.Application.Features.Reports.GetShrinkageReport;

public enum ShrinkageReportSortBy
{
    Cost = 0,
    Quantity = 1,
    ProductName = 2,
}

public sealed record ShrinkageReportFilter(
    DateTimeOffset? FromUtc = null,
    DateTimeOffset? ToUtc = null,
    string? SearchText = null,
    int TopChartCount = 15,
    ShrinkageReportSortBy SortBy = ShrinkageReportSortBy.Cost,
    bool SortDescending = true);

public sealed record ShrinkageReportSummaryDto(
    int ProductsCount,
    decimal TotalUnits,
    decimal TotalCost,
    int ItemsWithoutCostCount);

public sealed record ShrinkageReportProductDto(
    Guid ProductId,
    string ProductName,
    string? Barcode,
    string UnitSymbol,
    bool IsProductActive,
    decimal TotalQuantity,
    decimal TotalCost,
    bool HasMissingCost);

public sealed record ShrinkageReportResultDto(
    ShrinkageReportSummaryDto Summary,
    IReadOnlyList<ShrinkageReportProductDto> ChartItems,
    PagedResult<ShrinkageReportProductDto> TablePage);

public sealed class GetShrinkageReportHandler
{
    private readonly IShrinkageRepository _repository;

    public GetShrinkageReportHandler(IShrinkageRepository repository)
    {
        _repository = repository;
    }

    public Task<ShrinkageReportResultDto> HandleAsync(
        ShrinkageReportFilter filter,
        PageRequest pageRequest,
        CancellationToken cancellationToken = default)
        => _repository.GetShrinkageReportAsync(filter, pageRequest, cancellationToken);
}
