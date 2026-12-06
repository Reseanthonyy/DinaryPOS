using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Features.Purchases.DeletePurchaseDraft;

public sealed class DeletePurchaseDraftHandler
{
    private readonly IPurchaseRepository _repository;

    public DeletePurchaseDraftHandler(IPurchaseRepository repository)
    {
        _repository = repository;
    }

    public Task<Result> HandleAsync(
        Guid purchaseId,
        CancellationToken cancellationToken = default)
        => _repository.DeleteDraftAsync(purchaseId, cancellationToken);
}
