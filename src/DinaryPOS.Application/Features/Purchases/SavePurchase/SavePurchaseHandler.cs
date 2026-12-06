using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Purchases;

namespace DinaryPOS.Application.Features.Purchases.SavePurchase;

public sealed record SavePurchaseItemRequest(
    Guid ProductId,
    decimal Quantity,
    decimal BonusQuantity,
    bool ProrateBonusIntoCost,
    decimal UnitCost,
    decimal SalePrice);

public sealed record SavePurchaseRequest(
    Guid? PurchaseId,
    Guid? SupplierId,
    string? Notes,
    bool AveragePurchasePrice,
    bool CompleteNow,
    IReadOnlyList<SavePurchaseItemRequest> Items);

public sealed record SavedPurchaseDto(
    Guid PurchaseId,
    long Folio,
    string FolioDisplay,
    PurchaseStatus Status,
    decimal Total);

public sealed class SavePurchaseHandler
{
    private readonly IPurchaseRepository _repository;
    private readonly TimeProvider _timeProvider;

    public SavePurchaseHandler(
        IPurchaseRepository repository,
        TimeProvider timeProvider)
    {
        _repository = repository;
        _timeProvider = timeProvider;
    }

    public Task<Result<SavedPurchaseDto>> HandleAsync(
        SavePurchaseRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.Items is null || request.Items.Count == 0)
        {
            return Task.FromResult(Result.Failure<SavedPurchaseDto>(
                DomainError.Validation("Purchase.EmptyItems", "Captura al menos un producto con cantidad o regalo mayor a cero.")));
        }

        return _repository.SavePurchaseAsync(request, _timeProvider.GetUtcNow(), cancellationToken);
    }
}
