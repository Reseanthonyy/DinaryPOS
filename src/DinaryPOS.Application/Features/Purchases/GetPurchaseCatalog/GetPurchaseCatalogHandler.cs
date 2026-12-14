using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;

namespace DinaryPOS.Application.Features.Purchases.GetPurchaseCatalog;

public sealed record PurchaseCatalogProductDto(
    Guid Id,
    string Name,
    string? Barcode,
    string UnitSymbol,
    decimal CurrentStock,
    decimal? MinStock,
    Guid? SupplierId,
    string? SupplierName,
    string? CategoryName,
    decimal? PurchasePrice,
    decimal SalePrice);

public sealed record PurchaseCatalogFilter(
    string? SearchText = null,
    Guid? SupplierId = null);

public sealed class GetPurchaseCatalogHandler
{
    private readonly IPurchaseRepository _repository;

    public GetPurchaseCatalogHandler(IPurchaseRepository repository)
    {
        _repository = repository;
    }

    public Task<PagedResult<PurchaseCatalogProductDto>> GetPageAsync(
        PurchaseCatalogFilter filter,
        PageRequest pageRequest,
        CancellationToken cancellationToken = default)
        => _repository.GetCatalogPageAsync(filter, pageRequest, cancellationToken);

    public Task<PurchaseCatalogProductDto?> FindByBarcodeAsync(
        string barcode,
        CancellationToken cancellationToken = default)
    {
        var trimmed = barcode?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return Task.FromResult<PurchaseCatalogProductDto?>(null);
        }

        return _repository.FindActiveProductByBarcodeAsync(trimmed, cancellationToken);
    }

    public Task<IReadOnlyDictionary<Guid, PurchaseCatalogProductDto>> GetByIdsAsync(
        IReadOnlyCollection<Guid> productIds,
        CancellationToken cancellationToken = default)
    {
        if (productIds.Count == 0)
        {
            return Task.FromResult<IReadOnlyDictionary<Guid, PurchaseCatalogProductDto>>(
                new Dictionary<Guid, PurchaseCatalogProductDto>());
        }

        return _repository.GetActiveProductsByIdsAsync(productIds, cancellationToken);
    }
}
