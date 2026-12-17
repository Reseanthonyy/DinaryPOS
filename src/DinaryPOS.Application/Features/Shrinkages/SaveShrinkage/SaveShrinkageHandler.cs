using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Shrinkages;

namespace DinaryPOS.Application.Features.Shrinkages.SaveShrinkage;

public sealed record SaveShrinkageItemRequest(
    Guid ProductId,
    decimal Quantity);

public sealed record SaveShrinkageRequest(
    Guid? ShrinkageId,
    string? Notes,
    bool CompleteNow,
    IReadOnlyList<SaveShrinkageItemRequest> Items,
    Guid? UserId = null,
    string? UserNameSnapshot = null);

public sealed record SavedShrinkageDto(
    Guid ShrinkageId,
    long Folio,
    string FolioDisplay,
    ShrinkageStatus Status,
    int ItemsCount,
    decimal TotalUnits,
    decimal TotalCost,
    int ItemsWithoutCostCount);

public sealed class SaveShrinkageHandler
{
    private readonly IShrinkageRepository _repository;
    private readonly TimeProvider _timeProvider;
    private readonly ICurrentUserService? _currentUserService;

    public SaveShrinkageHandler(
        IShrinkageRepository repository,
        TimeProvider timeProvider,
        ICurrentUserService? currentUserService = null)
    {
        _repository = repository;
        _timeProvider = timeProvider;
        _currentUserService = currentUserService;
    }

    public Task<Result<SavedShrinkageDto>> HandleAsync(
        SaveShrinkageRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.Items is null || request.Items.Count == 0)
        {
            return Task.FromResult(Result.Failure<SavedShrinkageDto>(
                DomainError.Validation("Shrinkage.EmptyItems", "Captura la merma de al menos un producto.")));
        }

        var effectiveRequest = request;
        if (effectiveRequest.UserId is null && _currentUserService?.CurrentUser is { } currentUser)
        {
            effectiveRequest = effectiveRequest with
            {
                UserId = currentUser.Id,
                UserNameSnapshot = currentUser.FullName,
            };
        }

        return _repository.SaveShrinkageAsync(effectiveRequest, _timeProvider.GetUtcNow(), cancellationToken);
    }
}
