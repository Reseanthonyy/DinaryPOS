using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;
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

    public Task<PagedResult<PurchaseSummaryDto>> GetCompletedPageAsync(
        PageRequest pageRequest,
        string? searchText = null,
        CancellationToken cancellationToken = default)
        => _repository.GetPurchasesPageAsync(PurchaseStatus.Completed, pageRequest, searchText, cancellationToken);
}
