using DinaryPOS.Application.Abstractions.Export;
using DinaryPOS.Application.Abstractions.Import;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Features.Inventory.ExportProducts;
using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;
using DinaryPOS.Application.Features.Inventory.ImportProducts;
using DinaryPOS.Desktop.Features.Inventory;
using DinaryPOS.Desktop.Services;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Inventory;
using Xunit;

namespace DinaryPOS.Desktop.Tests;

public sealed class CatalogImportViewModelTests
{
    private sealed class FakeFilePickerService : ICatalogFilePickerService
    {
        public string? NextPath { get; set; }
        public string? NextExportPath { get; set; }
        public (string SuggestedName, TabularExportFormat Format)? LastExportRequest { get; private set; }

        public Task<string?> PickCatalogFileAsync() => Task.FromResult(NextPath);

        public Task<string?> PickCatalogExportFileAsync(string suggestedFileName, TabularExportFormat format)
        {
            LastExportRequest = (suggestedFileName, format);
            return Task.FromResult(NextExportPath);
        }
    }

    private sealed class FakeTabularFileWriter : ITabularFileWriter
    {
        public string? LastFilePath { get; private set; }
        public TabularExportFormat? LastFormat { get; private set; }
        public TabularExportDocument? LastDocument { get; private set; }
        public Result NextResult { get; set; } = Result.Success();

        public Task<Result> WriteFileAsync(
            string filePath,
            TabularExportFormat format,
            TabularExportDocument document,
            CancellationToken cancellationToken = default)
        {
            LastFilePath = filePath;
            LastFormat = format;
            LastDocument = document;
            return Task.FromResult(NextResult);
        }
    }

    private sealed class FakeTabularFileReader : ITabularFileReader
    {
        public TabularWorkbookData? NextWorkbook { get; set; }

        public Task<Result<TabularWorkbookData>> ReadFileAsync(
            string filePath,
            IProgress<CatalogImportProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            progress?.Report(new CatalogImportProgress("Leyendo archivo de prueba...", 1, 1));
            return NextWorkbook is null
                ? Task.FromResult(Result.Failure<TabularWorkbookData>(DomainError.NotFound("Test.NoFile", "Sin archivo")))
                : Task.FromResult(Result.Success(NextWorkbook));
        }
    }

    private sealed class FakeCatalogImportRepository : ICatalogImportRepository
    {
        public CatalogImportLookupSnapshot Snapshot { get; set; } = new(
            new Dictionary<string, ExistingProductBarcodeInfo>(StringComparer.OrdinalIgnoreCase),
            new HashSet<string>(StringComparer.Ordinal),
            new HashSet<string>(StringComparer.Ordinal));

        public ImportProductsBatchRequest? LastImportedBatch { get; private set; }

        public Task<CatalogImportLookupSnapshot> GetExistingSnapshotAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(Snapshot);

        public Task<Result<ImportProductsSummaryDto>> ImportProductsAsync(
            ImportProductsBatchRequest request,
            DateTimeOffset utcNow,
            IProgress<CatalogImportProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            LastImportedBatch = request;
            progress?.Report(new CatalogImportProgress($"Guardando productos ({request.Rows.Count} / {request.Rows.Count})...", request.Rows.Count, request.Rows.Count));
            return Task.FromResult(Result.Success(new ImportProductsSummaryDto(
                CreatedCount: request.Rows.Count,
                UpdatedCount: 0,
                SkippedExistingCount: 0,
                SkippedInvalidCount: 0,
                CreatedSuppliersCount: 1,
                CreatedCategoriesCount: 1)));
        }
    }

