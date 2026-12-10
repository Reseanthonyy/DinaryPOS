using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Domain.Purchases;

namespace DinaryPOS.Application.Features.Purchases.GetPurchases;

public sealed record PurchaseSummaryDto(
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
    int ItemsCount,
    decimal TotalUnitsReceived,
    decimal Total,
    string? UserName = null);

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

public sealed class GetPurchasesHandler
{
    private readonly IPurchaseRepository _repository;

    public GetPurchasesHandler(IPurchaseRepository repository)
    {
        _repository = repository;
    }

    public Task<IReadOnlyList<PurchaseSummaryDto>> GetDraftsAsync(
        string? searchText = null,
        CancellationToken cancellationToken = default)
        => _repository.GetPurchasesAsync(PurchaseStatus.Draft, searchText, cancellationToken);

    public Task<IReadOnlyList<PurchaseSummaryDto>> GetCompletedAsync(
        string? searchText = null,
        CancellationToken cancellationToken = default)
        => _repository.GetPurchasesAsync(PurchaseStatus.Completed, searchText, cancellationToken);

    public Task<PurchaseDetailDto?> GetDetailAsync(
        Guid purchaseId,
        CancellationToken cancellationToken = default)
        => _repository.GetPurchaseDetailAsync(purchaseId, cancellationToken);
}
