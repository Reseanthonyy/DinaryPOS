using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Application.Features.Inventory;
using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;

namespace DinaryPOS.Application.Features.Sales.GetPosCatalog;

public sealed record PosProductDto(
    Guid Id,
    string Name,
    string? Barcode,
    string UnitSymbol,
    decimal CurrentStock,
    decimal SalePrice,
    decimal? WholesaleMinQuantity,
    decimal? WholesalePrice,
    decimal? TaxRate,
    string? ImagePath,
    string? ImageAbsolutePath)
{
    public bool IsBulkUnit => ProductUnitRules.IsBulkSymbol(UnitSymbol);
}

public sealed record PosCatalogDto(
    IReadOnlyList<SalesGroupLookupDto> SalesGroups,
    IReadOnlyList<PosProductDto> Products,
    Guid? SelectedSalesGroupId = null);

public sealed class GetPosCatalogHandler
{
    private readonly ISaleRepository _repository;
    private readonly IProductImageStorage _imageStorage;

    public GetPosCatalogHandler(
        ISaleRepository repository,
        IProductImageStorage imageStorage)
    {
        _repository = repository;
        _imageStorage = imageStorage;
    }

    public async Task<PosCatalogDto> HandleAsync(
        string? searchText = null,
        Guid? salesGroupId = null,
        bool defaultToFirstGroup = false,
        CancellationToken cancellationToken = default)
    {
        var catalog = await _repository.GetPosCatalogAsync(
            searchText,
            salesGroupId,
            defaultToFirstGroup,
            cancellationToken);
        var resolvedProducts = catalog.Products
            .Select(p => p with { ImageAbsolutePath = _imageStorage.ResolveAbsolutePath(p.ImagePath) })
            .ToList();

        return new PosCatalogDto(catalog.SalesGroups, resolvedProducts, catalog.SelectedSalesGroupId);
    }

    public async Task<IReadOnlyList<PosProductDto>> SearchAsync(
        string searchText,
        int limit = 12,
        CancellationToken cancellationToken = default)
    {
        var trimmed = searchText?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return [];
        }

        var products = await _repository.SearchPosProductsAsync(trimmed, limit, cancellationToken);
        return products
            .Select(p => p with { ImageAbsolutePath = _imageStorage.ResolveAbsolutePath(p.ImagePath) })
            .ToList();
    }

    public async Task<PosProductDto?> FindByBarcodeAsync(
        string barcode,
        CancellationToken cancellationToken = default)
    {
        var trimmed = barcode?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return null;
        }

        var product = await _repository.FindActiveProductByBarcodeAsync(trimmed, cancellationToken);
        if (product is null)
        {
            return null;
        }

        return product with { ImageAbsolutePath = _imageStorage.ResolveAbsolutePath(product.ImagePath) };
    }
}
