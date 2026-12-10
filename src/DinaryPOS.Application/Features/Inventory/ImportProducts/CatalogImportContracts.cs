namespace DinaryPOS.Application.Features.Inventory.ImportProducts;

public enum CatalogImportField
{
    Ignore = 0,
    Name = 1,
    Barcode = 2,
    Supplier = 3,
    Category = 4,
    LocationReference = 5,
    PurchasePrice = 6,
    SalePrice = 7,
    CurrentStock = 8,
    MinStock = 9,
    UnitOfMeasure = 10,
    Description = 11,
    TaxRate = 12,
    WholesaleMinQuantity = 13,
    WholesalePrice = 14,
}

public enum DuplicateBarcodeMode
{
    SkipExisting = 0,
    UpdateExisting = 1,
}

public enum ImportRowSeverity
{
    Valid = 0,
    Warning = 1,
    Error = 2,
}

public enum CatalogImportSortOrder
{
    SeverityFirst = 0,
    OriginalRowOrder = 1,
}

public sealed record CatalogImportProgress(
    string Stage,
    int Processed,
    int Total,
    bool IsIndeterminate = false)
{
    public double Percentage => Total > 0
        ? Math.Clamp(Processed * 100.0 / Total, 0.0, 100.0)
        : 0.0;
}

public sealed record ExistingProductBarcodeInfo(
    Guid ProductId,
    string Name);

public sealed record CatalogImportLookupSnapshot(
    IReadOnlyDictionary<string, ExistingProductBarcodeInfo> ActiveBarcodes,
    IReadOnlySet<string> NormalizedSupplierNames,
    IReadOnlySet<string> NormalizedCategoryNames);

public sealed record ImportProductRowInput(
    int SourceRowNumber,
    string Name,
    string? Barcode,
    string? SupplierName,
    string? CategoryName,
    string? LocationReference,
    decimal? PurchasePrice,
    decimal? SalePrice,
    decimal? CurrentStock,
    decimal? MinStock,
    string? UnitNameOrSymbol,
    string? Description,
    decimal? TaxRate = null,
    decimal? WholesaleMinQuantity = null,
    decimal? WholesalePrice = null);

public sealed record ImportProductsBatchRequest(
    DuplicateBarcodeMode Mode,
    bool ClampNegativeStockToZero,
    IReadOnlyList<ImportProductRowInput> Rows);

public sealed record ImportProductsSummaryDto(
    int CreatedCount,
    int UpdatedCount,
    int SkippedExistingCount,
    int SkippedInvalidCount,
    int CreatedSuppliersCount,
    int CreatedCategoriesCount);