    private static (
        CatalogImportViewModel ViewModel,
        FakeTabularFileReader Reader,
        FakeCatalogImportRepository Repo,
        FakeFilePickerService Picker,
        FakeInventoryRepository InventoryRepo,
        FakeTabularFileWriter Writer,
        FakeToastService Toast) CreateHarness()
    {
        var reader = new FakeTabularFileReader();
        var picker = new FakeFilePickerService();
        var repo = new FakeCatalogImportRepository();
        var inventoryRepo = new FakeInventoryRepository();
        var writer = new FakeTabularFileWriter();
        var importHandler = new ImportProductsHandler(repo, TimeProvider.System);
        var exportHandler = new ExportProductsHandler(inventoryRepo, writer);
        var lookupsHandler = new GetInventoryLookupsHandler(inventoryRepo);
        var toast = new FakeToastService();

        var vm = new CatalogImportViewModel(reader, picker, importHandler, exportHandler, lookupsHandler, toast);
        return (vm, reader, repo, picker, inventoryRepo, writer, toast);
    }

    [Fact]
    public async Task AutoDetectTitleRowAndArbitraryColumnOrder_ShouldAutoMapAndIgnoreUnknownColumns()
    {
        var (vm, reader, _, _, _, _, _) = CreateHarness();
        reader.NextWorkbook = new TabularWorkbookData("mama.xlsx",
        [
            new TabularSheetData("Hoja1",
            [
                ["CATÁLOGO DE PRODUCTOS MI TIENDA"],
                ["Nombre", "Código de barras", "Proveedor", "Pedidos", "TL", "Precio venta", "Existencias", "Existencia mínima", "Referencia"],
                ["Galletas María", "75010001", "Gamesa", "0", "A1", "$18.50", "12", "3", "Pasillo 2"],
            ]),
        ]);

        await vm.LoadFromFilePathAsync("mama.xlsx");

        Assert.Equal(2, vm.HeaderRowNumber); // Detected Row 2 despite Row 1 title banner!

        vm.ContinueToMappingCommand.Execute(null);
        Assert.Equal(2, vm.CurrentStep);

        Assert.Equal(CatalogImportField.Name, vm.ColumnMappings[0].SelectedField.Field);
        Assert.Equal(CatalogImportField.Barcode, vm.ColumnMappings[1].SelectedField.Field);
        Assert.Equal(CatalogImportField.Supplier, vm.ColumnMappings[2].SelectedField.Field);
        Assert.Equal(CatalogImportField.Ignore, vm.ColumnMappings[3].SelectedField.Field); // Pedidos ignored
        Assert.Equal(CatalogImportField.Ignore, vm.ColumnMappings[4].SelectedField.Field); // TL ignored
        Assert.Equal(CatalogImportField.SalePrice, vm.ColumnMappings[5].SelectedField.Field);
        Assert.Equal(CatalogImportField.CurrentStock, vm.ColumnMappings[6].SelectedField.Field);
        Assert.Equal(CatalogImportField.MinStock, vm.ColumnMappings[7].SelectedField.Field);
        Assert.Equal(CatalogImportField.LocationReference, vm.ColumnMappings[8].SelectedField.Field);
    }

