using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Purchases;

namespace DinaryPOS.Application.Features.Purchases.GetPurchaseDetail;

public sealed record PurchaseDetailItemDto(
    Guid Id,
    Guid ProductId,
    string ProductName,
    string? BarcodeSnapshot,
    string UnitSymbol,
    decimal Quantity,
    decimal BonusQuantity,
    decimal TotalReceivedQuantity,
    bool ProrateBonusIntoCost,
    decimal UnitCost,
    decimal EffectiveUnitCost,
    decimal SalePrice,
    decimal Subtotal,
    decimal? PreviousStockSnapshot,
    decimal? PreviousPurchasePriceSnapshot,
    decimal? AppliedPurchasePrice,
    bool IsProductActive);

public sealed record PurchaseDetailDto(
    Guid Id,
    long Folio,
    string FolioDisplay,
    PurchaseStatus Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    Guid? SupplierId,
    string? SupplierName,
    string? Notes,
    bool AveragePurchasePrice,
    decimal Total,
    IReadOnlyList<PurchaseDetailItemDto> Items,
    string? UserName = null);

public sealed class GetPurchaseDetailHandler
{
    private readonly IPurchaseRepository _repository;

    public GetPurchaseDetailHandler(IPurchaseRepository repository)
    {
        _repository = repository;
    }

    public Task<PurchaseDetailDto?> HandleAsync(
        Guid purchaseId,
        CancellationToken cancellationToken = default)
        => _repository.GetPurchaseDetailAsync(purchaseId, cancellationToken);
}
