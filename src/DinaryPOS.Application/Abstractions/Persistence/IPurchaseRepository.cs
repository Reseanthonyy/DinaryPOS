using DinaryPOS.Application.Features.Purchases.GetPurchases;
using DinaryPOS.Application.Features.Purchases.SavePurchase;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Purchases;

namespace DinaryPOS.Application.Abstractions.Persistence;

public interface IPurchaseRepository
{
    Task<IReadOnlyList<PurchaseSummaryDto>> GetPurchasesAsync(
        PurchaseStatus status,
        string? searchText = null,
        CancellationToken cancellationToken = default);

    Task<PurchaseDetailDto?> GetPurchaseDetailAsync(
        Guid purchaseId,
        CancellationToken cancellationToken = default);

    Task<Result<SavedPurchaseDto>> SavePurchaseAsync(
        SavePurchaseRequest request,
        DateTimeOffset utcNow,
        CancellationToken cancellationToken = default);

    Task<Result> DeleteDraftAsync(
        Guid purchaseId,
        CancellationToken cancellationToken = default);
}
