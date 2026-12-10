using System.Globalization;
using DinaryPOS.Application.Abstractions.Export;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Inventory.GetProducts;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Inventory;

namespace DinaryPOS.Application.Features.Inventory.ExportProducts;

public sealed class ExportProductsHandler
{
    private static readonly IReadOnlyList<string> ExportHeaders =
    [
        "Código",
        "Nombre",
        "Proveedor",
        "Categoría",
        "Unidad",
        "Precio Compra",
        "Precio Venta",
        "Existencias",
        "Stock Mínimo",
        "Referencia",
        "Descripción",
        "IVA %",
        "Mayoreo Mín.",
        "Precio Mayoreo",
    ];

    private static readonly IReadOnlyList<string> TemplateHeaders =
    [
        "Código",
        "Nombre *",
        "Proveedor",
        "Categoría",
        "Unidad",
        "Precio Compra",
        "Precio Venta",
        "Existencias",
        "Stock Mínimo",
        "Referencia",
        "Descripción",
        "IVA %",
        "Mayoreo Mín.",
        "Precio Mayoreo",
    ];

    private readonly IInventoryRepository _inventoryRepository;
    private readonly ITabularFileWriter _fileWriter;

    public ExportProductsHandler(
        IInventoryRepository inventoryRepository,
        ITabularFileWriter fileWriter)
    {
        _inventoryRepository = inventoryRepository;
        _fileWriter = fileWriter;
    }

    public async Task<int> CountMatchingAsync(
        ExportProductsFilter filter,
        CancellationToken cancellationToken = default)
    {
        var productFilter = BuildProductFilter(filter.SupplierId, filter.CategoryId, filter.LowStockOnly);
        var (page, _) = await _inventoryRepository.GetProductsPageAsync(
            productFilter,
            new PageRequest(1, 1),
            cancellationToken);

        return page.TotalCount;
    }

