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
    int ItemsWithoutCostCount);

public sealed record MonthlyProfitSummaryDto(
    int MonthsCount,
    decimal RevenueTotal,
    decimal CostOfGoodsSold,
    decimal ExpensesTotal,
    decimal TaxTotal,
    decimal NetProfit,
    int ItemsWithoutCostCount);

public sealed record MonthlyProfitResultDto(
    IReadOnlyList<MonthlyProfitRowDto> Rows,
    MonthlyProfitSummaryDto Summary);

public sealed record MonthlyExpenseDetailDto(
    Guid Id,
    DateOnly ExpenseDate,
    string CategoryName,
    string Concept,
    string? Notes,
    string? UserName,
    decimal Amount);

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

    public Task<IReadOnlyList<MonthlyExpenseDetailDto>> GetExpenseDetailsAsync(
        int year,
        int month,
        CancellationToken cancellationToken = default)
        => _repository.GetMonthlyExpenseDetailsAsync(year, month, cancellationToken);
}
