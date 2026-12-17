using DinaryPOS.Application.Abstractions.Persistence;

namespace DinaryPOS.Application.Features.Reports.GetMonthlyShrinkageDetails;

public sealed record MonthlyShrinkageDetailDto(
    Guid ShrinkageId,
    string FolioDisplay,
    DateTimeOffset CompletedAtUtc,
    string? Notes,
    string? UserName,
    int ItemsCount,
    decimal TotalUnits,
    decimal TotalCost,
    int ItemsWithoutCostCount);

public sealed class GetMonthlyShrinkageDetailsHandler
{
    private readonly IMonthlyProfitRepository _repository;
    private readonly TimeProvider _timeProvider;

    public GetMonthlyShrinkageDetailsHandler(
        IMonthlyProfitRepository repository,
        TimeProvider? timeProvider = null)
    {
        _repository = repository;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public Task<IReadOnlyList<MonthlyShrinkageDetailDto>> HandleAsync(
        int year,
        int month,
        CancellationToken cancellationToken = default)
        => _repository.GetMonthlyShrinkageDetailsAsync(year, month, _timeProvider.GetLocalNow().Offset, cancellationToken);
}
