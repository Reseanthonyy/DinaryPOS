using DinaryPOS.Application.Abstractions.Export;

namespace DinaryPOS.Application.Features.Inventory.ExportProducts;

public sealed record ExportProductsFilter(
    Guid? SupplierId = null,
    Guid? CategoryId = null,
    bool LowStockOnly = false);

public sealed record ExportProductsRequest(
    string FilePath,
    TabularExportFormat Format,
    Guid? SupplierId = null,
    bool LowStockOnly = false,
    Guid? CategoryId = null);

public sealed record ExportProductsResultDto(
    string FilePath,
    string FileName,
    TabularExportFormat Format,
    int ExportedCount);
