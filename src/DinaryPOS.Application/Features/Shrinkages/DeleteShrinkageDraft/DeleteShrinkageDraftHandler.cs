using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Features.Shrinkages.DeleteShrinkageDraft;

public sealed class DeleteShrinkageDraftHandler
{
    private readonly IShrinkageRepository _repository;

    public DeleteShrinkageDraftHandler(IShrinkageRepository repository)
    {
        _repository = repository;
    }

    public Task<Result> HandleAsync(
        Guid shrinkageId,
        CancellationToken cancellationToken = default)
        => _repository.DeleteDraftAsync(shrinkageId, cancellationToken);
}
