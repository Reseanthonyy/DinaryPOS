using DinaryPOS.Application.Features.Shrinkage.GetShrinkages;
using DinaryPOS.Application.Features.Shrinkage.SaveShrinkage;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Shrinkage;

namespace DinaryPOS.Application.Abstractions.Persistence;

public interface IShrinkageRepository
{
    Task<IReadOnlyList<ShrinkageSummaryDto>> GetShrinkagesAsync(
        ShrinkageStatus status,
        DateTimeOffset? fromUtc = null,
        DateTimeOffset? toUtc = null,
        string? searchText = null,
        CancellationToken cancellationToken = default);

    Task<ShrinkageDetailDto?> GetShrinkageDetailAsync(
        Guid shrinkageId,
        CancellationToken cancellationToken = default);

    Task<Result<SavedShrinkageDto>> SaveShrinkageAsync(
        SaveShrinkageRequest request,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteDraftAsync(
        Guid shrinkageId,
        CancellationToken cancellationToken = default);
}
