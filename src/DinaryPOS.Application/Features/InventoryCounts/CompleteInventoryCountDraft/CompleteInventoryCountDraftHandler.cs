using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Application.Features.InventoryCounts.SaveInventoryCount;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Features.InventoryCounts.CompleteInventoryCountDraft;

public sealed class CompleteInventoryCountDraftHandler
{
    private readonly IInventoryCountRepository _repository;
    private readonly TimeProvider _timeProvider;
    private readonly ICurrentUserService? _currentUserService;

    public CompleteInventoryCountDraftHandler(
        IInventoryCountRepository repository,
        TimeProvider timeProvider,
        ICurrentUserService? currentUserService = null)
    {
        _repository = repository;
        _timeProvider = timeProvider;
        _currentUserService = currentUserService;
    }

    public Task<Result<SavedInventoryCountDto>> HandleAsync(
        Guid inventoryCountId,
        CancellationToken cancellationToken = default)
    {
        var user = _currentUserService?.CurrentUser;
        return _repository.CompleteDraftAsync(
            inventoryCountId,
            _timeProvider.GetUtcNow(),
            user?.Id,
            user?.FullName,
            cancellationToken);
    }
}
