using System.Collections.ObjectModel;
using System.Data.Common;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Abstractions.Export;
using DinaryPOS.Application.Abstractions.Import;
using DinaryPOS.Application.Features.Inventory.ExportProducts;
using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;
using DinaryPOS.Application.Features.Inventory.ImportProducts;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Controls;
using DinaryPOS.Desktop.Services;

namespace DinaryPOS.Desktop.Features.Inventory;

public sealed record CatalogExportFormatOption(TabularExportFormat Format, string Label)
{
    public override string ToString() => Label;
}

public sealed record CatalogImportFieldOption(CatalogImportField Field, string Label)
{
    public override string ToString() => Label;
}

public sealed record DuplicateBarcodeModeOption(DuplicateBarcodeMode Mode, string Label)
{
    public override string ToString() => Label;
}

public sealed record CatalogImportSortOrderOption(CatalogImportSortOrder Order, string Label)
{
    public override string ToString() => Label;
}

public sealed record SheetSelectionOption(int Index, string Name)
{
    public override string ToString() => Name;
}

public sealed record SampleFileLineViewModel(int RowNumber, bool IsHeaderRow, string PreviewText)
{
    public string RowLabel => IsHeaderRow ? $"Fila {RowNumber} (Encabezados)" : $"Fila {RowNumber}";
}

public sealed partial class CatalogImportColumnMappingViewModel : ObservableObject
{
    private readonly Action _onChanged;

    [ObservableProperty]
    private CatalogImportFieldOption _selectedField;

    public CatalogImportColumnMappingViewModel(
        int columnIndex,
        string headerName,
        string sampleValuesText,
        CatalogImportFieldOption initialField,
        Action onChanged)
    {
        ColumnIndex = columnIndex;
        ColumnLetter = ToExcelColumnLetter(columnIndex);
        HeaderName = string.IsNullOrWhiteSpace(headerName) ? $"(Sin nombre - Col {ColumnLetter})" : headerName.Trim();
        SampleValuesText = string.IsNullOrWhiteSpace(sampleValuesText) ? "—" : sampleValuesText;
        _selectedField = initialField;
        _onChanged = onChanged;
    }

    public int ColumnIndex { get; }

    public string ColumnLetter { get; }

    public string HeaderName { get; }

    public string SampleValuesText { get; }

    public string ColumnBadge => $"Col. {ColumnLetter}";

    partial void OnSelectedFieldChanged(CatalogImportFieldOption value) => _onChanged();

    private static string ToExcelColumnLetter(int index)
    {
        var dividend = index + 1;
        var columnName = string.Empty;
        while (dividend > 0)
        {
            var modulo = (dividend - 1) % 26;
            columnName = Convert.ToChar('A' + modulo) + columnName;
            dividend = (dividend - modulo) / 26;
        }

        return columnName;
    }
}

public sealed partial class CatalogImportPreviewRowViewModel : ObservableObject
{
    private readonly Action<CatalogImportPreviewRowViewModel> _onEdited;
    private bool _isSwapping;

    [ObservableProperty]
    private bool _isIncluded = true;

    [ObservableProperty]
    private string _barcodeText;

    [ObservableProperty]
    private string _nameText;

    [ObservableProperty]
    private string _purchasePriceText;

    [ObservableProperty]
    private string _salePriceText;

