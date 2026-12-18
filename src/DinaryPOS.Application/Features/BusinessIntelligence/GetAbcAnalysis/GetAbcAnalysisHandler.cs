using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;

namespace DinaryPOS.Application.Features.BusinessIntelligence.GetAbcAnalysis;

public enum AbcMetric
{
    GrossProfit,
    Sales,
}

public enum AbcClassFilter
{
    All,
    A,
    B,
    C,
}

public sealed record AbcAnalysisFilter(
    BiPeriod Period = BiPeriod.Last30Days,
    AbcMetric Metric = AbcMetric.GrossProfit,
    AbcClassFilter ClassFilter = AbcClassFilter.All,
    Guid? SupplierId = null,
    bool OnlyWithoutSupplier = false,
    Guid? CategoryId = null,
    bool OnlyWithoutCategory = false,
    string? SearchText = null);

public sealed record AbcProductRowDto(
    Guid ProductId,
    string Name,
    string? Barcode,
    string UnitSymbol,
    string? SupplierName,
    string? CategoryName,
    decimal UnitsSold,
    decimal SalesSubtotal,
    decimal? GrossProfit,
    decimal CurrentStock,
    decimal SharePercent,
    decimal CumulativePercent,
    string AbcClass);

public sealed record AbcClassSummaryDto(
    int Count,
    decimal SharePercent,
    decimal MetricTotal);

public sealed record AbcAnalysisResultDto(
    IReadOnlyList<AbcProductRowDto> Items,
    int TotalCount,
    int TotalProductsCount,
    decimal TotalMetricValue,
    AbcClassSummaryDto ClassA,
    AbcClassSummaryDto ClassB,
    AbcClassSummaryDto ClassC,
    int ProductsWithoutCostCount);

public sealed class GetAbcAnalysisHandler
{
    private readonly IBusinessIntelligenceRepository _repository;
    private readonly TimeProvider _timeProvider;

    public GetAbcAnalysisHandler(
        IBusinessIntelligenceRepository repository,
        TimeProvider? timeProvider = null)
    {
        _repository = repository;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public Task<AbcAnalysisResultDto> HandleAsync(
        AbcAnalysisFilter filter,
        PageRequest? page = null,
        CancellationToken cancellationToken = default)
        => _repository.GetAbcAnalysisAsync(
            filter,
            page ?? new PageRequest(1, 25),
            _timeProvider.GetLocalNow(),
            cancellationToken);
}