    public async Task<Result<ExportProductsResultDto>> HandleAsync(
        ExportProductsRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.FilePath))
        {
            return Result.Failure<ExportProductsResultDto>(
                DomainError.Validation("CatalogExport.EmptyFilePath", "Selecciona la ruta donde deseas guardar el archivo."));
        }

        var filter = BuildProductFilter(request.SupplierId, request.CategoryId, request.LowStockOnly);

        var products = await _inventoryRepository.GetProductsAsync(filter, cancellationToken);
        if (products.Count == 0)
        {
            return Result.Failure<ExportProductsResultDto>(
                DomainError.Validation(
                    "CatalogExport.EmptyCatalog",
                    "No hay productos que coincidan con el filtro seleccionado para exportar."));
        }

        var rows = new List<IReadOnlyList<TabularCell>>(products.Count);
        foreach (var product in products)
        {
            rows.Add(BuildRow(product));
        }

        var document = new TabularExportDocument(
            SheetName: "Productos",
            Headers: ExportHeaders,
            Rows: rows);

        var writeResult = await _fileWriter.WriteFileAsync(
            request.FilePath,
            request.Format,
            document,
            cancellationToken);

        if (writeResult.IsFailure)
        {
            return Result.Failure<ExportProductsResultDto>(writeResult.Error);
        }

        return Result.Success(new ExportProductsResultDto(
            FilePath: request.FilePath,
            FileName: Path.GetFileName(request.FilePath),
            Format: request.Format,
            ExportedCount: products.Count));
    }

    public async Task<Result> ExportTemplateAsync(
        string filePath,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return Result.Failure(
                DomainError.Validation("CatalogExport.EmptyFilePath", "Selecciona la ruta donde deseas guardar la plantilla."));
        }

        IReadOnlyList<IReadOnlyList<TabularCell>> sampleRows =
        [
            [
                TextCell("7501055300075"),
                TextCell("Refresco Cola 600 ml (EJEMPLO)"),
                TextCell("Embotelladora"),
                TextCell("Bebidas"),
                TextCell("pz"),
                NumberCell(12.50m, "0.00"),
                NumberCell(18.00m, "0.00"),
                NumberCell(24m, "0.####"),
                NumberCell(6m, "0.####"),
                TextCell("Refri 1"),
                TextCell("Ejemplo con IVA y precio de mayoreo"),
                NumberCell(16m, "0.##"),
                NumberCell(12m, "0.####"),
                NumberCell(16.00m, "0.00"),
            ],
            [
                TextCell("7501000200011"),
                TextCell("Huevo Blanco a Granel (EJEMPLO)"),
                TextCell("Granja San Juan"),
                TextCell("Abarrotes"),
                TextCell("kg"),
                NumberCell(38.00m, "0.00"),
                NumberCell(48.00m, "0.00"),
                NumberCell(15.5m, "0.####"),
                NumberCell(5m, "0.####"),
                TextCell("Mostrador"),
                TextCell("Ejemplo a granel sin IVA ni mayoreo"),
                TextCell(string.Empty),
                TextCell(string.Empty),
                TextCell(string.Empty),
            ],
        ];

        IReadOnlyList<IReadOnlyList<TabularCell>> instructionRows =
        [
            [TextCell("Código"), TextCell("Recomendado"), TextCell("Código de barras o SKU. Se conservan ceros a la izquierda, letras y guiones. Úsalo si luego quieres actualizar productos existentes.")],
            [TextCell("Nombre *"), TextCell("Obligatorio"), TextCell("Nombre del producto (máximo 200 caracteres). Es el único campo estrictamente obligatorio.")],
            [TextCell("Proveedor"), TextCell("Opcional"), TextCell("Nombre del proveedor. Si no existe en DinaryPOS, se crea automáticamente sin duplicar mayúsculas o acentos.")],
            [TextCell("Categoría"), TextCell("Opcional"), TextCell("Nombre de la categoría. Si no existe en DinaryPOS, se crea automáticamente.")],
            [TextCell("Unidad"), TextCell("Opcional"), TextCell("Símbolo o nombre de unidad: pz (por defecto), kg, g, l, ml, m. En actualizaciones vacías conserva la unidad actual.")],
            [TextCell("Precio Compra"), TextCell("Opcional"), TextCell("Costo unitario sin símbolo o con $. Si se deja vacío al crear, queda sin costo registrado.")],
            [TextCell("Precio Venta"), TextCell("Recomendado"), TextCell("Precio unitario al público (sin IVA). Si viene vacío al crear producto nuevo, se guarda en $0.00.")],
            [TextCell("Existencias"), TextCell("Recomendado"), TextCell("Cantidad en inventario (acepta decimales para granel, ej. 15.5). Vacío al crear = 0; vacío al actualizar conserva el stock actual.")],
            [TextCell("Stock Mínimo"), TextCell("Opcional"), TextCell("Existencia mínima para alerta de stock bajo.")],
            [TextCell("Referencia"), TextCell("Opcional"), TextCell("Ubicación física en tienda (pasillo, anaquel, refrigerador).")],
            [TextCell("Descripción"), TextCell("Opcional"), TextCell("Notas o presentación del producto.")],
            [TextCell("IVA %"), TextCell("Opcional"), TextCell("Porcentaje de IVA entre 0 y 100 (ej. 16). Vacío = sin IVA.")],
            [TextCell("Mayoreo Mín."), TextCell("Opcional (en pareja)"), TextCell("Cantidad mínima para activar precio de mayoreo (> 0). Si capturas este campo, debes capturar también Precio Mayoreo.")],
            [TextCell("Precio Mayoreo"), TextCell("Opcional (en pareja)"), TextCell("Precio unitario aplicado al alcanzar Mayoreo Mín. Requiere capturar Mayoreo Mín.")],
        ];

        var document = new TabularExportDocument(
            SheetName: "Productos",
            Headers: TemplateHeaders,
            Rows: sampleRows)
        {
            AdditionalSheets =
            [
                new TabularExportSheet(
                    Name: "Instrucciones",
                    Headers: ["Columna", "Requerido", "Formato y notas"],
                    Rows: instructionRows),
            ],
        };

        return await _fileWriter.WriteFileAsync(filePath, TabularExportFormat.Xlsx, document, cancellationToken);
    }

    private static ProductFilter BuildProductFilter(Guid? supplierId, Guid? categoryId, bool lowStockOnly)
        => new(
            Status: lowStockOnly ? ProductStatusFilter.LowStockOnly : ProductStatusFilter.ActiveOnly,
            CategoryId: categoryId,
            SupplierId: supplierId,
            SortBy: ProductSortColumn.Name,
            SortDirection: SortDirection.Ascending);

    private static IReadOnlyList<TabularCell> BuildRow(Product p) =>
    [
        TextCell(p.Barcode),
        TextCell(p.Name),
        TextCell(p.Supplier?.Name),
        TextCell(p.Category?.Name),
        TextCell(p.UnitOfMeasure?.Symbol ?? "pz"),
        OptionalNumberCell(p.PurchasePrice, "0.00"),
        NumberCell(p.SalePrice, "0.00"),
        NumberCell(p.CurrentStock, "0.####"),
        OptionalNumberCell(p.MinStock, "0.####"),
        TextCell(p.LocationReference),
        TextCell(p.Description),
        OptionalNumberCell(p.TaxRate, "0.##"),
        OptionalNumberCell(p.WholesaleMinQuantity, "0.####"),
        OptionalNumberCell(p.WholesalePrice, "0.00"),
    ];

    private static TabularCell TextCell(string? value)
        => new(value ?? string.Empty, TabularCellKind.Text);

    private static TabularCell NumberCell(decimal value, string format)
        => new(value.ToString(format, CultureInfo.InvariantCulture), TabularCellKind.Number);

    private static TabularCell OptionalNumberCell(decimal? value, string format)
        => value.HasValue
            ? NumberCell(value.Value, format)
            : TextCell(string.Empty);
}