    [ObservableProperty]
    private string _stockText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsValidRow))]
    [NotifyPropertyChangedFor(nameof(IsWarningRow))]
    [NotifyPropertyChangedFor(nameof(IsErrorRow))]
    private ImportRowSeverity _severity;

    [ObservableProperty]
    private string _statusMessage = "Listo";

    [ObservableProperty]
    private bool _canSwapBarcodeAndName;

    [ObservableProperty]
    private bool _isSkippedAsExisting;

    public CatalogImportPreviewRowViewModel(
        int sourceRowNumber,
        string? barcode,
        string name,
        string? supplierName,
        string? categoryName,
        string? locationReference,
        string purchasePriceText,
        string salePriceText,
        string stockText,
        string minStockText,
        string? unitNameOrSymbol,
        string? description,
        Action<CatalogImportPreviewRowViewModel> onEdited,
        string taxRateText = "",
        string wholesaleMinQtyText = "",
        string wholesalePriceText = "")
    {
        SourceRowNumber = sourceRowNumber;
        _barcodeText = barcode ?? string.Empty;
        _nameText = name;
        SupplierName = supplierName?.Trim() ?? string.Empty;
        CategoryName = categoryName?.Trim() ?? string.Empty;
        NormalizedSupplierKey = CatalogImportAnalyzer.NormalizeKey(SupplierName);
        NormalizedCategoryKey = CatalogImportAnalyzer.NormalizeKey(CategoryName);
        LocationReference = string.IsNullOrWhiteSpace(locationReference) ? null : locationReference.Trim();
        _purchasePriceText = purchasePriceText;
        _salePriceText = salePriceText;
        _stockText = stockText;
        MinStockText = minStockText;
        UnitNameOrSymbol = string.IsNullOrWhiteSpace(unitNameOrSymbol) ? null : unitNameOrSymbol.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        TaxRateText = taxRateText;
        WholesaleMinQtyText = wholesaleMinQtyText;
        WholesalePriceText = wholesalePriceText;
        _onEdited = onEdited;
    }

    public int SourceRowNumber { get; }

    public string SupplierName { get; }

    public string CategoryName { get; }

    internal string NormalizedSupplierKey { get; }

    internal string NormalizedCategoryKey { get; }

    public string? LocationReference { get; }

    public string MinStockText { get; }

    public string? UnitNameOrSymbol { get; }

    public string? Description { get; }

    public string TaxRateText { get; }

    public string WholesaleMinQtyText { get; }

    public string WholesalePriceText { get; }

    public string SupplierDisplay => string.IsNullOrWhiteSpace(SupplierName) ? "Sin proveedor" : SupplierName;

    public string RowNumberDisplay => $"#{SourceRowNumber}";

    public bool IsValidRow => Severity == ImportRowSeverity.Valid && !IsSkippedAsExisting;

    public bool IsWarningRow => Severity == ImportRowSeverity.Warning || IsSkippedAsExisting;

    public bool IsErrorRow => Severity == ImportRowSeverity.Error;

    public bool HasIssue => Severity != ImportRowSeverity.Valid || IsSkippedAsExisting;

    public ImportProductRowInput? BuiltInput { get; private set; }

    [RelayCommand]
    private void SwapBarcodeAndName()
    {
        _isSwapping = true;
        try
        {
            (BarcodeText, NameText) = (NameText, BarcodeText);
        }
        finally
        {
            _isSwapping = false;
        }

        _onEdited(this);
    }

    partial void OnIsIncludedChanged(bool value) => NotifyEdited();
    partial void OnBarcodeTextChanged(string value) => NotifyEdited();
    partial void OnNameTextChanged(string value) => NotifyEdited();
    partial void OnPurchasePriceTextChanged(string value) => NotifyEdited();
    partial void OnSalePriceTextChanged(string value) => NotifyEdited();
    partial void OnStockTextChanged(string value) => NotifyEdited();

    private void NotifyEdited()
    {
        if (!_isSwapping)
        {
            _onEdited(this);
        }
    }

    public void Revalidate(
        DuplicateBarcodeMode duplicateMode,
        bool clampNegativeStockToZero,
        bool isDuplicateBarcodeInFile,
        CatalogImportLookupSnapshot existingSnapshot)
    {
        var errors = new List<string>();
        var warnings = new List<string>();

        var cleanName = NameText?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(cleanName))
        {
            errors.Add("Nombre obligatorio");
        }
        else if (cleanName.Length > 200)
        {
            errors.Add("Nombre > 200 caracteres");
        }

        var normalizedBarcode = CatalogImportAnalyzer.NormalizeBarcode(BarcodeText);
        if (normalizedBarcode is not null && normalizedBarcode.Length > 80)
        {
            errors.Add("Código > 80 caracteres");
        }

        CanSwapBarcodeAndName = CatalogImportAnalyzer.LooksLikeSwappedBarcodeAndName(normalizedBarcode, cleanName);
        if (CanSwapBarcodeAndName)
        {
            warnings.Add("¿Código y nombre invertidos? Usa ⇄");
        }

        if (CatalogImportAnalyzer.HasUnusualBarcodeSymbols(normalizedBarcode))
        {
            warnings.Add("Código con símbolos inusuales");
        }

        if (isDuplicateBarcodeInFile)
        {
            errors.Add("Código repetido en el archivo");
        }

        decimal? parsedPurchase = null;
        if (!string.IsNullOrWhiteSpace(PurchasePriceText))
        {
            if (!CatalogImportAnalyzer.TryParseDecimalCell(PurchasePriceText, out var p))
            {
                errors.Add("P. Compra inválido");
            }
            else if (p < 0m)
            {
                errors.Add("P. Compra negativo");
            }
            else
            {
                parsedPurchase = Math.Round(p, 2, MidpointRounding.AwayFromZero);
            }
        }

        ExistingProductBarcodeInfo? existingInfo = null;
        var isExistingInSnapshot = normalizedBarcode is not null &&
                                   existingSnapshot.ActiveBarcodes.TryGetValue(normalizedBarcode, out existingInfo);
        var isUpdatingExisting = isExistingInSnapshot && duplicateMode == DuplicateBarcodeMode.UpdateExisting;

        decimal? parsedSale = null;
        if (string.IsNullOrWhiteSpace(SalePriceText))
        {
            if (!isUpdatingExisting)
            {
                parsedSale = 0m;
                warnings.Add("P. Venta vacío → $0.00");
            }
        }
        else if (!CatalogImportAnalyzer.TryParseDecimalCell(SalePriceText, out var s))
        {
            errors.Add("P. Venta inválido");
        }
        else if (s < 0m)
        {
            errors.Add("P. Venta negativo");
        }
        else
        {
            parsedSale = Math.Round(s, 2, MidpointRounding.AwayFromZero);
        }

        decimal? parsedStock = null;
        if (!string.IsNullOrWhiteSpace(StockText))
        {
            if (!CatalogImportAnalyzer.TryParseDecimalCell(StockText, out var st))
            {
                errors.Add("Existencias inválidas");
            }
            else if (st < 0m)
            {
                if (clampNegativeStockToZero)
                {
                    parsedStock = 0m;
                    warnings.Add($"Stock {st.ToString("0.####", CultureInfo.InvariantCulture)} → 0");
                }
                else
                {
                    parsedStock = Math.Round(st, 4, MidpointRounding.AwayFromZero);
                    warnings.Add("Stock negativo");
                }
            }
            else
            {
                parsedStock = Math.Round(st, 4, MidpointRounding.AwayFromZero);
            }
        }

        decimal? parsedMinStock = null;
        if (!string.IsNullOrWhiteSpace(MinStockText))
        {
            if (!CatalogImportAnalyzer.TryParseDecimalCell(MinStockText, out var ms))
            {
                errors.Add("Stock mín. inválido");
            }
            else if (ms < 0m)
            {
                parsedMinStock = 0m;
                warnings.Add("Stock mín. negativo → 0");
            }
            else
            {
                parsedMinStock = Math.Round(ms, 4, MidpointRounding.AwayFromZero);
            }
        }

        decimal? parsedTaxRate = null;
        if (!string.IsNullOrWhiteSpace(TaxRateText))
        {
            if (!CatalogImportAnalyzer.TryParseDecimalCell(TaxRateText, out var tax) || tax < 0m || tax > 100m)
            {
                errors.Add("IVA % inválido (0–100)");
            }
            else
            {
                parsedTaxRate = Math.Round(tax, 2, MidpointRounding.AwayFromZero);
            }
        }

        decimal? parsedWholesaleMinQty = null;
        decimal? parsedWholesalePrice = null;
        var hasWholesaleQtyText = !string.IsNullOrWhiteSpace(WholesaleMinQtyText);
        var hasWholesalePriceText = !string.IsNullOrWhiteSpace(WholesalePriceText);
        if (hasWholesaleQtyText != hasWholesalePriceText)
        {
            errors.Add("Mayoreo requiere cantidad mínima y precio");
        }
        else if (hasWholesaleQtyText && hasWholesalePriceText)
        {
            if (!CatalogImportAnalyzer.TryParseDecimalCell(WholesaleMinQtyText, out var wQty) || wQty <= 0m)
            {
                errors.Add("Mayoreo mín. inválido (> 0)");
            }
            else
            {
                parsedWholesaleMinQty = Math.Round(wQty, 4, MidpointRounding.AwayFromZero);
            }

            if (!CatalogImportAnalyzer.TryParseDecimalCell(WholesalePriceText, out var wPrice) || wPrice < 0m)
            {
                errors.Add("Precio mayoreo inválido");
            }
            else
            {
                parsedWholesalePrice = Math.Round(wPrice, 2, MidpointRounding.AwayFromZero);
            }
        }

        var skippedAsExisting = false;
        if (errors.Count == 0 && isExistingInSnapshot && existingInfo is not null)
        {
            if (duplicateMode == DuplicateBarcodeMode.SkipExisting)
            {
                skippedAsExisting = true;
                warnings.Add($"Ya existe ({existingInfo.Name}) · se omitirá");
            }
            else
            {
                warnings.Add($"Actualizará a \"{existingInfo.Name}\"");
            }
        }

        IsSkippedAsExisting = skippedAsExisting;

        if (errors.Count > 0)
        {
            Severity = ImportRowSeverity.Error;
            StatusMessage = string.Join(" · ", errors);
            BuiltInput = null;
        }
        else
        {
            BuiltInput = skippedAsExisting
                ? null
                : new ImportProductRowInput(
                    SourceRowNumber: SourceRowNumber,
                    Name: cleanName,
                    Barcode: normalizedBarcode,
                    SupplierName: SupplierName,
                    CategoryName: CategoryName,
                    LocationReference: LocationReference,
                    PurchasePrice: parsedPurchase,
                    SalePrice: parsedSale,
                    CurrentStock: parsedStock,
                    MinStock: parsedMinStock,
                    UnitNameOrSymbol: UnitNameOrSymbol,
                    Description: Description,
                    TaxRate: parsedTaxRate,
                    WholesaleMinQuantity: parsedWholesaleMinQty,
                    WholesalePrice: parsedWholesalePrice);

            if (warnings.Count > 0)
            {
                Severity = ImportRowSeverity.Warning;
                StatusMessage = string.Join(" · ", warnings);
            }
            else
            {
                Severity = ImportRowSeverity.Valid;
                StatusMessage = "Listo";
            }
        }

        OnPropertyChanged(nameof(HasIssue));
        OnPropertyChanged(nameof(IsValidRow));
        OnPropertyChanged(nameof(IsWarningRow));
        OnPropertyChanged(nameof(IsErrorRow));
    }
}

