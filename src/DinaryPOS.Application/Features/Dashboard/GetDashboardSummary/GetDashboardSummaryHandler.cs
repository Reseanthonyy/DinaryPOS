using DinaryPOS.Application.Abstractions.Persistence;

namespace DinaryPOS.Application.Features.Dashboard.GetDashboardSummary;

public enum DashboardPeriod
{
    Today,
    Last7Days,
    ThisMonth,
}

public sealed record DashboardProfitabilityPointDto(
    string Label,
    string TooltipLabel,
    decimal SalesTotal,
    decimal CostOfGoodsSold,
    decimal GrossProfit,
    decimal? GrossMarginPercent);

public sealed record DashboardLowStockItemDto(
    Guid ProductId,
    string Name,
    string? Barcode,
    string UnitSymbol,
    string? SupplierName,
    decimal CurrentStock,
    decimal? MinStock,
    decimal UnitsSoldLast30Days,
    bool IsOutOfStock);

public sealed record DashboardTopProductDto(
    Guid ProductId,
    string Name,
    string UnitSymbol,
    decimal QuantitySold,
    decimal RevenueTotal,
    decimal? GrossProfit);

public sealed record DashboardSummaryDto(
    DashboardPeriod Period,
    DashboardPeriod ChartPeriod,
    string PeriodRangeLabel,
    string CurrentMonthName,
    decimal SalesTotal,
    decimal PreviousPeriodSalesTotal,
    decimal? SalesChangePercent,
    int SalesTicketsCount,
    decimal AverageTicket,
    decimal GrossProfitTotal,
    decimal? GrossMarginPercent,
    int ItemsWithoutCostCount,
    decimal ExpensesTotal,
    int ExpensesCount,
    decimal InventoryValueAtCost,
    int ActiveProductsCount,
    int LowStockTotalCount,
    decimal ChartSalesTotal,
    decimal ChartCostOfGoodsSold,
    decimal ChartGrossProfitTotal,
    decimal? ChartGrossMarginPercent,
    IReadOnlyList<DashboardProfitabilityPointDto> ProfitabilitySeries,
    IReadOnlyList<DashboardLowStockItemDto> LowStockItems,
    IReadOnlyList<DashboardTopProductDto> TopProducts);

public sealed class GetDashboardSummaryHandler
{
    private readonly IDashboardRepository _repository;
    private readonly TimeProvider _timeProvider;

    public GetDashboardSummaryHandler(
        IDashboardRepository repository,
        TimeProvider? timeProvider = null)
    {
        _repository = repository;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public Task<DashboardSummaryDto> HandleAsync(
        DashboardPeriod period,
        DashboardPeriod chartPeriod = DashboardPeriod.ThisMonth,
        CancellationToken cancellationToken = default)
        => _repository.GetSummaryAsync(period, chartPeriod, _timeProvider.GetLocalNow(), cancellationToken);
}
