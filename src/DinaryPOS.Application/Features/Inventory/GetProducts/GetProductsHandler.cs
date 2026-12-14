using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Domain.Inventory;

namespace DinaryPOS.Application.Features.Inventory.GetProducts;

public enum ProductStatusFilter
{
    ActiveOnly = 0,
    InactiveOnly = 1,
    All = 2,
    LowStockOnly = 3,
}

public enum ProductSortColumn
{
    Name = 0,
    Barcode = 1,
    Supplier = 2,
    PurchasePrice = 3,
    SalePrice = 4,
    MinStock = 5,
    CurrentStock = 6,
    LocationReference = 7,
}

public sealed record ProductFilter(
    string? SearchText = null,
    ProductStatusFilter Status = ProductStatusFilter.ActiveOnly,
    Guid? CategoryId = null,
    Guid? SalesGroupId = null,
    Guid? SupplierId = null,
    ProductSortColumn SortBy = ProductSortColumn.Name,
    SortDirection SortDirection = SortDirection.Ascending);

public sealed record ProductListItemDto(
    Guid Id,
    string Name,
    string? Description,
    string? LocationReference,
    string? Barcode,
    decimal CurrentStock,
    decimal? MinStock,
    decimal? MaxStock,
    string UnitName,
    string UnitSymbol,
    string? CategoryName,
    Guid? SupplierId,
    string? SupplierName,
    decimal? PurchasePrice,
    decimal SalePrice,
    decimal? WholesaleMinQuantity,
    decimal? WholesalePrice,
    decimal? TaxRate,
    decimal SalePriceWithTax,
    string? ImageAbsolutePath,
    bool IsActive,
    bool IsLowStock,
    IReadOnlyList<string> SalesGroupNames);

public sealed record ProductPageResult(
    PagedResult<ProductListItemDto> Page,
    int LowStockCount);

public sealed class GetProductsHandler
{
    private readonly IInventoryRepository _repository;
    private readonly IProductImageStorage _imageStorage;

    public GetProductsHandler(
        IInventoryRepository repository,
        IProductImageStorage imageStorage)
    {
        _repository = repository;
        _imageStorage = imageStorage;
    }

    public async Task<IReadOnlyList<ProductListItemDto>> HandleAsync(
        ProductFilter filter,
        CancellationToken cancellationToken = default)
    {
        var products = await _repository.GetProductsAsync(filter, includeSalesGroups: true, cancellationToken);
        return products.Select(MapToDto).ToList();
    }

    public async Task<ProductPageResult> HandlePageAsync(
        ProductFilter filter,
        PageRequest pageRequest,
        CancellationToken cancellationToken = default)
    {
        var (page, lowStockCount) = await _repository.GetProductsPageAsync(filter, pageRequest, cancellationToken);
        var mappedItems = page.Items.Select(MapToDto).ToList();

        return new ProductPageResult(
            Page: new PagedResult<ProductListItemDto>(
                Items: mappedItems,
                TotalCount: page.TotalCount,
                PageNumber: page.PageNumber,
                PageSize: page.PageSize),
            LowStockCount: lowStockCount);
    }

    private ProductListItemDto MapToDto(Product p) => new(
        Id: p.Id,
        Name: p.Name,
        Description: p.Description,
        LocationReference: p.LocationReference,
        Barcode: p.Barcode,
        CurrentStock: p.CurrentStock,
        MinStock: p.MinStock,
        MaxStock: p.MaxStock,
        UnitName: p.UnitOfMeasure?.Name ?? "Pieza",
        UnitSymbol: p.UnitOfMeasure?.Symbol ?? "pz",
        CategoryName: p.Category?.Name,
        SupplierId: p.SupplierId,
        SupplierName: p.Supplier?.Name,
        PurchasePrice: p.PurchasePrice,
        SalePrice: p.SalePrice,
        WholesaleMinQuantity: p.WholesaleMinQuantity,
        WholesalePrice: p.WholesalePrice,
        TaxRate: p.TaxRate,
        SalePriceWithTax: p.SalePriceWithTax,
        ImageAbsolutePath: _imageStorage.ResolveAbsolutePath(p.ImagePath),
        IsActive: p.IsActive,
        IsLowStock: p.IsLowStock,
        SalesGroupNames: p.SalesGroupLinks
            .Where(l => l.SalesGroup is not null && l.SalesGroup.IsActive)
            .OrderBy(l => l.SalesGroup.DisplayOrder)
            .Select(l => l.SalesGroup.Name)
            .ToList());
}
