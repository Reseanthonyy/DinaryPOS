using DinaryPOS.Application.Abstractions.Persistence;

namespace DinaryPOS.Application.Features.BusinessIntelligence.GetSalesPatterns;

public sealed record SalesPatternWeekdayPointDto(
    int IsoDayOfWeek,
    string Label,
    string ShortLabel,
    decimal SalesTotal,
    int TicketsCount,
    decimal AverageTicket);

public sealed record SalesPatternHourPointDto(
    int Hour,
    string Label,
    string RangeLabel,
    decimal SalesTotal,
    int TicketsCount,
    decimal AverageTicket);

public sealed record SalesPatternsDto(
    BiPeriod Period,
    string PeriodLabel,
    decimal TotalSales,
    int TotalTickets,
    decimal AverageTicket,
    string? BusiestDayLabel,
    decimal BusiestDaySales,
    int BusiestDayTickets,
    string? PeakHourLabel,
    decimal PeakHourSales,
    int PeakHourTickets,
    IReadOnlyList<SalesPatternWeekdayPointDto> ByWeekday,
    IReadOnlyList<SalesPatternHourPointDto> ByHour);

public sealed class GetSalesPatternsHandler
{
    private readonly IBusinessIntelligenceRepository _repository;
    private readonly TimeProvider _timeProvider;

    public GetSalesPatternsHandler(
        IBusinessIntelligenceRepository repository,
        TimeProvider? timeProvider = null)
    {
        _repository = repository;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public Task<SalesPatternsDto> HandleAsync(
        BiPeriod period = BiPeriod.Last30Days,
        CancellationToken cancellationToken = default)
        => _repository.GetSalesPatternsAsync(period, _timeProvider.GetLocalNow(), cancellationToken);
}