    [Fact]
    public async Task SeveritySorting_SwappedBarcodeAndName_Duplicates_AndInlineEditing_ShouldWorkSmoothly()
    {
        var (vm, reader, repo, _, _, _, _) = CreateHarness();
        reader.NextWorkbook = new TabularWorkbookData("catalogo.csv",
        [
            new TabularSheetData("CSV",
            [
                ["Código de barras", "Nombre", "Proveedor", "Precio compra", "Precio venta", "Existencias"],
                ["75090001", "Producto limpio", "Lala", "10", "15", "5"],                         // Row #2 -> Valid
                ["mantecada de manzana", "7501055300075", "Bimbo", "$15.00", "$22.00", "-4"],   // Row #3 -> Warning (swapped + negative stock)
                ["75020001", "Producto repetido 1", "Lala", "10", "15", "5"],                   // Row #4 -> Error (dup)
                ["75020001", "Producto repetido 2", "Lala", "10", "15", "5"],                   // Row #5 -> Error (dup)
                ["CH-12'3#4", "Juguete chino", "Mayorista", "", "", "3"],                       // Row #6 -> Warning (symbols + empty sale)
                ["", "", "Bimbo", "5", "10", "1"],                                              // Row #7 -> Error (empty name)
            ]),
        ]);

        await vm.LoadFromFilePathAsync("catalogo.csv");
        vm.ContinueToMappingCommand.Execute(null);
        await vm.BuildPreviewCommand.ExecuteAsync(null);

        Assert.Equal(3, vm.CurrentStep);
        Assert.Equal(3, vm.ErrorsCount);        // #4, #5, #7
        Assert.Equal(3, vm.ReadyToImportCount); // #2, #3, #6
        Assert.Equal(6, vm.VisiblePreviewRows.Count);

        // Default SeverityFirst sorting: Errors (#4, #5, #7) -> Warnings (#3, #6) -> Valid (#2)
        Assert.Equal([4, 5, 7, 3, 6, 2], vm.VisiblePreviewRows.Select(r => r.SourceRowNumber).ToArray());

        // Switching to OriginalRowOrder restores #2..#7
        vm.SelectedSortOrder = vm.SortOrderOptions[1];
        Assert.Equal([2, 3, 4, 5, 6, 7], vm.VisiblePreviewRows.Select(r => r.SourceRowNumber).ToArray());

        // Switch back to SeverityFirst
        vm.SelectedSortOrder = vm.SortOrderOptions[0];

        // Swapped row detection + 1-click swap without list reset
        var swappedRow = vm.VisiblePreviewRows.Single(r => r.SourceRowNumber == 3);
        Assert.True(swappedRow.CanSwapBarcodeAndName);
        Assert.True(swappedRow.IsWarningRow);

        swappedRow.SwapBarcodeAndNameCommand.Execute(null);
        Assert.Equal("7501055300075", swappedRow.BarcodeText);
        Assert.Equal("mantecada de manzana", swappedRow.NameText);
        Assert.False(swappedRow.CanSwapBarcodeAndName);

        // Fix one duplicate barcode inline (#5): BOTH #4 and #5 should revalidate immediately without full rebuild!
        var dup1 = vm.VisiblePreviewRows.Single(r => r.SourceRowNumber == 4);
        var dup2 = vm.VisiblePreviewRows.Single(r => r.SourceRowNumber == 5);
        Assert.True(dup1.IsErrorRow);
        Assert.True(dup2.IsErrorRow);

        dup2.BarcodeText = "75020002";
        Assert.False(dup1.IsErrorRow);
        Assert.False(dup2.IsErrorRow);
        Assert.Equal(1, vm.ErrorsCount);        // Only empty-name #7 left!
        Assert.Equal(5, vm.ReadyToImportCount);

        // Filter to errors only -> only row #7
        vm.ToggleFilterIssuesCommand.Execute("errors");
        var errorOnly = Assert.Single(vm.VisiblePreviewRows);
        Assert.Equal(7, errorOnly.SourceRowNumber);

        // Filter to issues (errors + warnings) -> #7 (error), #3 (stock -4->0 warning), #6 (symbols + empty price warning)
        vm.ToggleFilterIssuesCommand.Execute("issues");
        Assert.Equal([7, 3, 6], vm.VisiblePreviewRows.Select(r => r.SourceRowNumber).ToArray());

        // Confirm import: imports 5 valid rows and omits the 1 invalid row
        await vm.ConfirmImportCommand.ExecuteAsync(null);
        Assert.Equal(4, vm.CurrentStep);
        Assert.NotNull(repo.LastImportedBatch);
        Assert.Equal(5, repo.LastImportedBatch!.Rows.Count);
        Assert.Equal(1, vm.FinalTotalSkippedCount);
        Assert.False(vm.IsBusy);
    }

