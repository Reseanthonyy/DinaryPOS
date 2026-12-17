using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Domain.Shrinkages;

namespace DinaryPOS.Application.Features.Shrinkages.GetShrinkages;

public sealed record ShrinkageListFilter(
    ShrinkageStatus Status,
    DateTimeOffset? FromUtc = null,
    DateTimeOffset? ToUtc = null,
    string? SearchText = null);

public sealed record ShrinkageSummaryDto(
    Guid Id,
    long Folio,
    string FolioDisplay,
    ShrinkageStatus Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    string? Notes,
    int ItemsCount,
    decimal TotalUnits,
    decimal TotalCost,
    int ItemsWithoutCostCount,
    string? UserName = null);

public sealed record ShrinkageListResultDto(
    PagedResult<ShrinkageSummaryDto> Page,
    decimal TotalUnits,
    decimal TotalCost,
    int ItemsWithoutCostCount);

public sealed class GetShrinkagesHandler
{
    private readonly IShrinkageRepository _repository;

    public GetShrinkagesHandler(IShrinkageRepository repository)
    {
        _repository = repository;
    }

    public async Task<IReadOnlyList<ShrinkageSummaryDto>> GetDraftsAsync(
        string? searchText = null,
        CancellationToken cancellationToken = default)
    {
        var result = await _repository.GetShrinkagesPageAsync(
            new ShrinkageListFilter(ShrinkageStatus.Draft, SearchText: searchText),
            new PageRequest(1, null),
            cancellationToken);
        return result.Page.Items;
    }

    public Task<ShrinkageListResultDto> GetDraftsPageAsync(
        PageRequest pageRequest,
        string? searchText = null,
        CancellationToken cancellationToken = default)
        => _repository.GetShrinkagesPageAsync(
            new ShrinkageListFilter(ShrinkageStatus.Draft, SearchText: searchText),
            pageRequest,
            cancellationToken);

    public Task<ShrinkageListResultDto> GetCompletedPageAsync(
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtc,
        string? searchText,
        PageRequest pageRequest,
        CancellationToken cancellationToken = default)
        => _repository.GetShrinkagesPageAsync(
            new ShrinkageListFilter(ShrinkageStatus.Completed, fromUtc, toUtc, searchText),
            pageRequest,
            cancellationToken);
}
