using System.IO.Compression;
using System.Text;
using DinaryPOS.Application;
using DinaryPOS.Application.Abstractions.Import;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;
using DinaryPOS.Application.Features.Inventory.GetProducts;
using DinaryPOS.Application.Features.Inventory.ImportProducts;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DinaryPOS.Infrastructure.Tests;

public sealed class CatalogImportIntegrationTests : IAsyncLifetime
{
    private readonly string _tempDir;
    private readonly ServiceProvider _services;

    public CatalogImportIntegrationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"dinarypos-import-tests-{Guid.NewGuid():N}");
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
    public async Task TabularFileReader_CsvLatin1WithSemicolonAndTitleRow_ShouldParseAccentsAndQuotedFields()
    {
        var csvPath = Path.Combine(_tempDir, "catalogo.csv");
        var content =
            "Catálogo General\n" +
            "Código de barras;Nombre;Proveedor;Precio compra;Precio venta;Existencias;Pedidos;TL\n" +
            "7501055300075;\"Refresco, 600ml\";Coca-Cola;$12.50;$18.00;10;0;X\n" +
            "ABC-123'45#6;Plátano macho;Frutería;-5;25.50;2;0;Y\n";

        await File.WriteAllBytesAsync(csvPath, Encoding.Latin1.GetBytes(content));

        var reader = _services.GetRequiredService<ITabularFileReader>();
        var result = await reader.ReadFileAsync(csvPath);

        Assert.True(result.IsSuccess);
        var sheet = Assert.Single(result.Value.Sheets);
        Assert.Equal(4, sheet.Rows.Count);
        Assert.Equal(1, CatalogImportAnalyzer.DetectHeaderRowIndex(sheet.Rows));
        Assert.Equal("Refresco, 600ml", sheet.Rows[2][1]);
        Assert.Equal("Frutería", sheet.Rows[3][2]);
        Assert.Equal("ABC-123'45#6", sheet.Rows[3][0]);
    }

    [Fact]
    public async Task TabularFileReader_RealXlsxWithTitleRowSharedStringsAndScientificBarcode_ShouldParseCleanly()
    {
        var xlsxPath = Path.Combine(_tempDir, "catalogo.xlsx");
        CreateSampleXlsx(xlsxPath);

        var reader = _services.GetRequiredService<ITabularFileReader>();
        var result = await reader.ReadFileAsync(xlsxPath);

        Assert.True(result.IsSuccess);
        var sheet = Assert.Single(result.Value.Sheets);
        Assert.Equal("Catálogo", sheet.Name);
        Assert.Equal(1, CatalogImportAnalyzer.DetectHeaderRowIndex(sheet.Rows));
        Assert.Equal("7501055300075", sheet.Rows[2][0]);
        Assert.Equal("Sabritas Original", sheet.Rows[2][1]);
        Assert.Equal("-3", sheet.Rows[2][4]);
    }

    [Fact]
    public async Task ImportProducts_ShouldCreateLookupsWithoutAccentDuplicatesClampNegativeStockAndRespectUpdateMode()
    {
        var importHandler = _services.GetRequiredService<ImportProductsHandler>();
        var getProducts = _services.GetRequiredService<GetProductsHandler>();
        var getLookups = _services.GetRequiredService<GetInventoryLookupsHandler>();

        // 1. First import: SkipExisting with negative stock clamped to 0, unusual symbols kept, new supplier/category deduplicated across casing/accents
        var batch1 = new ImportProductsBatchRequest(
            Mode: DuplicateBarcodeMode.SkipExisting,
            ClampNegativeStockToZero: true,
            Rows:
            [
                new ImportProductRowInput(3, "Leche Lala 1L", "'75010205", "Lala", "Lácteos", "Refri 1", 21.50m, 28.00m, -5m, 3m, null, null),
                new ImportProductRowInput(4, "Yogurt Lala", "CH-99'1#A", "lála", "lacteos", null, 11.00m, 16.00m, 8m, 2m, "pz", null),
                new ImportProductRowInput(5, "Pan suelto sin código", null, "Bimbo", null, null, null, 12.00m, 15m, null, null, null),
            ]);

        var res1 = await importHandler.HandleAsync(batch1);
        Assert.True(res1.IsSuccess);
        Assert.Equal(3, res1.Value.CreatedCount);
        Assert.Equal(0, res1.Value.UpdatedCount);
        Assert.Equal(2, res1.Value.CreatedSuppliersCount); // Lala (reused for "lála") + Bimbo
        Assert.Equal(1, res1.Value.CreatedCategoriesCount); // Lácteos (reused for "lacteos")

        var products = await getProducts.HandleAsync(new ProductFilter());
        var leche = products.First(p => p.Name == "Leche Lala 1L");
        Assert.Equal("75010205", leche.Barcode); // Leading Excel apostrophe stripped
        Assert.Equal(0m, leche.CurrentStock);     // Negative clamped to 0
        Assert.Equal("Refri 1", leche.LocationReference);

        var yogurt = products.First(p => p.Name == "Yogurt Lala");
        Assert.Equal("CH-99'1#A", yogurt.Barcode); // Internal symbols preserved!

        var lookups = await getLookups.HandleAsync();
        Assert.Single(lookups.Suppliers, s => s.Name.Equals("Lala", StringComparison.OrdinalIgnoreCase));
        Assert.Single(lookups.Categories, c => c.Name.Contains("cteos", StringComparison.OrdinalIgnoreCase));

        // 2. Second import: SkipExisting ignores 75010205, creates only new barcode
        var res2 = await importHandler.HandleAsync(new ImportProductsBatchRequest(
            DuplicateBarcodeMode.SkipExisting,
            ClampNegativeStockToZero: true,
            Rows:
            [
                new ImportProductRowInput(2, "Leche Lala Nueva", "75010205", "Lala", null, null, 22m, 30m, 20m, 5m, null, null),
                new ImportProductRowInput(3, "Agua 1L", "75022222", "Bonafont", null, null, 8m, 14m, 24m, 6m, null, null),
            ]));
        Assert.True(res2.IsSuccess);
        Assert.Equal(1, res2.Value.CreatedCount);
        Assert.Equal(1, res2.Value.SkippedExistingCount);

        // 3. Third import: UpdateExisting updates 75010205
        var res3 = await importHandler.HandleAsync(new ImportProductsBatchRequest(
            DuplicateBarcodeMode.UpdateExisting,
            ClampNegativeStockToZero: true,
            Rows:
            [
                new ImportProductRowInput(2, "Leche Lala Actualizada", "75010205", "Lala", null, null, 23m, 31m, 18m, 4m, null, null),
            ]));
        Assert.True(res3.IsSuccess);
        Assert.Equal(1, res3.Value.UpdatedCount);

        var updatedProducts = await getProducts.HandleAsync(new ProductFilter());
        var updatedLeche = updatedProducts.First(p => p.Barcode == "75010205");
        Assert.Equal("Leche Lala Actualizada", updatedLeche.Name);
        Assert.Equal(31m, updatedLeche.SalePrice);
        Assert.Equal(18m, updatedLeche.CurrentStock);
    }

    [Fact]
    public async Task TabularFileReader_XlsxWithTrailingEmptyFormattedXfdCells_ShouldNotAllocate16kColumns()
    {
        var xlsxPath = Path.Combine(_tempDir, "xfd-formatted.xlsx");
        CreateSampleXlsx(xlsxPath, includeTrailingEmptyXfdCells: true);

        var reader = _services.GetRequiredService<ITabularFileReader>();
        var result = await reader.ReadFileAsync(xlsxPath);

        Assert.True(result.IsSuccess);
        var sheet = Assert.Single(result.Value.Sheets);
        Assert.All(sheet.Rows, row => Assert.True(row.Count <= 5, $"Row unexpectedly had {row.Count} columns"));
        Assert.Equal("Sabritas Original", sheet.Rows[2][1]);
    }

    [Fact]
    public async Task ImportProducts_LargeBatch600Products_ShouldPersistInChunksWithMonotonicProgress()
    {
        var importHandler = _services.GetRequiredService<ImportProductsHandler>();
        var getProducts = _services.GetRequiredService<GetProductsHandler>();

        var rows = Enumerable.Range(1, 600)
            .Select(i => new ImportProductRowInput(
                SourceRowNumber: i + 1,
                Name: $"Producto Masivo {i:000}",
                Barcode: $"750800{i:0000}",
                SupplierName: i % 2 == 0 ? "Proveedor A" : "Proveedor B",
                CategoryName: "Abarrotes",
                LocationReference: $"Pasillo {i % 10}",
                PurchasePrice: 10m,
                SalePrice: 15m,
                CurrentStock: 12m,
                MinStock: 2m,
                UnitNameOrSymbol: null,
                Description: null))
            .ToList();

        var reported = new List<CatalogImportProgress>();
        var progress = new ImmediateProgress<CatalogImportProgress>(reported.Add);

        var result = await importHandler.HandleAsync(
            new ImportProductsBatchRequest(
                Mode: DuplicateBarcodeMode.SkipExisting,
                ClampNegativeStockToZero: true,
                Rows: rows),
            progress);

        Assert.True(result.IsSuccess);
        Assert.Equal(600, result.Value.CreatedCount);
        Assert.Equal(2, result.Value.CreatedSuppliersCount);
        Assert.Equal(1, result.Value.CreatedCategoriesCount);

        var allProducts = await getProducts.HandleAsync(new ProductFilter());
        Assert.Equal(600, allProducts.Count);

        var determinateReports = reported.Where(p => !p.IsIndeterminate).ToList();
        Assert.Equal(3, determinateReports.Count); // 600 rows / 250 batch size = 3 chunks
        Assert.Equal([250, 500, 600], determinateReports.Select(p => p.Processed).ToArray());
        Assert.Equal(100.0, determinateReports[^1].Percentage);

        // Re-importing same 600 in SkipExisting mode should skip all 600 cleanly
        var skipResult = await importHandler.HandleAsync(new ImportProductsBatchRequest(
            Mode: DuplicateBarcodeMode.SkipExisting,
            ClampNegativeStockToZero: true,
            Rows: rows));
        Assert.True(skipResult.IsSuccess);
        Assert.Equal(0, skipResult.Value.CreatedCount);
        Assert.Equal(600, skipResult.Value.SkippedExistingCount);
    }

    private sealed class ImmediateProgress<T>(Action<T> onReport) : IProgress<T>
    {
        public void Report(T value) => onReport(value);
    }

    private static void CreateSampleXlsx(string path, bool includeTrailingEmptyXfdCells = false)
    {
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create);

        WriteZipEntry(zip, "[Content_Types].xml", """
            <?xml version="1.0" encoding="UTF-8"?>
            <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
              <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
              <Default Extension="xml" ContentType="application/xml"/>
              <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
              <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
              <Override PartName="/xl/sharedStrings.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml"/>
            </Types>
            """);

        WriteZipEntry(zip, "_rels/.rels", """
            <?xml version="1.0" encoding="UTF-8"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/officeDocument" Target="xl/workbook.xml"/>
            </Relationships>
            """);

        WriteZipEntry(zip, "xl/workbook.xml", """
            <?xml version="1.0" encoding="UTF-8"?>
            <workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"
                      xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
              <sheets>
                <sheet name="Catálogo" sheetId="1" r:id="rId1"/>
              </sheets>
            </workbook>
            """);

        WriteZipEntry(zip, "xl/_rels/workbook.xml.rels", """
            <?xml version="1.0" encoding="UTF-8"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
              <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/worksheet" Target="worksheets/sheet1.xml"/>
            </Relationships>
            """);

        WriteZipEntry(zip, "xl/sharedStrings.xml", """
            <?xml version="1.0" encoding="UTF-8"?>
            <sst xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" count="7" uniqueCount="7">
              <si><t>Reporte Catálogo</t></si>
              <si><t>Código de barras</t></si>
              <si><t>Nombre</t></si>
              <si><t>Precio venta</t></si>
              <si><t>Pedidos</t></si>
              <si><t>Existencias</t></si>
              <si><t>Sabritas Original</t></si>
            </sst>
            """);

        var extraEmptyXfdRow2 = includeTrailingEmptyXfdCells ? "<c r=\"XFD2\" s=\"1\"/>" : string.Empty;
        var extraEmptyXfdRow3 = includeTrailingEmptyXfdCells ? "<c r=\"XFD3\" s=\"1\"/>" : string.Empty;

        WriteZipEntry(zip, "xl/worksheets/sheet1.xml", $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
              <sheetData>
                <row r="1">
                  <c r="A1" t="s"><v>0</v></c>
                </row>
                <row r="2">
                  <c r="A2" t="s"><v>1</v></c>
                  <c r="B2" t="s"><v>2</v></c>
                  <c r="C2" t="s"><v>3</v></c>
                  <c r="D2" t="s"><v>4</v></c>
                  <c r="E2" t="s"><v>5</v></c>
                  {extraEmptyXfdRow2}
                </row>
                <row r="3">
                  <c r="A3"><v>7.501055300075E+12</v></c>
                  <c r="B3" t="s"><v>6</v></c>
                  <c r="C3"><v>18.5</v></c>
                  <c r="E3"><v>-3</v></c>
                  {extraEmptyXfdRow3}
                </row>
              </sheetData>
            </worksheet>
            """);
    }

    private static void WriteZipEntry(ZipArchive zip, string entryName, string content)
    {
        var entry = zip.CreateEntry(entryName);
        using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
        writer.Write(content);
    }
}
