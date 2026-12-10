using System.Text;
using DinaryPOS.Application;
using DinaryPOS.Application.Abstractions.Export;
using DinaryPOS.Application.Abstractions.Import;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Inventory.ExportProducts;
using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;
using DinaryPOS.Application.Features.Inventory.GetProducts;
using DinaryPOS.Application.Features.Inventory.ImportProducts;
using DinaryPOS.Application.Features.Inventory.QuickCreateLookup;
using DinaryPOS.Application.Features.Inventory.SaveProduct;
using DinaryPOS.Application.Features.Inventory.SetProductActive;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DinaryPOS.Infrastructure.Tests;

public sealed class CatalogExportIntegrationTests : IAsyncLifetime
{
    private readonly string _tempDir;
    private readonly ServiceProvider _services;

    public CatalogExportIntegrationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"dinarypos-export-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        var dbPath = Path.Combine(_tempDir, "test.db");

        var collection = new ServiceCollection();
        collection
            .AddApplication()
            .AddInfrastructure(
                sqliteConnectionString: $"Data Source={dbPath}",
                dataDirectory: _tempDir);

        _services = collection.BuildServiceProvider();
    }

    public async Task InitializeAsync()
    {
        var initializer = _services.GetRequiredService<IDatabaseInitializer>();
        await initializer.InitializeAsync();
    }

    public async Task DisposeAsync()
    {
        await _services.DisposeAsync();
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public async Task ExportProducts_XlsxRoundTrip_ShouldPreserveBarcodesNumbersHeadersAndAutoMapOnReimport()
    {
        var lookupsHandler = _services.GetRequiredService<QuickCreateLookupHandler>();
        var saveHandler = _services.GetRequiredService<SaveProductHandler>();
        var activeHandler = _services.GetRequiredService<SetProductActiveHandler>();
        var exportHandler = _services.GetRequiredService<ExportProductsHandler>();
        var fileReader = _services.GetRequiredService<ITabularFileReader>();

        var supplier = (await lookupsHandler.CreateSupplierAsync("Lácteos del Sur")).Value;
        var category = (await lookupsHandler.CreateCategoryAsync("Refrigerados")).Value;

        var activeId = (await saveHandler.CreateAsync(new SaveProductRequest(
            Name: "Leche Entera 1L",
            Description: "Caja con 12 piezas, tapa rosca",
            LocationReference: "Refri A-2",
            Barcode: "0075010553",
            CurrentStock: 14.5m,
            MinStock: 5m,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: category.Id,
            SupplierId: supplier.Id,
            PurchasePrice: 19.25m,
            SalePrice: 26.50m,
            WholesaleMinQuantity: 6m,
            WholesalePrice: 24.00m,
            TaxRate: 16m,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []))).Value;

        var inactiveId = (await saveHandler.CreateAsync(new SaveProductRequest(
            Name: "Producto Eliminado",
            Description: null,
            LocationReference: null,
            Barcode: "999000111",
            CurrentStock: 3m,
            MinStock: null,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: null,
            SalePrice: 10m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []))).Value;

        await activeHandler.HandleAsync(inactiveId, isActive: false);

        var exportPath = Path.Combine(_tempDir, "catalogo-exportado.xlsx");
        var exportResult = await exportHandler.HandleAsync(new ExportProductsRequest(
            FilePath: exportPath,
            Format: TabularExportFormat.Xlsx));

        Assert.True(exportResult.IsSuccess);
        Assert.Equal(1, exportResult.Value.ExportedCount);
        Assert.True(File.Exists(exportPath));
        Assert.NotEqual(Guid.Empty, activeId);

        // Round-trip read using ITabularFileReader
        var readResult = await fileReader.ReadFileAsync(exportPath);
        Assert.True(readResult.IsSuccess);
        var sheet = Assert.Single(readResult.Value.Sheets);
        Assert.Equal("Productos", sheet.Name);
        Assert.Equal(2, sheet.Rows.Count); // Header + 1 active product (inactive excluded)

        var headers = sheet.Rows[0];
        Assert.Equal(
            ["Código", "Nombre", "Proveedor", "Categoría", "Unidad", "Precio Compra", "Precio Venta", "Existencias", "Stock Mínimo", "Referencia", "Descripción", "IVA %", "Mayoreo Mín.", "Precio Mayoreo"],
            headers);

        var row = sheet.Rows[1];
        Assert.Equal("0075010553", row[0]); // Leading zeros preserved
        Assert.Equal("Leche Entera 1L", row[1]);
        Assert.Equal("Lácteos del Sur", row[2]);
        Assert.Equal("Refrigerados", row[3]);
        Assert.Equal("pz", row[4]);
        Assert.Equal("19.25", row[5]);
        Assert.Equal("26.50", row[6]);
        Assert.Equal("14.5", row[7]);
        Assert.Equal("5", row[8]);
        Assert.Equal("Refri A-2", row[9]);
        Assert.Equal("Caja con 12 piezas, tapa rosca", row[10]);
        Assert.Equal("16", row[11]);
        Assert.Equal("6", row[12]);
        Assert.Equal("24.00", row[13]);

        // Re-import header auto-mapping should map all 14 exported fields accurately
        Assert.Equal(CatalogImportField.Barcode, CatalogImportAnalyzer.SuggestFieldForHeader(headers[0]));
        Assert.Equal(CatalogImportField.Name, CatalogImportAnalyzer.SuggestFieldForHeader(headers[1]));
        Assert.Equal(CatalogImportField.PurchasePrice, CatalogImportAnalyzer.SuggestFieldForHeader(headers[5]));
        Assert.Equal(CatalogImportField.SalePrice, CatalogImportAnalyzer.SuggestFieldForHeader(headers[6]));
        Assert.Equal(CatalogImportField.MinStock, CatalogImportAnalyzer.SuggestFieldForHeader(headers[8]));
        Assert.Equal(CatalogImportField.TaxRate, CatalogImportAnalyzer.SuggestFieldForHeader(headers[11]));
        Assert.Equal(CatalogImportField.WholesaleMinQuantity, CatalogImportAnalyzer.SuggestFieldForHeader(headers[12]));
        Assert.Equal(CatalogImportField.WholesalePrice, CatalogImportAnalyzer.SuggestFieldForHeader(headers[13]));
    }

    [Fact]
    public async Task ExportProducts_CsvWithSupplierAndLowStockFilters_ShouldWriteUtf8BomAndFilterRows()
    {
        var lookupsHandler = _services.GetRequiredService<QuickCreateLookupHandler>();
        var saveHandler = _services.GetRequiredService<SaveProductHandler>();
        var exportHandler = _services.GetRequiredService<ExportProductsHandler>();

        var supplierA = (await lookupsHandler.CreateSupplierAsync("Distribuidora Alfa")).Value;
        var supplierB = (await lookupsHandler.CreateSupplierAsync("Bodega Beta")).Value;

        await saveHandler.CreateAsync(new SaveProductRequest(
            Name: "Aceite, 900 ml \"Extra\"",
            Description: null,
            LocationReference: "Pasillo 1",
            Barcode: "7502001",
            CurrentStock: 2m,
            MinStock: 5m,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: null,
            SupplierId: supplierA.Id,
            PurchasePrice: 30m,
            SalePrice: 42m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []));

        await saveHandler.CreateAsync(new SaveProductRequest(
            Name: "Arroz 1kg",
            Description: null,
            LocationReference: null,
            Barcode: "7502002",
            CurrentStock: 25m,
            MinStock: 5m,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: null,
            SupplierId: supplierA.Id,
            PurchasePrice: 18m,
            SalePrice: 28m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []));

        await saveHandler.CreateAsync(new SaveProductRequest(
            Name: "Frijol 1kg",
            Description: null,
            LocationReference: null,
            Barcode: "7502003",
            CurrentStock: 1m,
            MinStock: 4m,
            MaxStock: null,
            UnitOfMeasureId: Guid.Empty,
            CategoryId: null,
            SupplierId: supplierB.Id,
            PurchasePrice: 22m,
            SalePrice: 35m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []));

        var csvPath = Path.Combine(_tempDir, "bajo-stock.csv");
        var result = await exportHandler.HandleAsync(new ExportProductsRequest(
            FilePath: csvPath,
            Format: TabularExportFormat.Csv,
            SupplierId: supplierA.Id,
            LowStockOnly: true));

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value.ExportedCount);

        var bytes = await File.ReadAllBytesAsync(csvPath);
        Assert.True(bytes.Length >= 3);
        Assert.Equal(0xEF, bytes[0]);
        Assert.Equal(0xBB, bytes[1]);
        Assert.Equal(0xBF, bytes[2]);

        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        Assert.Contains("\"Aceite, 900 ml \"\"Extra\"\"\"", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Arroz 1kg", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Frijol 1kg", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExportProducts_NoMatchingProducts_ShouldReturnValidationFailureWithoutCreatingFile()
    {
        var exportHandler = _services.GetRequiredService<ExportProductsHandler>();
        var outputPath = Path.Combine(_tempDir, "vacio.xlsx");

        var result = await exportHandler.HandleAsync(new ExportProductsRequest(
            FilePath: outputPath,
            Format: TabularExportFormat.Xlsx));

        Assert.True(result.IsFailure);
        Assert.Equal("CatalogExport.EmptyCatalog", result.Error.Code);
        Assert.False(File.Exists(outputPath));
    }

    [Theory]
    [InlineData(TabularExportFormat.Xlsx)]
    [InlineData(TabularExportFormat.Csv)]
    public async Task ExportAndReimportRoundTrip_XlsxAndCsv_ShouldRestoreAll14FieldsWithoutDataLoss(TabularExportFormat format)
    {
        var lookupsHandler = _services.GetRequiredService<QuickCreateLookupHandler>();
        var getLookups = _services.GetRequiredService<GetInventoryLookupsHandler>();
        var saveHandler = _services.GetRequiredService<SaveProductHandler>();
        var exportHandler = _services.GetRequiredService<ExportProductsHandler>();

        var lookups = await getLookups.HandleAsync();
        var kgUnitId = lookups.Units.First(u => u.Symbol == "kg").Id;
        var supplier = (await lookupsHandler.CreateSupplierAsync("Abarrotes & Más")).Value;
        var category = (await lookupsHandler.CreateCategoryAsync("Granel & Especias")).Value;

        // Seed 100 products including special XML/CSV characters, leading zeros, kg unit, IVA and wholesale
        await saveHandler.CreateAsync(new SaveProductRequest(
            Name: "Café \"Altura\" <500g> & Té",
            Description: "Bolsa sellada; envío rápido",
            LocationReference: "Anaquel B & C",
            Barcode: "0001234500",
            CurrentStock: 12.75m,
            MinStock: 3.5m,
            MaxStock: null,
            UnitOfMeasureId: kgUnitId,
            CategoryId: category.Id,
            SupplierId: supplier.Id,
            PurchasePrice: 85.25m,
            SalePrice: 120.50m,
            WholesaleMinQuantity: 5m,
            WholesalePrice: 108.00m,
            TaxRate: 16m,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []));

        for (var i = 1; i <= 99; i++)
        {
            await saveHandler.CreateAsync(new SaveProductRequest(
                Name: $"Artículo {i:000}",
                Description: null,
                LocationReference: null,
                Barcode: $"75090{i:0000}",
                CurrentStock: i,
                MinStock: 2m,
                MaxStock: null,
                UnitOfMeasureId: Guid.Empty,
                CategoryId: category.Id,
                SupplierId: supplier.Id,
                PurchasePrice: 10m + i,
                SalePrice: 20m + i,
                WholesaleMinQuantity: null,
                WholesalePrice: null,
                TaxRate: null,
                SourceImageFilePath: null,
                RemoveExistingImage: false,
                SalesGroupIds: []));
        }

        var ext = format == TabularExportFormat.Xlsx ? "xlsx" : "csv";
        var filePath = Path.Combine(_tempDir, $"respaldo.{ext}");
        var exportResult = await exportHandler.HandleAsync(new ExportProductsRequest(
            FilePath: filePath,
            Format: format,
            CategoryId: category.Id));

        Assert.True(exportResult.IsSuccess);
        Assert.Equal(100, exportResult.Value.ExportedCount);

        // Restore into a completely fresh SQLite database
        var restoreDir = Path.Combine(_tempDir, $"restore-{ext}");
        Directory.CreateDirectory(restoreDir);
        var restoreServices = new ServiceCollection()
            .AddApplication()
            .AddInfrastructure(
                sqliteConnectionString: $"Data Source={Path.Combine(restoreDir, "restored.db")}",
                dataDirectory: restoreDir)
            .BuildServiceProvider();

        try
        {
            await restoreServices.GetRequiredService<IDatabaseInitializer>().InitializeAsync();
            var reader = restoreServices.GetRequiredService<ITabularFileReader>();
            var importHandler = restoreServices.GetRequiredService<ImportProductsHandler>();
            var getRestored = restoreServices.GetRequiredService<GetProductsHandler>();

            var readRes = await reader.ReadFileAsync(filePath);
            Assert.True(readRes.IsSuccess);
            var rows = readRes.Value.Sheets[0].Rows;
            Assert.Equal(101, rows.Count);

            var batch = new List<ImportProductRowInput>(100);
            for (var r = 1; r < rows.Count; r++)
            {
                var c = rows[r];
                string? Opt(int idx) => idx < c.Count && !string.IsNullOrWhiteSpace(c[idx]) ? c[idx] : null;
                decimal? Dec(int idx) => Opt(idx) is { } txt && CatalogImportAnalyzer.TryParseDecimalCell(txt, out var val) ? val : null;

                batch.Add(new ImportProductRowInput(
                    SourceRowNumber: r + 1,
                    Name: c[1],
                    Barcode: Opt(0),
                    SupplierName: Opt(2),
                    CategoryName: Opt(3),
                    LocationReference: Opt(9),
                    PurchasePrice: Dec(5),
                    SalePrice: Dec(6),
                    CurrentStock: Dec(7),
                    MinStock: Dec(8),
                    UnitNameOrSymbol: Opt(4),
                    Description: Opt(10),
                    TaxRate: Dec(11),
                    WholesaleMinQuantity: Dec(12),
                    WholesalePrice: Dec(13)));
            }

            var importRes = await importHandler.HandleAsync(new ImportProductsBatchRequest(
                Mode: DuplicateBarcodeMode.SkipExisting,
                ClampNegativeStockToZero: true,
                Rows: batch));

            Assert.True(importRes.IsSuccess);
            Assert.Equal(100, importRes.Value.CreatedCount);

            var restoredList = await getRestored.HandleAsync(new ProductFilter());
            Assert.Equal(100, restoredList.Count);

            var special = restoredList.First(p => p.Barcode == "0001234500");
            Assert.Equal("Café \"Altura\" <500g> & Té", special.Name);
            Assert.Equal("Abarrotes & Más", special.SupplierName);
            Assert.Equal("Granel & Especias", special.CategoryName);
            Assert.Equal("kg", special.UnitSymbol);
            Assert.Equal(85.25m, special.PurchasePrice);
            Assert.Equal(120.50m, special.SalePrice);
            Assert.Equal(12.75m, special.CurrentStock);
            Assert.Equal(3.5m, special.MinStock);
            Assert.Equal("Anaquel B & C", special.LocationReference);
            Assert.Equal("Bolsa sellada; envío rápido", special.Description);
            Assert.Equal(16m, special.TaxRate);
            Assert.Equal(5m, special.WholesaleMinQuantity);
            Assert.Equal(108.00m, special.WholesalePrice);
        }
        finally
        {
            await restoreServices.DisposeAsync();
        }
    }

    [Fact]
    public async Task ExportTemplate_ShouldProduceTwoSheetsWithRequiredMarkerAndCleanAutoMapping()
    {
        var exportHandler = _services.GetRequiredService<ExportProductsHandler>();
        var fileReader = _services.GetRequiredService<ITabularFileReader>();

        var templatePath = Path.Combine(_tempDir, "plantilla.xlsx");
        var res = await exportHandler.ExportTemplateAsync(templatePath);

        Assert.True(res.IsSuccess);
        Assert.True(File.Exists(templatePath));

        var readRes = await fileReader.ReadFileAsync(templatePath);
        Assert.True(readRes.IsSuccess);
        Assert.Equal(2, readRes.Value.Sheets.Count);

        var productsSheet = readRes.Value.Sheets[0];
        Assert.Equal("Productos", productsSheet.Name);
        Assert.Equal(3, productsSheet.Rows.Count); // Headers + 2 example rows
        Assert.Equal("Nombre *", productsSheet.Rows[0][1]);

        var mapped = productsSheet.Rows[0]
            .Select(CatalogImportAnalyzer.SuggestFieldForHeader)
            .ToList();
        Assert.DoesNotContain(CatalogImportField.Ignore, mapped);
        Assert.Equal(14, mapped.Distinct().Count());

        var instructionsSheet = readRes.Value.Sheets[1];
        Assert.Equal("Instrucciones", instructionsSheet.Name);
        Assert.Equal(15, instructionsSheet.Rows.Count); // Header + 14 column descriptions
        Assert.Contains(instructionsSheet.Rows, r => r[0] == "Nombre *" && r[1] == "Obligatorio");
    }

    [Fact]
    public async Task UpdateExisting_PartialFileVsExplicitZero_ShouldPreserveUnmappedFieldsAndApplyExplicitZero()
    {
        var getLookups = _services.GetRequiredService<GetInventoryLookupsHandler>();
        var saveHandler = _services.GetRequiredService<SaveProductHandler>();
        var importHandler = _services.GetRequiredService<ImportProductsHandler>();
        var getProducts = _services.GetRequiredService<GetProductsHandler>();

        var lookups = await getLookups.HandleAsync();
        var kgUnitId = lookups.Units.First(u => u.Symbol == "kg").Id;

        await saveHandler.CreateAsync(new SaveProductRequest(
            Name: "Huevo Blanco",
            Description: "Cartón 30 pzas",
            LocationReference: "Mostrador",
            Barcode: "750111222",
            CurrentStock: 18m,
            MinStock: 5m,
            MaxStock: null,
            UnitOfMeasureId: kgUnitId,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: 38m,
            SalePrice: 48m,
            WholesaleMinQuantity: 5m,
            WholesalePrice: 45m,
            TaxRate: 16m,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []));

        // Partial price-only update (stock, unit, IVA, wholesale omitted -> null)
        var partialUpdate = await importHandler.HandleAsync(new ImportProductsBatchRequest(
            Mode: DuplicateBarcodeMode.UpdateExisting,
            ClampNegativeStockToZero: true,
            Rows:
            [
                new ImportProductRowInput(
                    SourceRowNumber: 2,
                    Name: "Huevo Blanco",
                    Barcode: "750111222",
                    SupplierName: null,
                    CategoryName: null,
                    LocationReference: null,
                    PurchasePrice: null,
                    SalePrice: 52m,
                    CurrentStock: null,
                    MinStock: null,
                    UnitNameOrSymbol: null,
                    Description: null),
            ]));

        Assert.True(partialUpdate.IsSuccess);
        Assert.Equal(1, partialUpdate.Value.UpdatedCount);

        var afterPartial = (await getProducts.HandleAsync(new ProductFilter())).Single(p => p.Barcode == "750111222");
        Assert.Equal(52m, afterPartial.SalePrice);
        Assert.Equal(18m, afterPartial.CurrentStock);
        Assert.Equal("kg", afterPartial.UnitSymbol);
        Assert.Equal(16m, afterPartial.TaxRate);
        Assert.Equal(5m, afterPartial.WholesaleMinQuantity);
        Assert.Equal(45m, afterPartial.WholesalePrice);

        // Explicit 0 in CurrentStock MUST update stock to 0
        var explicitZeroUpdate = await importHandler.HandleAsync(new ImportProductsBatchRequest(
            Mode: DuplicateBarcodeMode.UpdateExisting,
            ClampNegativeStockToZero: true,
            Rows:
            [
                new ImportProductRowInput(
                    SourceRowNumber: 2,
                    Name: "Huevo Blanco",
                    Barcode: "750111222",
                    SupplierName: null,
                    CategoryName: null,
                    LocationReference: null,
                    PurchasePrice: null,
                    SalePrice: null,
                    CurrentStock: 0m,
                    MinStock: null,
                    UnitNameOrSymbol: null,
                    Description: null),
            ]));

        Assert.True(explicitZeroUpdate.IsSuccess);
        var afterZero = (await getProducts.HandleAsync(new ProductFilter())).Single(p => p.Barcode == "750111222");
        Assert.Equal(0m, afterZero.CurrentStock);
        Assert.Equal(52m, afterZero.SalePrice);
    }
}
