using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.InventoryCounts;

namespace DinaryPOS.Application.Features.InventoryCounts.SaveInventoryCount;

public sealed record SaveInventoryCountItemRequest(
    Guid ProductId,
    decimal CountedQuantity);

public sealed record SaveInventoryCountRequest(
    Guid? InventoryCountId,
    string? Notes,
    bool CompleteNow,
    IReadOnlyList<SaveInventoryCountItemRequest> Items,
    Guid? UserId = null,
    string? UserNameSnapshot = null);

public sealed record SavedInventoryCountDto(
    Guid InventoryCountId,
    long Folio,
    string FolioDisplay,
    InventoryCountStatus Status,
    int ItemsCount,
    decimal NetUnitDifference,
    decimal TotalCostDifference);

public sealed class SaveInventoryCountHandler
{
    private readonly IInventoryCountRepository _repository;
    private readonly TimeProvider _timeProvider;
    private readonly ICurrentUserService? _currentUserService;

    public SaveInventoryCountHandler(
        IInventoryCountRepository repository,
        TimeProvider timeProvider,
        ICurrentUserService? currentUserService = null)
    {
        _repository = repository;
        _timeProvider = timeProvider;
        _currentUserService = currentUserService;
    }

    public Task<Result<SavedInventoryCountDto>> HandleAsync(
        SaveInventoryCountRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.Items is null || request.Items.Count == 0)
        {
            return Task.FromResult(Result.Failure<SavedInventoryCountDto>(
                DomainError.Validation("InventoryCount.EmptyItems", "Captura el conteo de al menos un producto.")));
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

        return _repository.SaveInventoryCountAsync(effectiveRequest, _timeProvider.GetUtcNow(), cancellationToken);
    }
}
