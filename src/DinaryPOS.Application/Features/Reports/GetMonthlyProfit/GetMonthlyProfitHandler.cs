using DinaryPOS.Application.Abstractions.Persistence;

namespace DinaryPOS.Application.Features.Reports.GetMonthlyProfit;

public sealed record MonthlyProfitRowDto(
    int Year,
    int Month,
    string YearMonthLabel,
    decimal RevenueTotal,
    decimal CostOfGoodsSold,
    decimal ExpensesTotal,
    int ExpensesCount,
    decimal TaxTotal,
    decimal RegisteredGrossProfit,
    decimal NetProfit,
    int SalesTicketsCount,
    int ItemsWithoutCostCount,
    decimal ShrinkagesTotal = 0m,
    int ShrinkagesCount = 0,
    int ShrinkageItemsWithoutCostCount = 0);

public sealed record MonthlyProfitSummaryDto(
    int MonthsCount,
    decimal RevenueTotal,
    decimal CostOfGoodsSold,
    decimal ExpensesTotal,
    decimal TaxTotal,
    decimal NetProfit,
    int ItemsWithoutCostCount,
    decimal ShrinkagesTotal = 0m,
    int ShrinkageItemsWithoutCostCount = 0);

public sealed record MonthlyProfitResultDto(
    IReadOnlyList<MonthlyProfitRowDto> Rows,
    MonthlyProfitSummaryDto Summary);

public sealed class GetMonthlyProfitHandler
{
    private readonly IMonthlyProfitRepository _repository;
    private readonly TimeProvider _timeProvider;

    public GetMonthlyProfitHandler(
        IMonthlyProfitRepository repository,
        TimeProvider? timeProvider = null)
    {
        _repository = repository;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public Task<MonthlyProfitResultDto> HandleAsync(CancellationToken cancellationToken = default)
        => _repository.GetMonthlyProfitAsync(_timeProvider.GetLocalNow().Offset, cancellationToken);
}
