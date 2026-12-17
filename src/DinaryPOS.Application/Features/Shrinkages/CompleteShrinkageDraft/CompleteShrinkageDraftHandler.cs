using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Application.Features.Shrinkages.SaveShrinkage;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Features.Shrinkages.CompleteShrinkageDraft;

public sealed class CompleteShrinkageDraftHandler
{
    private readonly IShrinkageRepository _repository;
    private readonly TimeProvider _timeProvider;
    private readonly ICurrentUserService? _currentUserService;

    public CompleteShrinkageDraftHandler(
        IShrinkageRepository repository,
        TimeProvider timeProvider,
        ICurrentUserService? currentUserService = null)
    {
        _repository = repository;
        _timeProvider = timeProvider;
        _currentUserService = currentUserService;
    }

    public Task<Result<SavedShrinkageDto>> HandleAsync(
        Guid shrinkageId,
        CancellationToken cancellationToken = default)
    {
        var user = _currentUserService?.CurrentUser;
        return _repository.CompleteDraftAsync(
            shrinkageId,
            _timeProvider.GetUtcNow(),
            user?.Id,
            user?.FullName,
            cancellationToken);
    }
}
