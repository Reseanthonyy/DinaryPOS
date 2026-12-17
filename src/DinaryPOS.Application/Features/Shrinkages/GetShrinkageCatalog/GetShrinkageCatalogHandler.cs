using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;

namespace DinaryPOS.Application.Features.Shrinkages.GetShrinkageCatalog;

public sealed record ShrinkageCatalogProductDto(
    Guid Id,
    string Name,
    string? Barcode,
    string UnitSymbol,
    decimal CurrentStock,
    Guid? SupplierId,
    string? SupplierName,
    string? CategoryName,
    decimal SalePrice,
    decimal? PurchasePrice);

public sealed record ShrinkageCatalogFilter(
    string? SearchText = null,
    Guid? SupplierId = null,
    bool WithoutSupplierOnly = false);

public sealed class GetShrinkageCatalogHandler
{
    private readonly IShrinkageRepository _repository;

    public GetShrinkageCatalogHandler(IShrinkageRepository repository)
    {
        _repository = repository;
    }

    public Task<PagedResult<ShrinkageCatalogProductDto>> GetPageAsync(
        ShrinkageCatalogFilter filter,
        PageRequest pageRequest,
        CancellationToken cancellationToken = default)
        => _repository.GetCatalogPageAsync(filter, pageRequest, cancellationToken);

    public Task<ShrinkageCatalogProductDto?> FindByBarcodeAsync(
        string barcode,
        CancellationToken cancellationToken = default)
    {
        var trimmed = barcode?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return Task.FromResult<ShrinkageCatalogProductDto?>(null);
        }

        return _repository.FindActiveProductByBarcodeAsync(trimmed, cancellationToken);
    }

    public Task<IReadOnlyDictionary<Guid, ShrinkageCatalogProductDto>> GetByIdsAsync(
        IReadOnlyCollection<Guid> productIds,
        CancellationToken cancellationToken = default)
    {
        if (productIds.Count == 0)
        {
            return Task.FromResult<IReadOnlyDictionary<Guid, ShrinkageCatalogProductDto>>(
                new Dictionary<Guid, ShrinkageCatalogProductDto>());
        }

        return _repository.GetActiveProductsByIdsAsync(productIds, cancellationToken);
    }
}
