namespace DinaryPOS.Application.Modules.Inventory;

public enum ProductStatusFilter
{
    ActiveOnly = 0,
    InactiveOnly = 1,
    All = 2,
    LowStockOnly = 3,
}

public sealed record ProductFilter(
    string? SearchText = null,
    ProductStatusFilter Status = ProductStatusFilter.ActiveOnly,
    Guid? CategoryId = null,
    Guid? SalesGroupId = null);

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

public sealed record ProductDetailDto(
    Guid Id,
    string Name,
    string? Description,
    string? LocationReference,
    string? Barcode,
    decimal CurrentStock,
    decimal? MinStock,
    decimal? MaxStock,
    Guid UnitOfMeasureId,
    Guid? CategoryId,
    Guid? SupplierId,
    decimal? PurchasePrice,
    decimal SalePrice,
    decimal? WholesaleMinQuantity,
    decimal? WholesalePrice,
    decimal? TaxRate,
    string? ImagePath,
    string? ImageAbsolutePath,
    bool IsActive,
    IReadOnlyList<Guid> SalesGroupIds);

public sealed record SaveProductRequest(
    string Name,
    string? Description,
    string? LocationReference,
    string? Barcode,
    decimal CurrentStock,
    decimal? MinStock,
    decimal? MaxStock,
    Guid UnitOfMeasureId,
    Guid? CategoryId,
    Guid? SupplierId,
    decimal? PurchasePrice,
    decimal SalePrice,
    decimal? WholesaleMinQuantity,
    decimal? WholesalePrice,
    decimal? TaxRate,
    string? SourceImageFilePath,
    bool RemoveExistingImage,
    IReadOnlyList<Guid> SalesGroupIds);

public sealed record UnitLookupDto(Guid Id, string Name, string Symbol, bool IsDefault)
{
    public string DisplayLabel => $"{Name} ({Symbol})";
}

public sealed record LookupItemDto(Guid Id, string Name);

public sealed record SalesGroupLookupDto(Guid Id, string Name, string? ColorHex, bool IsSystem);

public sealed record InventoryLookupsDto(
    IReadOnlyList<UnitLookupDto> Units,
    IReadOnlyList<LookupItemDto> Categories,
    IReadOnlyList<LookupItemDto> Suppliers,
    IReadOnlyList<SalesGroupLookupDto> SalesGroups);
