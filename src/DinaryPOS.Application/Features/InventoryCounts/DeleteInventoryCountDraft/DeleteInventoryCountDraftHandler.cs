using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;

namespace DinaryPOS.Application.Features.InventoryCounts.DeleteInventoryCountDraft;

public sealed class DeleteInventoryCountDraftHandler
{
    private readonly IInventoryCountRepository _repository;

    public DeleteInventoryCountDraftHandler(IInventoryCountRepository repository)
    {
        _repository = repository;
    }

    public Task<Result> HandleAsync(
        Guid inventoryCountId,
        CancellationToken cancellationToken = default)
        => _repository.DeleteDraftAsync(inventoryCountId, cancellationToken);
}