    [Fact]
    public async Task LoadAndConfirmImport_ShouldReportProgressAndClearBusyStateAfterCompletion()
    {
        var (vm, reader, _, _, _, _, _) = CreateHarness();
        reader.NextWorkbook = new TabularWorkbookData("catalogo.csv",
        [
            new TabularSheetData("CSV",
            [
                ["Nombre", "Código de barras", "Precio venta", "Existencias"],
                ["Producto 1", "750111", "10", "5"],
            ]),
        ]);

        var stages = new List<string>();
        vm.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(CatalogImportViewModel.ProgressStage) &&
                !string.IsNullOrEmpty(vm.ProgressStage))
            {
                stages.Add(vm.ProgressStage);
            }
        };

        await vm.LoadFromFilePathAsync("catalogo.csv");
        Assert.Contains(stages, s => s.Contains("Leyendo", StringComparison.OrdinalIgnoreCase));
        Assert.False(vm.IsBusy);

        vm.ContinueToMappingCommand.Execute(null);
        await vm.BuildPreviewCommand.ExecuteAsync(null);
        Assert.Contains(stages, s => s.Contains("Analizando", StringComparison.OrdinalIgnoreCase));
        Assert.False(vm.IsBusy);

        await vm.ConfirmImportCommand.ExecuteAsync(null);
        Assert.Contains(stages, s => s.Contains("Guardando", StringComparison.OrdinalIgnoreCase));
        Assert.False(vm.IsBusy);
        Assert.Equal(string.Empty, vm.ProgressStage);
    }

    private static readonly string[] PaginatedHeaders = ["Nombre", "Código de barras", "Precio venta", "Existencias"];

    [Fact]
    public async Task Step3Pagination_ShouldShow25RowsPerPageAndImportAllValidRowsAcrossPages()
    {
        var (vm, reader, repo, _, _, _, _) = CreateHarness();
        var sheetRows = new List<IReadOnlyList<string>>
        {
            PaginatedHeaders,
        };

        for (var i = 1; i <= 30; i++)
        {
            sheetRows.Add([$"Producto {i:00}", $"750300{i:0000}", "25", "10"]);
        }

        reader.NextWorkbook = new TabularWorkbookData("paginado.csv",
        [
            new TabularSheetData("CSV", sheetRows),
        ]);

        await vm.LoadFromFilePathAsync("paginado.csv");
        vm.ContinueToMappingCommand.Execute(null);
        await vm.BuildPreviewCommand.ExecuteAsync(null);

        // Page 1 shows 25 of 30
        Assert.Equal(30, vm.Pagination.TotalCount);
        Assert.Equal(2, vm.Pagination.TotalPages);
        Assert.Equal("Mostrando 1–25 de 30", vm.Pagination.RangeSummaryText);
        Assert.Equal(25, vm.VisiblePreviewRows.Count);

        // Page 2 shows remaining 5
        vm.Pagination.NextPageCommand.Execute(null);
        Assert.Equal(2, vm.Pagination.CurrentPage);
        Assert.Equal("Mostrando 26–30 de 30", vm.Pagination.RangeSummaryText);
        Assert.Equal(5, vm.VisiblePreviewRows.Count);

        // Go back to Page 1 and confirm import -> imports ALL 30 valid rows across both pages
        vm.Pagination.PreviousPageCommand.Execute(null);
        Assert.Equal(25, vm.VisiblePreviewRows.Count);

        await vm.ConfirmImportCommand.ExecuteAsync(null);
        Assert.Equal(4, vm.CurrentStep);
        Assert.NotNull(repo.LastImportedBatch);
        Assert.Equal(30, repo.LastImportedBatch!.Rows.Count);
    }

    [Fact]
    public async Task ExportCatalog_WithFormatAndFilters_ShouldInvokeHandlerAndShowToast()
    {
        var (vm, _, _, picker, inventoryRepo, writer, toast) = CreateHarness();
        var supplierA = new LookupItemDto(Guid.CreateVersion7(), "Proveedor A");
        var supplierB = new LookupItemDto(Guid.CreateVersion7(), "Proveedor B");
        inventoryRepo.Lookups = new([], [], [supplierA, supplierB], []);

        var prodA = Product.Create(new ProductData(
            Name: "Producto Alfa",
            Description: null,
            LocationReference: null,
            Barcode: "7501001",
            CurrentStock: 2m,
            MinStock: 5m,
            MaxStock: null,
            UnitOfMeasureId: FakeInventoryRepository.DefaultUnitId,
            CategoryId: null,
            SupplierId: supplierA.Id,
            PurchasePrice: 10m,
            SalePrice: 15m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            ImagePath: null), DateTimeOffset.UtcNow).Value;

        var prodB = Product.Create(new ProductData(
            Name: "Producto Beta",
            Description: null,
            LocationReference: null,
            Barcode: "7501002",
            CurrentStock: 20m,
            MinStock: 5m,
            MaxStock: null,
            UnitOfMeasureId: FakeInventoryRepository.DefaultUnitId,
            CategoryId: null,
            SupplierId: supplierB.Id,
            PurchasePrice: 10m,
            SalePrice: 15m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            ImagePath: null), DateTimeOffset.UtcNow).Value;

        inventoryRepo.Products.Add(prodA);
        inventoryRepo.Products.Add(prodB);

        await vm.LoadExportLookupsAsync();
        Assert.Equal(3, vm.ExportSupplierOptions.Count);

        vm.SelectedExportFormat = vm.ExportFormatOptions[1]; // CSV
        vm.SelectedExportSupplier = vm.ExportSupplierOptions.First(s => s.Id == supplierA.Id);
        vm.ExportLowStockOnly = true;
        picker.NextExportPath = "/tmp/export-test.csv";

        await vm.ExportCatalogCommand.ExecuteAsync(null);

        Assert.NotNull(picker.LastExportRequest);
        Assert.Equal(TabularExportFormat.Csv, picker.LastExportRequest!.Value.Format);
        Assert.Equal("/tmp/export-test.csv", writer.LastFilePath);
        Assert.Equal(TabularExportFormat.Csv, writer.LastFormat);
        Assert.NotNull(writer.LastDocument);
        Assert.Single(writer.LastDocument!.Rows);
        Assert.Equal("Producto Alfa", writer.LastDocument.Rows[0][1].Value);
        Assert.False(vm.HasStepError);
        Assert.False(vm.IsBusy);
        Assert.False(toast.IsError);
        Assert.Contains("1 producto", toast.Message);
    }

    [Fact]
    public async Task ExportCatalog_WhenDialogCancelled_ShouldDoNothing()
    {
        var (vm, _, _, picker, _, writer, toast) = CreateHarness();
        picker.NextExportPath = null;

        await vm.ExportCatalogCommand.ExecuteAsync(null);

        Assert.Null(writer.LastDocument);
        Assert.False(vm.HasStepError);
        Assert.Null(toast.Message);
    }

    [Fact]
    public async Task ExportCatalog_WhenEmptyFilterFails_ShouldShowStepError()
    {
        var (vm, _, _, picker, _, writer, _) = CreateHarness();
        picker.NextExportPath = "/tmp/vacio.xlsx";

        await vm.ExportCatalogCommand.ExecuteAsync(null);

        Assert.Null(writer.LastDocument);
        Assert.True(vm.HasStepError);
        Assert.Contains("No hay productos", vm.StepError);
    }

    [Fact]
    public async Task PreviewValidation_TaxAndWholesaleFields_ShouldValidatePairAndRanges()
    {
        var (vm, reader, _, _, _, _, _) = CreateHarness();
        reader.NextWorkbook = new TabularWorkbookData("completo.xlsx",
        [
            new TabularSheetData("Productos",
            [
                ["Código", "Nombre *", "Precio venta", "Existencias", "IVA %", "Mayoreo Mín.", "Precio Mayoreo"],
                ["750101", "Producto IVA malo", "20", "5", "150", "", ""],
                ["750102", "Producto Mayoreo cojo", "20", "5", "16", "6", ""],
                ["750103", "Producto Completo", "25", "10", "16", "6", "21.50"],
            ]),
        ]);

        await vm.LoadFromFilePathAsync("completo.xlsx");
        vm.ContinueToMappingCommand.Execute(null);
        await vm.BuildPreviewCommand.ExecuteAsync(null);

        Assert.Equal(2, vm.ErrorsCount);
        Assert.Equal(1, vm.ReadyToImportCount);

        var validRow = Assert.Single(vm.VisiblePreviewRows, r => r.BarcodeText == "750103");
        Assert.True(validRow.IsValidRow);
        Assert.NotNull(validRow.BuiltInput);
        Assert.Equal(16m, validRow.BuiltInput!.TaxRate);
        Assert.Equal(6m, validRow.BuiltInput.WholesaleMinQuantity);
        Assert.Equal(21.50m, validRow.BuiltInput.WholesalePrice);
    }

    [Fact]
    public async Task DownloadTemplate_ShouldRequestSavePathAndWriteTwoSheetTemplate()
    {
        var (vm, _, _, picker, _, writer, toast) = CreateHarness();
        picker.NextExportPath = "/tmp/plantilla-catalogo-dinarypos.xlsx";

        await vm.DownloadTemplateCommand.ExecuteAsync(null);

        Assert.NotNull(picker.LastExportRequest);
        Assert.Equal(TabularExportFormat.Xlsx, picker.LastExportRequest!.Value.Format);
        Assert.Equal("/tmp/plantilla-catalogo-dinarypos.xlsx", writer.LastFilePath);
        Assert.NotNull(writer.LastDocument);
        Assert.Equal("Productos", writer.LastDocument!.SheetName);
        Assert.NotNull(writer.LastDocument.AdditionalSheets);
        var instructions = Assert.Single(writer.LastDocument.AdditionalSheets!);
        Assert.Equal("Instrucciones", instructions.Name);
        Assert.Contains("Plantilla descargada", toast.Message);
    }

    [Fact]
    public async Task ExportLiveCountAndCategoryFilter_ShouldUpdateCountDisableWhenZeroAndPassCategoryId()
    {
        var (vm, _, _, picker, inventoryRepo, writer, _) = CreateHarness();
        var catBeverages = new LookupItemDto(Guid.CreateVersion7(), "Bebidas");
        var catSnacks = new LookupItemDto(Guid.CreateVersion7(), "Botanas");
        inventoryRepo.Lookups = new([], [catBeverages, catSnacks], [], []);

        var soda = Product.Create(new ProductData(
            Name: "Refresco",
            Description: null,
            LocationReference: null,
            Barcode: "7505001",
            CurrentStock: 10m,
            MinStock: 2m,
            MaxStock: null,
            UnitOfMeasureId: FakeInventoryRepository.DefaultUnitId,
            CategoryId: catBeverages.Id,
            SupplierId: null,
            PurchasePrice: 10m,
            SalePrice: 18m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            ImagePath: null), DateTimeOffset.UtcNow).Value;

        inventoryRepo.Products.Add(soda);

        await vm.LoadExportLookupsAsync();
        Assert.Equal(1, vm.ExportMatchingCount);
        Assert.True(vm.CanExportCatalog);
        Assert.Equal("1 producto listo para exportar", vm.ExportCountSummaryText);

        // Select empty category -> live count drops to 0 and disables export button
        vm.SelectedExportCategory = vm.ExportCategoryOptions.First(c => c.Id == catSnacks.Id);
        await Task.Delay(50);
        Assert.Equal(0, vm.ExportMatchingCount);
        Assert.False(vm.CanExportCatalog);
        Assert.True(vm.HasNoExportMatches);

        // Switch to Bebidas -> exports only that category
        vm.SelectedExportCategory = vm.ExportCategoryOptions.First(c => c.Id == catBeverages.Id);
        await Task.Delay(50);
        Assert.Equal(1, vm.ExportMatchingCount);
        Assert.True(vm.CanExportCatalog);

        picker.NextExportPath = "/tmp/bebidas.xlsx";
        await vm.ExportCatalogCommand.ExecuteAsync(null);

        Assert.NotNull(writer.LastDocument);
        Assert.Single(writer.LastDocument!.Rows);
        Assert.Equal("Refresco", writer.LastDocument.Rows[0][1].Value);
    }
}
