using DinaryPOS.Application.Abstractions.Persistence;

namespace DinaryPOS.Application.Features.Dashboard.GetDashboardSummary;

public enum DashboardPeriod
{
    Today,
    Last7Days,
    ThisMonth,
}

public sealed record DashboardCashFlowPointDto(
    string Label,
    string TooltipLabel,
    decimal SalesTotal,
    decimal PurchasesTotal);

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
    string PeriodRangeLabel,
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
    decimal ShrinkageCostLossTotal,
    decimal InventoryValueAtCost,
    int ActiveProductsCount,
    int LowStockTotalCount,
    decimal PeriodPurchasesTotal,
    IReadOnlyList<DashboardCashFlowPointDto> CashFlowSeries,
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
        CancellationToken cancellationToken = default)
        => _repository.GetSummaryAsync(period, _timeProvider.GetLocalNow(), cancellationToken);
}