public sealed partial class CatalogImportViewModel : PageViewModelBase
{
    private readonly record struct RowContribution(
        bool IsError,
        bool IsSkippedExisting,
        bool IsReady,
        bool IsWarning);

    private readonly ITabularFileReader _fileReader;
    private readonly ICatalogFilePickerService _filePicker;
    private readonly ImportProductsHandler _importHandler;
    private readonly ExportProductsHandler _exportHandler;
    private readonly GetInventoryLookupsHandler _lookupsHandler;
    private readonly IToastService _toast;

    private TabularWorkbookData? _workbook;
    private CatalogImportLookupSnapshot _existingSnapshot = new(
        new Dictionary<string, ExistingProductBarcodeInfo>(StringComparer.OrdinalIgnoreCase),
        new HashSet<string>(StringComparer.Ordinal),
        new HashSet<string>(StringComparer.Ordinal));
    private List<CatalogImportPreviewRowViewModel> _allPreviewRows = [];
    private List<CatalogImportPreviewRowViewModel> _filteredPreviewRows = [];
    private Dictionary<CatalogImportPreviewRowViewModel, string?> _trackedRowBarcodes = [];
    private Dictionary<string, HashSet<CatalogImportPreviewRowViewModel>> _includedBarcodeHolders = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<CatalogImportPreviewRowViewModel, RowContribution> _rowContributions = [];
    private Dictionary<string, int> _newSupplierRefCounts = new(StringComparer.Ordinal);
    private Dictionary<string, int> _newCategoryRefCounts = new(StringComparer.Ordinal);
    private bool _suppressPreviewReeval;
    private bool _suppressExportCountRefresh;
    private int _exportCountVersion;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStep1))]
    [NotifyPropertyChangedFor(nameof(IsStep2))]
    [NotifyPropertyChangedFor(nameof(IsStep3))]
    [NotifyPropertyChangedFor(nameof(IsStep4))]
    private int _currentStep = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFileLoaded))]
    private string _fileName = string.Empty;

    [ObservableProperty]
    private SheetSelectionOption? _selectedSheet;

    [ObservableProperty]
    private int _headerRowNumber = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMultipleSheets))]
    private int _sheetsCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStepError))]
    private string? _stepError;

    [ObservableProperty]
    private DuplicateBarcodeModeOption _selectedDuplicateMode;

    [ObservableProperty]
    private CatalogImportSortOrderOption _selectedSortOrder;

    [ObservableProperty]
    private bool _clampNegativeStockToZero = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAllFilterActive))]
    [NotifyPropertyChangedFor(nameof(IsIssuesFilterActive))]
    [NotifyPropertyChangedFor(nameof(IsErrorsFilterActive))]
    private string _activeFilterMode = "all";

    [ObservableProperty]
    private bool _showOnlyIssues;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanImport))]
    [NotifyPropertyChangedFor(nameof(CanExportCatalog))]
    private bool _isBusy;

    [ObservableProperty]
    private string _progressStage = string.Empty;

    [ObservableProperty]
    private string _progressDetail = string.Empty;

    [ObservableProperty]
    private double _progressValue;

    [ObservableProperty]
    private bool _isProgressIndeterminate;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPreviewEmpty))]
    private IReadOnlyList<CatalogImportPreviewRowViewModel> _visiblePreviewRows = [];

    [ObservableProperty]
    private int _readyToImportCount;

    [ObservableProperty]
    private int _warningsCount;

    [ObservableProperty]
    private int _errorsCount;

    [ObservableProperty]
    private int _existingSkippedCount;

    [ObservableProperty]
    private string _newLookupsHint = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNewLookupsHint))]
    private bool _hasNewLookups;

    [ObservableProperty]
    private string _importButtonText = "Importar productos";

    [ObservableProperty]
    private ImportProductsSummaryDto? _finalSummary;

    [ObservableProperty]
    private int _finalTotalSkippedCount;

    [ObservableProperty]
    private CatalogExportFormatOption _selectedExportFormat;

    [ObservableProperty]
    private LookupItemDto? _selectedExportSupplier;

    [ObservableProperty]
    private LookupItemDto? _selectedExportCategory;

    [ObservableProperty]
    private bool _exportLowStockOnly;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanExportCatalog))]
    [NotifyPropertyChangedFor(nameof(ExportCountSummaryText))]
    [NotifyPropertyChangedFor(nameof(HasNoExportMatches))]
    private int _exportMatchingCount;

    public CatalogImportViewModel(
        ITabularFileReader fileReader,
        ICatalogFilePickerService filePicker,
        ImportProductsHandler importHandler,
        ExportProductsHandler exportHandler,
        GetInventoryLookupsHandler lookupsHandler,
        IToastService toast)
    {
        _fileReader = fileReader;
        _filePicker = filePicker;
        _importHandler = importHandler;
        _exportHandler = exportHandler;
        _lookupsHandler = lookupsHandler;
        _toast = toast;

        ExportFormatOptions =
        [
            new(TabularExportFormat.Xlsx, "Excel (.xlsx)"),
            new(TabularExportFormat.Csv, "CSV (.csv)"),
        ];
        _selectedExportFormat = ExportFormatOptions[0];

        var allSuppliers = new LookupItemDto(Guid.Empty, "Todos los proveedores");
        ExportSupplierOptions.Add(allSuppliers);
        _selectedExportSupplier = allSuppliers;

        var allCategories = new LookupItemDto(Guid.Empty, "Todas las categorías");
        ExportCategoryOptions.Add(allCategories);
        _selectedExportCategory = allCategories;

        FieldOptions =
        [
            new(CatalogImportField.Ignore, "Ignorar columna"),
            new(CatalogImportField.Name, "Nombre *"),
            new(CatalogImportField.Barcode, "Código de barras"),
            new(CatalogImportField.Supplier, "Proveedor"),
            new(CatalogImportField.Category, "Categoría"),
            new(CatalogImportField.LocationReference, "Ubicación / Referencia"),
            new(CatalogImportField.PurchasePrice, "Precio compra"),
            new(CatalogImportField.SalePrice, "Precio venta"),
            new(CatalogImportField.CurrentStock, "Existencias"),
            new(CatalogImportField.MinStock, "Existencias mínimas"),
            new(CatalogImportField.UnitOfMeasure, "Unidad de medida"),
            new(CatalogImportField.Description, "Descripción"),
            new(CatalogImportField.TaxRate, "IVA (%)"),
            new(CatalogImportField.WholesaleMinQuantity, "Mayoreo mínimo"),
            new(CatalogImportField.WholesalePrice, "Precio mayoreo"),
        ];

        DuplicateModeOptions =
        [
            new(DuplicateBarcodeMode.SkipExisting, "Omitir existentes (solo nuevos)"),
            new(DuplicateBarcodeMode.UpdateExisting, "Actualizar existentes por código"),
        ];
        _selectedDuplicateMode = DuplicateModeOptions[0];

        SortOrderOptions =
        [
            new(CatalogImportSortOrder.SeverityFirst, "Ordenar: Errores → Advertencias → Listos"),
            new(CatalogImportSortOrder.OriginalRowOrder, "Ordenar: Orden original del archivo"),
        ];
        _selectedSortOrder = SortOrderOptions[0];
        Pagination = new PaginationStateViewModel(ApplyCurrentPageSlice, defaultPageSize: 25);
    }

    public PaginationStateViewModel Pagination { get; }

    public event EventHandler<bool>? BackRequested;

    public override string ModuleKey => "catalog-import";

    public override string Title => "Importar / Exportar catálogo";

    public override string Subtitle => "Carga o exporta tu catálogo de productos en formato Excel (.xlsx) o CSV.";

    public override string IconData => AppIcons.Upload;

    public IReadOnlyList<CatalogExportFormatOption> ExportFormatOptions { get; }

    public ObservableCollection<LookupItemDto> ExportSupplierOptions { get; } = [];

    public ObservableCollection<LookupItemDto> ExportCategoryOptions { get; } = [];

    public IReadOnlyList<CatalogImportFieldOption> FieldOptions { get; }

    public IReadOnlyList<DuplicateBarcodeModeOption> DuplicateModeOptions { get; }

    public IReadOnlyList<CatalogImportSortOrderOption> SortOrderOptions { get; }

    public ObservableCollection<SheetSelectionOption> SheetOptions { get; } = [];

    public ObservableCollection<SampleFileLineViewModel> SampleFileLines { get; } = [];

    public ObservableCollection<CatalogImportColumnMappingViewModel> ColumnMappings { get; } = [];

    public bool IsStep1 => CurrentStep == 1;
    public bool IsStep2 => CurrentStep == 2;
    public bool IsStep3 => CurrentStep == 3;
    public bool IsStep4 => CurrentStep == 4;

    public bool HasFileLoaded => !string.IsNullOrWhiteSpace(FileName);
    public bool HasMultipleSheets => SheetsCount > 1;
    public bool HasStepError => !string.IsNullOrWhiteSpace(StepError);
    public bool HasNewLookupsHint => HasNewLookups && !string.IsNullOrWhiteSpace(NewLookupsHint);
    public bool CanImport => !IsBusy && ReadyToImportCount > 0;
    public bool CanExportCatalog => !IsBusy && ExportMatchingCount > 0;
    public bool HasNoExportMatches => ExportMatchingCount == 0;
    public string ExportCountSummaryText => ExportMatchingCount switch
    {
        0 => "Ningún producto coincide con el filtro actual",
        1 => "1 producto listo para exportar",
        _ => $"{ExportMatchingCount:N0} productos listos para exportar",
    };
    public bool IsPreviewEmpty => VisiblePreviewRows.Count == 0;
    public bool IsAllFilterActive => ActiveFilterMode == "all";
    public bool IsIssuesFilterActive => ActiveFilterMode == "issues";
    public bool IsErrorsFilterActive => ActiveFilterMode == "errors";

    public void Reset()
    {
        ClearPreviewState();
        _workbook = null;
        CurrentStep = 1;
        FileName = string.Empty;
        HeaderRowNumber = 1;
        SheetsCount = 0;
        StepError = null;
        ActiveFilterMode = "all";
        ShowOnlyIssues = false;
        ClampNegativeStockToZero = true;
        SelectedDuplicateMode = DuplicateModeOptions[0];
        SelectedSortOrder = SortOrderOptions[0];

        _suppressExportCountRefresh = true;
        try
        {
            SelectedExportFormat = ExportFormatOptions[0];
            SelectedExportSupplier = ExportSupplierOptions.FirstOrDefault();
            SelectedExportCategory = ExportCategoryOptions.FirstOrDefault();
            ExportLowStockOnly = false;
        }
        finally
        {
            _suppressExportCountRefresh = false;
        }

        FinalSummary = null;
        ResetProgress();
        SheetOptions.Clear();
        SampleFileLines.Clear();
        ColumnMappings.Clear();
        _ = LoadExportLookupsAsync();
    }

    public async Task LoadExportLookupsAsync()
    {
        try
        {
            var lookups = await _lookupsHandler.HandleAsync();
            var previousSupplierId = SelectedExportSupplier?.Id ?? Guid.Empty;
            var previousCategoryId = SelectedExportCategory?.Id ?? Guid.Empty;

            _suppressExportCountRefresh = true;
            try
            {
                ExportSupplierOptions.Clear();
                var allSuppliers = new LookupItemDto(Guid.Empty, "Todos los proveedores");
                ExportSupplierOptions.Add(allSuppliers);
                foreach (var supplier in lookups.Suppliers)
                {
                    ExportSupplierOptions.Add(supplier);
                }

                SelectedExportSupplier = ExportSupplierOptions.FirstOrDefault(s => s.Id == previousSupplierId) ?? allSuppliers;

                ExportCategoryOptions.Clear();
                var allCategories = new LookupItemDto(Guid.Empty, "Todas las categorías");
                ExportCategoryOptions.Add(allCategories);
                foreach (var category in lookups.Categories)
                {
                    ExportCategoryOptions.Add(category);
                }

                SelectedExportCategory = ExportCategoryOptions.FirstOrDefault(c => c.Id == previousCategoryId) ?? allCategories;
            }
            finally
            {
                _suppressExportCountRefresh = false;
            }

            await RefreshExportMatchingCountAsync();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or OperationCanceledException)
        {
            // Keep default filter options if lookup loading fails
        }
    }

    public async Task RefreshExportMatchingCountAsync()
    {
        var version = ++_exportCountVersion;
        try
        {
            var supplierId = SelectedExportSupplier is { Id: var sid } && sid != Guid.Empty ? sid : (Guid?)null;
            var categoryId = SelectedExportCategory is { Id: var cid } && cid != Guid.Empty ? cid : (Guid?)null;
            var count = await _exportHandler.CountMatchingAsync(new ExportProductsFilter(
                SupplierId: supplierId,
                CategoryId: categoryId,
                LowStockOnly: ExportLowStockOnly));

            if (version == _exportCountVersion)
            {
                ExportMatchingCount = count;
            }
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or OperationCanceledException)
        {
            if (version == _exportCountVersion)
            {
                ExportMatchingCount = 0;
            }
        }
    }

    partial void OnSelectedExportSupplierChanged(LookupItemDto? value)
    {
        if (!_suppressExportCountRefresh)
        {
            _ = RefreshExportMatchingCountAsync();
        }
    }

    partial void OnSelectedExportCategoryChanged(LookupItemDto? value)
    {
        if (!_suppressExportCountRefresh)
        {
            _ = RefreshExportMatchingCountAsync();
        }
    }

    partial void OnExportLowStockOnlyChanged(bool value)
    {
        if (!_suppressExportCountRefresh)
        {
            _ = RefreshExportMatchingCountAsync();
        }
    }

    partial void OnSelectedSheetChanged(SheetSelectionOption? value)
    {
        if (value is null || _workbook is null)
        {
            return;
        }

        var sheet = _workbook.Sheets[value.Index];
        HeaderRowNumber = CatalogImportAnalyzer.DetectHeaderRowIndex(sheet.Rows) + 1;
        RefreshSampleLines();
    }

    partial void OnHeaderRowNumberChanged(int value) => RefreshSampleLines();

    partial void OnSelectedDuplicateModeChanged(DuplicateBarcodeModeOption value)
    {
        if (CurrentStep == 3 && !_suppressPreviewReeval)
        {
            RevalidatePreviewBatch();
        }
    }

    partial void OnClampNegativeStockToZeroChanged(bool value)
    {
        if (CurrentStep == 3 && !_suppressPreviewReeval)
        {
            RevalidatePreviewBatch();
        }
    }

    partial void OnSelectedSortOrderChanged(CatalogImportSortOrderOption value)
    {
        if (CurrentStep == 3 && !_suppressPreviewReeval)
        {
            ApplyPreviewFilter();
        }
    }

    partial void OnShowOnlyIssuesChanged(bool value)
    {
        if (!_suppressPreviewReeval)
        {
            ActiveFilterMode = value ? "issues" : "all";
            ApplyPreviewFilter();
        }
    }

    [RelayCommand]
    private void GoBack() => BackRequested?.Invoke(this, false);

    [RelayCommand]
    private void FinishAndReturn() => BackRequested?.Invoke(this, true);

    [RelayCommand]
    private async Task PickFileAsync()
    {
        var path = await _filePicker.PickCatalogFileAsync();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        await LoadFromFilePathAsync(path);
    }

    [RelayCommand]
    private async Task DownloadTemplateAsync()
    {
        if (IsBusy)
        {
            return;
        }

        StepError = null;
        var filePath = await _filePicker.PickCatalogExportFileAsync(
            "plantilla-catalogo-dinarypos",
            TabularExportFormat.Xlsx);
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return;
        }

        IsBusy = true;
        ApplyProgress(new CatalogImportProgress("Generando plantilla...", 0, 0, IsIndeterminate: true));
        ProgressDetail = Path.GetFileName(filePath);
        try
        {
            var result = await _exportHandler.ExportTemplateAsync(filePath);
            if (result.IsFailure)
            {
                StepError = result.Error.Message;
                return;
            }

            _toast.ShowSuccess($"Plantilla descargada · {Path.GetFileName(filePath)}");
        }
        finally
        {
            ResetProgress();
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ExportCatalogAsync()
    {
        if (IsBusy)
        {
            return;
        }

        StepError = null;
        var format = SelectedExportFormat.Format;
        var suggestedName = $"catalogo-productos-{DateTime.Now:yyyy-MM-dd}";
        var filePath = await _filePicker.PickCatalogExportFileAsync(suggestedName, format);
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return;
        }

        var supplierId = SelectedExportSupplier is { Id: var id } && id != Guid.Empty
            ? id
            : (Guid?)null;
        var categoryId = SelectedExportCategory is { Id: var cid } && cid != Guid.Empty
            ? cid
            : (Guid?)null;

        IsBusy = true;
        ApplyProgress(new CatalogImportProgress("Exportando catálogo...", 0, 0, IsIndeterminate: true));
        ProgressDetail = Path.GetFileName(filePath);
        try
        {
            var result = await _exportHandler.HandleAsync(new ExportProductsRequest(
                FilePath: filePath,
                Format: format,
                SupplierId: supplierId,
                LowStockOnly: ExportLowStockOnly,
                CategoryId: categoryId));

            if (result.IsFailure)
            {
                StepError = result.Error.Message;
                return;
            }

            var exported = result.Value;
            var label = exported.ExportedCount == 1
                ? "1 producto"
                : $"{exported.ExportedCount:N0} productos";
            _toast.ShowSuccess($"Catálogo exportado ({label}) · {exported.FileName}");
        }
        finally
        {
            ResetProgress();
            IsBusy = false;
        }
    }

    public async Task LoadFromFilePathAsync(string filePath)
    {
        IsBusy = true;
        StepError = null;
        ApplyProgress(new CatalogImportProgress("Abriendo archivo...", 0, 0, IsIndeterminate: true));
        try
        {
            var progress = CreateUiProgress();
            var result = await _fileReader.ReadFileAsync(filePath, progress);
            if (result.IsFailure)
            {
                StepError = result.Error.Message;
                return;
            }

            _workbook = result.Value;
            FileName = _workbook.FileName;
            SheetsCount = _workbook.Sheets.Count;

            SheetOptions.Clear();
            for (var i = 0; i < _workbook.Sheets.Count; i++)
            {
                SheetOptions.Add(new SheetSelectionOption(i, _workbook.Sheets[i].Name));
            }

            SelectedSheet = SheetOptions.FirstOrDefault();
            if (SelectedSheet is not null)
            {
                var sheet = _workbook.Sheets[SelectedSheet.Index];
                HeaderRowNumber = CatalogImportAnalyzer.DetectHeaderRowIndex(sheet.Rows) + 1;
                RefreshSampleLines();
            }
        }
        finally
        {
            ResetProgress();
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void ContinueToMapping()
    {
        StepError = null;
        var sheet = GetActiveSheet();
        if (sheet is null || sheet.Rows.Count == 0)
        {
            StepError = "Selecciona un archivo con datos antes de continuar.";
            return;
        }

        var headerIndex = Math.Clamp(HeaderRowNumber - 1, 0, sheet.Rows.Count - 1);
        HeaderRowNumber = headerIndex + 1;

        var headerRow = sheet.Rows[headerIndex];
        var maxCols = Math.Max(
            headerRow.Count,
            sheet.Rows.Skip(headerIndex + 1).Take(5).Select(r => r.Count).DefaultIfEmpty(0).Max());

        if (maxCols == 0)
        {
            StepError = "No se detectaron columnas en la fila de encabezados seleccionada.";
            return;
        }

        var usedFields = new HashSet<CatalogImportField>();
        ColumnMappings.Clear();

        for (var c = 0; c < maxCols; c++)
        {
            var headerText = c < headerRow.Count ? headerRow[c] : string.Empty;
            var samples = sheet.Rows
                .Skip(headerIndex + 1)
                .Select(r => c < r.Count ? r[c].Trim() : string.Empty)
                .Where(v => !string.IsNullOrEmpty(v))
                .Take(3)
                .ToList();

            var suggestedField = CatalogImportAnalyzer.SuggestFieldForHeader(headerText);
            if (suggestedField != CatalogImportField.Ignore && !usedFields.Add(suggestedField))
            {
                suggestedField = CatalogImportField.Ignore;
            }

            var option = FieldOptions.First(o => o.Field == suggestedField);
            ColumnMappings.Add(new CatalogImportColumnMappingViewModel(
                c,
                headerText,
                string.Join("  |  ", samples),
                option,
                () => StepError = null));
        }

        CurrentStep = 2;
    }

    [RelayCommand]
    private void BackToStep1()
    {
        StepError = null;
        CurrentStep = 1;
    }

    [RelayCommand]
    private void BackToStep2()
    {
        StepError = null;
        CurrentStep = 2;
    }

    [RelayCommand]
    private async Task BuildPreviewAsync()
    {
        StepError = null;
        var sheet = GetActiveSheet();
        if (sheet is null)
        {
            return;
        }

        var mappedByField = new Dictionary<CatalogImportField, int>();
        foreach (var col in ColumnMappings)
        {
            if (col.SelectedField.Field == CatalogImportField.Ignore)
            {
                continue;
            }

            if (!mappedByField.TryAdd(col.SelectedField.Field, col.ColumnIndex))
            {
                StepError = $"El campo \"{col.SelectedField.Label}\" está asignado a más de una columna. Déjalo en una sola.";
                return;
            }
        }

        if (!mappedByField.ContainsKey(CatalogImportField.Name))
        {
            StepError = "Debes mapear al menos una columna al campo obligatorio \"Nombre *\".";
            return;
        }

        var headerIndex = Math.Clamp(HeaderRowNumber - 1, 0, sheet.Rows.Count - 1);
        var duplicateMode = SelectedDuplicateMode.Mode;
        var clampNegativeStock = ClampNegativeStockToZero;
        var progress = CreateUiProgress();

        IsBusy = true;
        ApplyProgress(new CatalogImportProgress("Consultando catálogo actual...", 0, 0, IsIndeterminate: true));

        try
        {
            var prepared = await Task.Run(async () =>
            {
                var snapshot = await _importHandler.GetExistingSnapshotAsync();

                var totalCandidateRows = Math.Max(0, sheet.Rows.Count - headerIndex - 1);
                progress.Report(new CatalogImportProgress(
                    $"Analizando filas (0 / {totalCandidateRows:N0})...",
                    0,
                    totalCandidateRows));

                var builtRows = new List<CatalogImportPreviewRowViewModel>(totalCandidateRows);
                var trackedBarcodes = new Dictionary<CatalogImportPreviewRowViewModel, string?>(totalCandidateRows);
                var barcodeHolders = new Dictionary<string, HashSet<CatalogImportPreviewRowViewModel>>(StringComparer.OrdinalIgnoreCase);

                for (var r = headerIndex + 1; r < sheet.Rows.Count; r++)
                {
                    var cells = sheet.Rows[r];
                    if (!cells.Any(c => !string.IsNullOrWhiteSpace(c)))
                    {
                        continue;
                    }

                    string GetCell(CatalogImportField field) =>
                        mappedByField.TryGetValue(field, out var idx) && idx < cells.Count
                            ? cells[idx].Trim()
                            : string.Empty;

                    var previewRow = new CatalogImportPreviewRowViewModel(
                        sourceRowNumber: r + 1,
                        barcode: GetCell(CatalogImportField.Barcode),
                        name: GetCell(CatalogImportField.Name),
                        supplierName: GetCell(CatalogImportField.Supplier),
                        categoryName: GetCell(CatalogImportField.Category),
                        locationReference: GetCell(CatalogImportField.LocationReference),
                        purchasePriceText: GetCell(CatalogImportField.PurchasePrice),
                        salePriceText: GetCell(CatalogImportField.SalePrice),
                        stockText: GetCell(CatalogImportField.CurrentStock),
                        minStockText: GetCell(CatalogImportField.MinStock),
                        unitNameOrSymbol: GetCell(CatalogImportField.UnitOfMeasure),
                        description: GetCell(CatalogImportField.Description),
                        onEdited: OnPreviewRowEdited,
                        taxRateText: GetCell(CatalogImportField.TaxRate),
                        wholesaleMinQtyText: GetCell(CatalogImportField.WholesaleMinQuantity),
                        wholesalePriceText: GetCell(CatalogImportField.WholesalePrice));

                    builtRows.Add(previewRow);

                    var normalizedCode = CatalogImportAnalyzer.NormalizeBarcode(previewRow.BarcodeText);
                    trackedBarcodes[previewRow] = normalizedCode;
                    if (normalizedCode is not null)
                    {
                        if (!barcodeHolders.TryGetValue(normalizedCode, out var set))
                        {
                            set = [];
                            barcodeHolders[normalizedCode] = set;
                        }

                        set.Add(previewRow);
                    }

                    var processed = r - headerIndex;
                    if (processed % 250 == 0)
                    {
                        progress.Report(new CatalogImportProgress(
                            $"Analizando filas ({processed:N0} / {totalCandidateRows:N0})...",
                            processed,
                            totalCandidateRows));
                    }
                }

                var contributions = new Dictionary<CatalogImportPreviewRowViewModel, RowContribution>(builtRows.Count);
                var supplierCounts = new Dictionary<string, int>(StringComparer.Ordinal);
                var categoryCounts = new Dictionary<string, int>(StringComparer.Ordinal);
                var ready = 0;
                var warnings = 0;
                var errors = 0;
                var existingSkipped = 0;

                for (var i = 0; i < builtRows.Count; i++)
                {
                    var row = builtRows[i];
                    var isDupInFile = trackedBarcodes.TryGetValue(row, out var code) &&
                                      code is not null &&
                                      barcodeHolders.TryGetValue(code, out var holders) &&
                                      holders.Count > 1;

                    row.Revalidate(duplicateMode, clampNegativeStock, isDupInFile, snapshot);

                    var contrib = ComputeContribution(row);
                    contributions[row] = contrib;
                    if (contrib.IsError)
                    {
                        errors++;
                    }
                    else if (contrib.IsSkippedExisting)
                    {
                        existingSkipped++;
                    }
                    else if (contrib.IsReady)
                    {
                        ready++;
                        if (contrib.IsWarning)
                        {
                            warnings++;
                        }

                        IncrementNewLookupCounts(row, snapshot, supplierCounts, categoryCounts);
                    }

                    if ((i + 1) % 250 == 0 || i + 1 == builtRows.Count)
                    {
                        progress.Report(new CatalogImportProgress(
                            $"Validando reglas ({i + 1:N0} / {builtRows.Count:N0})...",
                            i + 1,
                            Math.Max(1, builtRows.Count)));
                    }
                }

                return (
                    snapshot,
                    builtRows,
                    trackedBarcodes,
                    barcodeHolders,
                    contributions,
                    supplierCounts,
                    categoryCounts,
                    ready,
                    warnings,
                    errors,
                    existingSkipped);
            });

            if (prepared.builtRows.Count == 0)
            {
                StepError = "No hay filas de productos debajo de la fila de encabezados seleccionada.";
                return;
            }

            _existingSnapshot = prepared.snapshot;
            _allPreviewRows = prepared.builtRows;
            _trackedRowBarcodes = prepared.trackedBarcodes;
            _includedBarcodeHolders = prepared.barcodeHolders;
            _rowContributions = prepared.contributions;
            _newSupplierRefCounts = prepared.supplierCounts;
            _newCategoryRefCounts = prepared.categoryCounts;

            ReadyToImportCount = prepared.ready;
            WarningsCount = prepared.warnings;
            ErrorsCount = prepared.errors;
            ExistingSkippedCount = prepared.existingSkipped;
            UpdateLookupSummaryPresentation();

            _suppressPreviewReeval = true;
            try
            {
                ActiveFilterMode = "all";
                ShowOnlyIssues = false;
            }
            finally
            {
                _suppressPreviewReeval = false;
            }

            ApplyPreviewFilter();
            CurrentStep = 3;
        }
        finally
        {
            ResetProgress();
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void ToggleFilterIssues(string mode)
    {
        ActiveFilterMode = mode is "issues" or "errors" ? mode : "all";
        _suppressPreviewReeval = true;
        try
        {
            ShowOnlyIssues = ActiveFilterMode == "issues";
        }
        finally
        {
            _suppressPreviewReeval = false;
        }

        ApplyPreviewFilter();
    }

    [RelayCommand]
    private async Task ConfirmImportAsync()
    {
        if (IsBusy)
        {
            return;
        }

        var inputs = _allPreviewRows
            .Where(r => r.IsIncluded && !r.IsErrorRow && !r.IsSkippedAsExisting && r.BuiltInput is not null)
            .Select(r => r.BuiltInput!)
            .ToList();

        if (inputs.Count == 0)
        {
            _toast.ShowError("No hay filas válidas seleccionadas para importar.");
            return;
        }

        var excludedOrErrorInPreview = _allPreviewRows.Count(r => !r.IsIncluded || r.IsErrorRow);

        IsBusy = true;
        ApplyProgress(new CatalogImportProgress($"Importando {inputs.Count:N0} productos...", 0, inputs.Count, IsIndeterminate: true));
        try
        {
            var progress = CreateUiProgress();
            var result = await _importHandler.HandleAsync(
                new ImportProductsBatchRequest(
                    Mode: SelectedDuplicateMode.Mode,
                    ClampNegativeStockToZero: ClampNegativeStockToZero,
                    Rows: inputs),
                progress);

            if (result.IsFailure)
            {
                _toast.ShowError(result.Error.Message);
                return;
            }

            FinalSummary = result.Value;
            FinalTotalSkippedCount = result.Value.SkippedInvalidCount + excludedOrErrorInPreview;
            ClearPreviewState();
            _workbook = null;
            CurrentStep = 4;
            _toast.ShowSuccess($"Importación concluida: {result.Value.CreatedCount} creados, {result.Value.UpdatedCount} actualizados.");
        }
        finally
        {
            ResetProgress();
            IsBusy = false;
        }
    }

    private TabularSheetData? GetActiveSheet()
    {
        if (_workbook is null || SelectedSheet is null || SelectedSheet.Index >= _workbook.Sheets.Count)
        {
            return null;
        }

        return _workbook.Sheets[SelectedSheet.Index];
    }

    private void RefreshSampleLines()
    {
        SampleFileLines.Clear();
        var sheet = GetActiveSheet();
        if (sheet is null)
        {
            return;
        }

        var headerIdx = Math.Clamp(HeaderRowNumber - 1, 0, Math.Max(0, sheet.Rows.Count - 1));
        var limit = Math.Min(sheet.Rows.Count, 6);
        for (var i = 0; i < limit; i++)
        {
            var preview = string.Join("  |  ", sheet.Rows[i].Where(c => !string.IsNullOrWhiteSpace(c)).Take(8));
            SampleFileLines.Add(new SampleFileLineViewModel(i + 1, i == headerIdx, preview));
        }
    }

    private void OnPreviewRowEdited(CatalogImportPreviewRowViewModel editedRow)
    {
        if (_suppressPreviewReeval || CurrentStep != 3)
        {
            return;
        }

        var rowsToRevalidate = new HashSet<CatalogImportPreviewRowViewModel> { editedRow };

        _trackedRowBarcodes.TryGetValue(editedRow, out var oldBarcode);
        var newBarcode = editedRow.IsIncluded
            ? CatalogImportAnalyzer.NormalizeBarcode(editedRow.BarcodeText)
            : null;

        if (!string.Equals(oldBarcode, newBarcode, StringComparison.OrdinalIgnoreCase))
        {
            if (oldBarcode is not null && _includedBarcodeHolders.TryGetValue(oldBarcode, out var oldHolders))
            {
                oldHolders.Remove(editedRow);
                if (oldHolders.Count == 1)
                {
                    foreach (var remaining in oldHolders)
                    {
                        rowsToRevalidate.Add(remaining);
                    }
                }
                else if (oldHolders.Count == 0)
                {
                    _includedBarcodeHolders.Remove(oldBarcode);
                }
            }

            if (newBarcode is not null)
            {
                if (!_includedBarcodeHolders.TryGetValue(newBarcode, out var newHolders))
                {
                    newHolders = [];
                    _includedBarcodeHolders[newBarcode] = newHolders;
                }

                if (newHolders.Count == 1)
                {
                    foreach (var existingHolder in newHolders)
                    {
                        rowsToRevalidate.Add(existingHolder);
                    }
                }

                newHolders.Add(editedRow);
            }

            _trackedRowBarcodes[editedRow] = newBarcode;
        }

        var duplicateMode = SelectedDuplicateMode.Mode;
        var clampNegativeStock = ClampNegativeStockToZero;

        foreach (var row in rowsToRevalidate)
        {
            _rowContributions.TryGetValue(row, out var oldContrib);

            var isDupInFile = row.IsIncluded &&
                              _trackedRowBarcodes.TryGetValue(row, out var code) &&
                              code is not null &&
                              _includedBarcodeHolders.TryGetValue(code, out var holders) &&
                              holders.Count > 1;

            row.Revalidate(duplicateMode, clampNegativeStock, isDupInFile, _existingSnapshot);

            var newContrib = ComputeContribution(row);
            _rowContributions[row] = newContrib;

            ApplyContributionDelta(row, oldContrib, newContrib);
        }

        UpdateLookupSummaryPresentation();
        OnPropertyChanged(nameof(CanImport));
    }

    private void RevalidatePreviewBatch()
    {
        _suppressPreviewReeval = true;
        try
        {
            _trackedRowBarcodes.Clear();
            _includedBarcodeHolders.Clear();
            _rowContributions.Clear();
            _newSupplierRefCounts.Clear();
            _newCategoryRefCounts.Clear();

            foreach (var row in _allPreviewRows)
            {
                if (!row.IsIncluded)
                {
                    _trackedRowBarcodes[row] = null;
                    continue;
                }

                var code = CatalogImportAnalyzer.NormalizeBarcode(row.BarcodeText);
                _trackedRowBarcodes[row] = code;
                if (code is not null)
                {
                    if (!_includedBarcodeHolders.TryGetValue(code, out var holders))
                    {
                        holders = [];
                        _includedBarcodeHolders[code] = holders;
                    }

                    holders.Add(row);
                }
            }

            var ready = 0;
            var warnings = 0;
            var errors = 0;
            var existingSkipped = 0;

            foreach (var row in _allPreviewRows)
            {
                var isDupInFile = _trackedRowBarcodes.TryGetValue(row, out var code) &&
                                  code is not null &&
                                  _includedBarcodeHolders.TryGetValue(code, out var holders) &&
                                  holders.Count > 1;

                row.Revalidate(
                    SelectedDuplicateMode.Mode,
                    ClampNegativeStockToZero,
                    isDupInFile,
                    _existingSnapshot);

                var contrib = ComputeContribution(row);
                _rowContributions[row] = contrib;

                if (contrib.IsError)
                {
                    errors++;
                }
                else if (contrib.IsSkippedExisting)
                {
                    existingSkipped++;
                }
                else if (contrib.IsReady)
                {
                    ready++;
                    if (contrib.IsWarning)
                    {
                        warnings++;
                    }

                    IncrementNewLookupCounts(row, _existingSnapshot, _newSupplierRefCounts, _newCategoryRefCounts);
                }
            }

            ReadyToImportCount = ready;
            WarningsCount = warnings;
            ErrorsCount = errors;
            ExistingSkippedCount = existingSkipped;
            UpdateLookupSummaryPresentation();
            ApplyPreviewFilter();
        }
        finally
        {
            _suppressPreviewReeval = false;
        }
    }

    private void ApplyPreviewFilter()
    {
        IEnumerable<CatalogImportPreviewRowViewModel> query = ActiveFilterMode switch
        {
            "errors" => _allPreviewRows.Where(r => r.IsErrorRow),
            "issues" => _allPreviewRows.Where(r => r.HasIssue),
            _ => _allPreviewRows,
        };

        query = SelectedSortOrder.Order == CatalogImportSortOrder.SeverityFirst
            ? query
                .OrderBy(GetSeveritySortRank)
                .ThenBy(r => r.SourceRowNumber)
            : query.OrderBy(r => r.SourceRowNumber);

        _filteredPreviewRows = query.ToList();
        Pagination.ResetToFirstPage();
        ApplyCurrentPageSlice();
    }

    private void ApplyCurrentPageSlice()
    {
        var req = Pagination.ToPageRequest();
        var total = _filteredPreviewRows.Count;
        var pageSize = req.NormalizedPageSize;
        var totalPages = pageSize is > 0 && total > 0
            ? (int)Math.Ceiling(total / (double)pageSize.Value)
            : 1;
        var page = Math.Clamp(req.NormalizedPageNumber, 1, totalPages);

        Pagination.UpdateTotals(total, page);

        if (total == 0)
        {
            VisiblePreviewRows = [];
            return;
        }

        VisiblePreviewRows = pageSize is > 0
            ? _filteredPreviewRows.Skip((page - 1) * pageSize.Value).Take(pageSize.Value).ToList()
            : _filteredPreviewRows.ToList();
    }

    private static int GetSeveritySortRank(CatalogImportPreviewRowViewModel row)
    {
        if (row.IsErrorRow)
        {
            return 0;
        }

        if (row.IsWarningRow)
        {
            return 1;
        }

        return 2;
    }

    private static RowContribution ComputeContribution(CatalogImportPreviewRowViewModel row)
    {
        if (!row.IsIncluded)
        {
            return default;
        }

        if (row.IsErrorRow)
        {
            return new RowContribution(IsError: true, IsSkippedExisting: false, IsReady: false, IsWarning: false);
        }

        if (row.IsSkippedAsExisting)
        {
            return new RowContribution(IsError: false, IsSkippedExisting: true, IsReady: false, IsWarning: false);
        }

        return new RowContribution(
            IsError: false,
            IsSkippedExisting: false,
            IsReady: true,
            IsWarning: row.IsWarningRow);
    }

    private void ApplyContributionDelta(
        CatalogImportPreviewRowViewModel row,
        RowContribution oldContrib,
        RowContribution newContrib)
    {
        if (oldContrib.IsError != newContrib.IsError)
        {
            ErrorsCount += newContrib.IsError ? 1 : -1;
        }

        if (oldContrib.IsSkippedExisting != newContrib.IsSkippedExisting)
        {
            ExistingSkippedCount += newContrib.IsSkippedExisting ? 1 : -1;
        }

        if (oldContrib.IsReady != newContrib.IsReady)
        {
            ReadyToImportCount += newContrib.IsReady ? 1 : -1;
            if (newContrib.IsReady)
            {
                IncrementNewLookupCounts(row, _existingSnapshot, _newSupplierRefCounts, _newCategoryRefCounts);
            }
            else
            {
                DecrementNewLookupCounts(row, _existingSnapshot, _newSupplierRefCounts, _newCategoryRefCounts);
            }
        }

        if (oldContrib.IsWarning != newContrib.IsWarning)
        {
            WarningsCount += newContrib.IsWarning ? 1 : -1;
        }
    }

    private static void IncrementNewLookupCounts(
        CatalogImportPreviewRowViewModel row,
        CatalogImportLookupSnapshot snapshot,
        Dictionary<string, int> supplierCounts,
        Dictionary<string, int> categoryCounts)
    {
        if (!string.IsNullOrEmpty(row.NormalizedSupplierKey) &&
            !snapshot.NormalizedSupplierNames.Contains(row.NormalizedSupplierKey))
        {
            supplierCounts[row.NormalizedSupplierKey] = supplierCounts.GetValueOrDefault(row.NormalizedSupplierKey) + 1;
        }

        if (!string.IsNullOrEmpty(row.NormalizedCategoryKey) &&
            !snapshot.NormalizedCategoryNames.Contains(row.NormalizedCategoryKey))
        {
            categoryCounts[row.NormalizedCategoryKey] = categoryCounts.GetValueOrDefault(row.NormalizedCategoryKey) + 1;
        }
    }

    private static void DecrementNewLookupCounts(
        CatalogImportPreviewRowViewModel row,
        CatalogImportLookupSnapshot snapshot,
        Dictionary<string, int> supplierCounts,
        Dictionary<string, int> categoryCounts)
    {
        if (!string.IsNullOrEmpty(row.NormalizedSupplierKey) &&
            !snapshot.NormalizedSupplierNames.Contains(row.NormalizedSupplierKey) &&
            supplierCounts.TryGetValue(row.NormalizedSupplierKey, out var supCount))
        {
            if (supCount <= 1)
            {
                supplierCounts.Remove(row.NormalizedSupplierKey);
            }
            else
            {
                supplierCounts[row.NormalizedSupplierKey] = supCount - 1;
            }
        }

        if (!string.IsNullOrEmpty(row.NormalizedCategoryKey) &&
            !snapshot.NormalizedCategoryNames.Contains(row.NormalizedCategoryKey) &&
            categoryCounts.TryGetValue(row.NormalizedCategoryKey, out var catCount))
        {
            if (catCount <= 1)
            {
                categoryCounts.Remove(row.NormalizedCategoryKey);
            }
            else
            {
                categoryCounts[row.NormalizedCategoryKey] = catCount - 1;
            }
        }
    }

    private void UpdateLookupSummaryPresentation()
    {
        var parts = new List<string>(2);
        if (_newSupplierRefCounts.Count > 0)
        {
            parts.Add($"{_newSupplierRefCounts.Count} proveedor(es) nuevo(s)");
        }

        if (_newCategoryRefCounts.Count > 0)
        {
            parts.Add($"{_newCategoryRefCounts.Count} categoría(s) nueva(s)");
        }

        HasNewLookups = parts.Count > 0;
        NewLookupsHint = HasNewLookups
            ? $"Se crearán automáticamente: {string.Join(" y ", parts)}."
            : string.Empty;

        ImportButtonText = ReadyToImportCount == 1
            ? "Importar 1 producto válido"
            : $"Importar {ReadyToImportCount} productos válidos";

        OnPropertyChanged(nameof(CanImport));
    }

    private void ClearPreviewState()
    {
        _allPreviewRows = [];
        _filteredPreviewRows = [];
        _trackedRowBarcodes.Clear();
        _includedBarcodeHolders.Clear();
        _rowContributions.Clear();
        _newSupplierRefCounts.Clear();
        _newCategoryRefCounts.Clear();
        VisiblePreviewRows = [];
        Pagination.UpdateTotals(0, 1);
        ReadyToImportCount = 0;
        WarningsCount = 0;
        ErrorsCount = 0;
        ExistingSkippedCount = 0;
        HasNewLookups = false;
        NewLookupsHint = string.Empty;
        ImportButtonText = "Importar productos";
        OnPropertyChanged(nameof(CanImport));
    }

    private IProgress<CatalogImportProgress> CreateUiProgress()
    {
        var syncContext = SynchronizationContext.Current;
        return syncContext is null
            ? new SynchronousProgress<CatalogImportProgress>(ApplyProgress)
            : new Progress<CatalogImportProgress>(ApplyProgress);
    }

    private void ApplyProgress(CatalogImportProgress progress)
    {
        ProgressStage = progress.Stage;
        IsProgressIndeterminate = progress.IsIndeterminate || progress.Total <= 0;
        ProgressValue = progress.Percentage;
        ProgressDetail = progress.Total > 0
            ? $"{progress.Processed:N0} de {progress.Total:N0} ({progress.Percentage:0}%)"
            : progress.Processed > 0
                ? $"{progress.Processed:N0} filas procesadas"
                : "Procesando, por favor espera...";
    }

    private void ResetProgress()
    {
        ProgressStage = string.Empty;
        ProgressDetail = string.Empty;
        ProgressValue = 0;
        IsProgressIndeterminate = false;
    }

    private sealed class SynchronousProgress<T>(Action<T> handler) : IProgress<T>
    {
        public void Report(T value) => handler(value);
    }
}
