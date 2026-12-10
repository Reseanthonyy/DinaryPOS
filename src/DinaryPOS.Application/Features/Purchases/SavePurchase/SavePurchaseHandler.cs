using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Security;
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
    IReadOnlyList<SavePurchaseItemRequest> Items,
    Guid? UserId = null,
    string? UserNameSnapshot = null);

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
    private readonly ICurrentUserService? _currentUserService;

    public SavePurchaseHandler(
        IPurchaseRepository repository,
        TimeProvider timeProvider,
        ICurrentUserService? currentUserService = null)
    {
        _repository = repository;
        _timeProvider = timeProvider;
        _currentUserService = currentUserService;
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

        var effectiveRequest = request;
        if (effectiveRequest.UserId is null && _currentUserService?.CurrentUser is { } currentUser)
        {
            effectiveRequest = effectiveRequest with
            {
                UserId = currentUser.Id,
                UserNameSnapshot = currentUser.FullName,
            };
        }

        return _repository.SavePurchaseAsync(effectiveRequest, _timeProvider.GetUtcNow(), cancellationToken);
    }
}
