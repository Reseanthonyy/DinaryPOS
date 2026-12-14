using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;

namespace DinaryPOS.Application.Features.InventoryCounts.GetInventoryCountCatalog;

public sealed record InventoryCountCatalogProductDto(
    Guid Id,
    string Name,
    string? Barcode,
    string UnitSymbol,
    decimal CurrentStock,
    Guid? SupplierId,
    string? SupplierName,
    string? CategoryName,
    decimal? PurchasePrice);

public sealed record InventoryCountCatalogFilter(
    string? SearchText = null,
    Guid? SupplierId = null,
    bool WithoutSupplierOnly = false);

public sealed class GetInventoryCountCatalogHandler
{
    private readonly IInventoryCountRepository _repository;

    public GetInventoryCountCatalogHandler(IInventoryCountRepository repository)
    {
        _repository = repository;
    }

    public Task<PagedResult<InventoryCountCatalogProductDto>> GetPageAsync(
        InventoryCountCatalogFilter filter,
        PageRequest pageRequest,
        CancellationToken cancellationToken = default)
        => _repository.GetCatalogPageAsync(filter, pageRequest, cancellationToken);

    public Task<InventoryCountCatalogProductDto?> FindByBarcodeAsync(
        string barcode,
        CancellationToken cancellationToken = default)
    {
        var trimmed = barcode?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return Task.FromResult<InventoryCountCatalogProductDto?>(null);
        }

        return _repository.FindActiveProductByBarcodeAsync(trimmed, cancellationToken);
    }

    public Task<IReadOnlyDictionary<Guid, InventoryCountCatalogProductDto>> GetByIdsAsync(
        IReadOnlyCollection<Guid> productIds,
        CancellationToken cancellationToken = default)
    {
        if (productIds.Count == 0)
        {
            return Task.FromResult<IReadOnlyDictionary<Guid, InventoryCountCatalogProductDto>>(
                new Dictionary<Guid, InventoryCountCatalogProductDto>());
        }

        return _repository.GetActiveProductsByIdsAsync(productIds, cancellationToken);
    }
}
