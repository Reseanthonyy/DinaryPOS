using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Inventory;
using DinaryPOS.Application.Features.Purchases.GetPurchaseCatalog;
using DinaryPOS.Application.Features.Purchases.GetPurchaseDetail;
using DinaryPOS.Application.Features.Purchases.SavePurchase;
using DinaryPOS.Application.Features.Suppliers.GetSuppliers;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Controls;
using DinaryPOS.Desktop.Services;
using DinaryPOS.Domain.Purchases;

namespace DinaryPOS.Desktop.Features.Purchases;

public sealed record PurchaseSupplierOption(Guid? Id, string Name)
{
    public override string ToString() => Name;
}

public sealed partial class PurchaseCreateViewModel : PageViewModelBase, IScannerTableViewModel
{
    private readonly GetPurchaseCatalogHandler _getCatalog;
    private readonly GetSuppliersHandler _getSuppliers;
    private readonly GetPurchaseDetailHandler _getPurchaseDetail;
    private readonly SavePurchaseHandler _savePurchase;
    private readonly IToastService _toast;

    private readonly Dictionary<Guid, PurchaseProductRowViewModel> _editedRows = [];
    private PurchaseProductRowViewModel? _lastScannedRow;
    private PurchaseProductRowViewModel? _scannerFocusedRow;
    private int _loadVersion;
    private int _pageLoadVersion;
    private CancellationTokenSource? _pageLoadCts;
    private int _hiddenNoticeVersion;
    private bool _hasLoadedOnce;
    private bool _suppressDirtyTracking;
    private bool _suppressFilterReload;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HeaderTitle))]
    private Guid? _editingPurchaseId;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HeaderTitle))]
    private string? _editingFolioDisplay;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanFilterBySupplier))]
    [NotifyPropertyChangedFor(nameof(SupplierFilterChipText))]
    private PurchaseSupplierOption? _selectedSupplier;

    [ObservableProperty]
    private bool _filterBySelectedSupplier;

    [ObservableProperty]
    private bool _showOnlyCaptured;

    [ObservableProperty]
    private string _notes = string.Empty;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsManualSearchMode))]
    [NotifyPropertyChangedFor(nameof(SearchModeIconData))]
    [NotifyPropertyChangedFor(nameof(SearchPlaceholderText))]
    [NotifyPropertyChangedFor(nameof(SearchModeToolTip))]
    private bool _isBarcodeScannerMode;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHiddenScanNotice))]
    private string? _hiddenScanNotice;

    [ObservableProperty]
    private bool _averagePurchasePrice = true;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSave))]
    [NotifyPropertyChangedFor(nameof(CanAutoSaveDraft))]
    private bool _isSaving;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAutoSaveDraft))]
    private bool _hasUnsavedChanges;

    [ObservableProperty]
    private bool _isUnsavedBackConfirmOpen;

    [ObservableProperty]
    private bool _isCompleteWarningOpen;

    [ObservableProperty]
    private string _completeWarningMessage = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAutoSaveDraft))]
    private int _capturedItemsCount;

    [ObservableProperty]
    private string _summaryText = "0 productos capturados";

    [ObservableProperty]
    private string _totalText = "$0.00";

    // Row helper popover/modal (+8% / +16% / +% and Bonus pieces)
    [ObservableProperty]
    private bool _isRowHelperOpen;

    [ObservableProperty]
    private PurchaseProductRowViewModel? _helperRow;

    [ObservableProperty]
    private string _helperProductName = string.Empty;

    [ObservableProperty]
    private string _helperCostText = "0.00";

    [ObservableProperty]
    private string _helperCustomPercentText = string.Empty;

    [ObservableProperty]
    private string _helperBonusQuantityText = "0";

    [ObservableProperty]
    private bool _helperProrateBonus = true;

    [ObservableProperty]
    private string _helperPreviewText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHelperError))]
    private string? _helperError;

    public PurchaseCreateViewModel(
        GetPurchaseCatalogHandler getCatalog,
        GetSuppliersHandler getSuppliers,
        GetPurchaseDetailHandler getPurchaseDetail,
        SavePurchaseHandler savePurchase,
        IToastService toast)
    {
        _getCatalog = getCatalog;
        _getSuppliers = getSuppliers;
        _getPurchaseDetail = getPurchaseDetail;
        _savePurchase = savePurchase;
        _toast = toast;
        Pagination = new PaginationStateViewModel(() => _ = LoadPageFromPaginationAsync(), defaultPageSize: 25);
    }

    public PaginationStateViewModel Pagination { get; }

    public override string ModuleKey => "purchases-create";

    public override string Title => "Nueva compra";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.Purchases;

    public override string StatusLabel => "Activo";

    public string HeaderTitle => EditingPurchaseId.HasValue && !string.IsNullOrWhiteSpace(EditingFolioDisplay)
        ? $"Editar borrador {EditingFolioDisplay}"
        : "Nueva compra";

    public ObservableCollection<PurchaseSupplierOption> SupplierOptions { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasVisibleRows))]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    [NotifyPropertyChangedFor(nameof(HasPaginationResults))]
    private IReadOnlyList<PurchaseProductRowViewModel> _visibleRows = [];

    public bool CanFilterBySupplier => SelectedSupplier?.Id.HasValue == true;

    public bool HasVisibleRows => VisibleRows.Count > 0;

    public bool IsScannerFocusedView => _scannerFocusedRow is not null;

    public bool HasPaginationResults => !IsScannerFocusedView && Pagination.TotalCount > 0;

    public bool IsEmpty => !IsLoading && VisibleRows.Count == 0;

    public bool CanSave => !IsSaving;

    public bool CanAutoSaveDraft => HasUnsavedChanges && CapturedItemsCount > 0 && !IsSaving;

    public bool HasHelperError => !string.IsNullOrWhiteSpace(HelperError);

    public string SupplierFilterChipText => SelectedSupplier?.Id.HasValue == true
        ? $"Solo de {SelectedSupplier.Name}"
        : "Solo de este proveedor";

    public string OnlyCapturedChipText => $"Solo capturados ({CapturedItemsCount})";

    public bool IsManualSearchMode => !IsBarcodeScannerMode;

    public string SearchModeIconData => IsBarcodeScannerMode ? AppIcons.Barcode : AppIcons.Search;

    public string SearchPlaceholderText => IsBarcodeScannerMode
        ? "Listo para escanear..."
        : "Buscar por nombre o código (F2)...";

    public string SearchModeToolTip => IsBarcodeScannerMode
        ? "Modo escáner activo: lectura automática sin escritura manual (clic para volver a búsqueda manual)"
        : "Modo búsqueda manual (clic para cambiar a escáner de código de barras)";

    public bool HasHiddenScanNotice => !string.IsNullOrWhiteSpace(HiddenScanNotice);

    public bool HasOpenModal => IsRowHelperOpen || IsUnsavedBackConfirmOpen || IsCompleteWarningOpen;

    public bool CanAdjustLastScanned => _lastScannedRow is not null && !_lastScannedRow.IsDeletedProduct;

    public event EventHandler? BackRequested;

    public event EventHandler<SavedPurchaseDto>? PurchaseSavedAsDraft;

    public event EventHandler<SavedPurchaseDto>? PurchaseCompleted;

    public event EventHandler? FocusSearchRequested;

    public event EventHandler? ClearSearchFocusRequested;

    public event EventHandler? ScrollToTopRequested;

    partial void OnSearchTextChanged(string value)
    {
        if (!_suppressFilterReload)
        {
            ClearScannerFocusedRow();
            Pagination.ResetToFirstPage();
            _ = DebouncedLoadCurrentViewAsync();
        }
    }

    partial void OnFilterBySelectedSupplierChanged(bool value)
    {
        if (!_suppressFilterReload)
        {
            ClearScannerFocusedRow();
            Pagination.ResetToFirstPage();
            _ = LoadCurrentViewAsync();
        }
    }

    partial void OnShowOnlyCapturedChanged(bool value)
    {
        if (!_suppressFilterReload)
        {
            ClearScannerFocusedRow();
            Pagination.ResetToFirstPage();
            _ = LoadCurrentViewAsync();
        }
    }

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(IsEmpty));

    partial void OnSelectedSupplierChanged(PurchaseSupplierOption? value)
    {
        if (value?.Id is null && FilterBySelectedSupplier)
        {
            FilterBySelectedSupplier = false;
        }
        else if (FilterBySelectedSupplier && !_suppressFilterReload)
        {
            ClearScannerFocusedRow();
            Pagination.ResetToFirstPage();
            _ = LoadCurrentViewAsync();
        }

        MarkDirty();
    }

    partial void OnNotesChanged(string value) => MarkDirty();

    partial void OnAveragePurchasePriceChanged(bool value) => MarkDirty();

    partial void OnHelperCostTextChanged(string value) => RefreshHelperPreview();

    partial void OnHelperBonusQuantityTextChanged(string value) => RefreshHelperPreview();

    partial void OnHelperProrateBonusChanged(bool value) => RefreshHelperPreview();

    public Task LoadNewAsync() => LoadFormAsync(null);

    public Task LoadDraftAsync(Guid purchaseId) => LoadFormAsync(purchaseId);

    public override void OnNavigatedTo()
    {
        var hadScannerFocus = _scannerFocusedRow is not null;
        IsBarcodeScannerMode = false;
        ClearHiddenScanNotice();
        ClearScannerFocusedRow();

        if (!_hasLoadedOnce && !IsLoading)
        {
            _ = LoadNewAsync();
        }
        else
        {
            if (hadScannerFocus)
            {
                _ = LoadCurrentViewAsync();
            }

            FocusSearchRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    private async Task LoadFormAsync(Guid? draftPurchaseId)
    {
        var version = ++_loadVersion;
        CancelPendingPageLoad();
        IsLoading = true;
        IsBarcodeScannerMode = false;
        ClearHiddenScanNotice();
        ClearScannerFocusedRow();
        ClearLastScannedRow();
        CloseRowHelper();
        IsUnsavedBackConfirmOpen = false;
        IsCompleteWarningOpen = false;

        try
        {
            var suppliersTask = _getSuppliers.HandleAsync(new SupplierFilter());
            var draftTask = draftPurchaseId.HasValue
                ? _getPurchaseDetail.HandleAsync(draftPurchaseId.Value)
                : Task.FromResult<PurchaseDetailDto?>(null);

            await Task.WhenAll(suppliersTask, draftTask);

            if (version != _loadVersion)
            {
                return;
            }

            var suppliers = await suppliersTask;
            var draft = await draftTask;

            if (draftPurchaseId.HasValue && draft is null)
            {
                _toast.ShowError("No se encontró el borrador seleccionado.");
                BackRequested?.Invoke(this, EventArgs.Empty);
                return;
            }

            IReadOnlyDictionary<Guid, PurchaseCatalogProductDto> liveDraftProducts =
                draft is { Items.Count: > 0 }
                    ? await _getCatalog.GetByIdsAsync(draft.Items.Select(i => i.ProductId).Distinct().ToList())
                    : new Dictionary<Guid, PurchaseCatalogProductDto>();

            if (version != _loadVersion)
            {
                return;
            }

            _suppressDirtyTracking = true;
            _suppressFilterReload = true;
            try
            {
                SupplierOptions.Clear();
                var noneOption = new PurchaseSupplierOption(null, "Sin proveedor");
                SupplierOptions.Add(noneOption);
                foreach (var supplier in suppliers)
                {
                    SupplierOptions.Add(new PurchaseSupplierOption(supplier.Id, supplier.Name));
                }

                EditingPurchaseId = draft?.Id;
                EditingFolioDisplay = draft?.FolioDisplay;
                Notes = draft?.Notes ?? string.Empty;
                AveragePurchasePrice = draft?.AveragePurchasePrice ?? true;
                FilterBySelectedSupplier = false;
                ShowOnlyCaptured = draft is not null;
                SearchText = string.Empty;

                SelectedSupplier = draft?.SupplierId is Guid sid
                    ? SupplierOptions.FirstOrDefault(s => s.Id == sid) ?? noneOption
                    : noneOption;

                _editedRows.Clear();
                if (draft is not null)
                {
                    foreach (var item in draft.Items)
                    {
                        var row = liveDraftProducts.TryGetValue(item.ProductId, out var liveProduct)
                            ? PurchaseProductRowViewModel.FromCatalogProduct(
                                liveProduct,
                                item,
                                onChanged: OnRowEdited,
                                onOpenHelper: OpenRowHelper)
                            : PurchaseProductRowViewModel.FromDeletedDraftItem(
                                item,
                                onChanged: OnRowEdited,
                                onOpenHelper: OpenRowHelper);

                        _editedRows[row.ProductId] = row;
                    }
                }

                Pagination.ResetToFirstPage();
                UpdateSummary();
                HasUnsavedChanges = false;
                _hasLoadedOnce = true;
            }
            finally
            {
                _suppressFilterReload = false;
                _suppressDirtyTracking = false;
            }

            await LoadCurrentViewAsync();
        }
        finally
        {
            if (version == _loadVersion)
            {
                IsLoading = false;
            }
        }
    }

    /// <summary>
    /// Refreshes live stock, new products, deleted products, and suppliers when returning
    /// from POS or Catalog without wiping out captured quantities or edited prices.
    /// </summary>
    public async Task RefreshCatalogPreservingEditsAsync()
    {
        IsBarcodeScannerMode = false;
        ClearHiddenScanNotice();
        ClearScannerFocusedRow();

        if (IsLoading || IsSaving)
        {
            return;
        }

        var version = ++_loadVersion;
        var suppliersTask = _getSuppliers.HandleAsync(new SupplierFilter());
        var editedProductsTask = _getCatalog.GetByIdsAsync(_editedRows.Keys.ToList());
        await Task.WhenAll(suppliersTask, editedProductsTask);

        if (version != _loadVersion)
        {
            return;
        }

        var suppliers = await suppliersTask;
        var liveById = await editedProductsTask;

        _suppressDirtyTracking = true;
        _suppressFilterReload = true;
        try
        {
            var selectedSupplierId = SelectedSupplier?.Id;
            SupplierOptions.Clear();
            var noneOption = new PurchaseSupplierOption(null, "Sin proveedor");
            SupplierOptions.Add(noneOption);
            foreach (var supplier in suppliers)
            {
                SupplierOptions.Add(new PurchaseSupplierOption(supplier.Id, supplier.Name));
            }

            SelectedSupplier = selectedSupplierId is Guid sid
                ? SupplierOptions.FirstOrDefault(s => s.Id == sid) ?? noneOption
                : noneOption;

            foreach (var (productId, row) in _editedRows.ToList())
            {
                if (liveById.TryGetValue(productId, out var liveProduct))
                {
                    row.RefreshFromCatalogSilent(liveProduct);
                }
                else if (row.IsCaptured)
                {
                    row.MarkDeletedFromCatalog();
                }
                else
                {
                    _editedRows.Remove(productId);
                }
            }

            if (_lastScannedRow is not null &&
                (_lastScannedRow.IsDeletedProduct ||
                 (_editedRows.TryGetValue(_lastScannedRow.ProductId, out var tracked) && !ReferenceEquals(tracked, _lastScannedRow))))
            {
                ClearLastScannedRow();
            }

            UpdateSummary();
        }
        finally
        {
            _suppressFilterReload = false;
            _suppressDirtyTracking = false;
        }

        await LoadCurrentViewAsync();
    }

    public async Task AutoSaveDraftSilentlyAsync()
    {
        if (!CanAutoSaveDraft)
        {
            return;
        }

        var itemsToSave = new List<SavePurchaseItemRequest>();
        foreach (var row in _editedRows.Values)
        {
            if (row.TryBuildSaveRequest(out var itemRequest, out _) && itemRequest is not null)
            {
                itemsToSave.Add(itemRequest);
            }
        }

        if (itemsToSave.Count == 0)
        {
            return;
        }

        IsSaving = true;
        try
        {
            var result = await _savePurchase.HandleAsync(new SavePurchaseRequest(
                PurchaseId: EditingPurchaseId,
                SupplierId: SelectedSupplier?.Id,
                Notes: Notes,
                AveragePurchasePrice: AveragePurchasePrice,
                CompleteNow: false,
                Items: itemsToSave));

            if (result.IsSuccess)
            {
                EditingPurchaseId = result.Value.PurchaseId;
                EditingFolioDisplay = result.Value.FolioDisplay;
                HasUnsavedChanges = false;
            }
        }
        finally
        {
            IsSaving = false;
        }
    }

    [RelayCommand]
    private void ToggleSearchMode()
    {
        IsBarcodeScannerMode = !IsBarcodeScannerMode;
        ClearHiddenScanNotice();

        var hadScannerFocus = _scannerFocusedRow is not null;
        ClearScannerFocusedRow();

        var hadSearchText = !string.IsNullOrEmpty(SearchText);
        if (hadSearchText)
        {
            _suppressFilterReload = true;
            try
            {
                SearchText = string.Empty;
            }
            finally
            {
                _suppressFilterReload = false;
            }
        }

        if (IsManualSearchMode)
        {
            if (hadScannerFocus || hadSearchText)
            {
                Pagination.ResetToFirstPage();
                _ = LoadCurrentViewAsync();
            }

            FocusSearchRequested?.Invoke(this, EventArgs.Empty);
        }
        else
        {
            if (hadSearchText)
            {
                Pagination.ResetToFirstPage();
                _ = LoadCurrentViewAsync();
            }

            ClearSearchFocusRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    [RelayCommand]
    private void DismissHiddenScanNotice() => ClearHiddenScanNotice();

    public void SwitchToManualModeForCellEdit()
    {
        if (!IsBarcodeScannerMode)
        {
            return;
        }

        IsBarcodeScannerMode = false;
        if (_scannerFocusedRow is not null)
        {
            _suppressFilterReload = true;
            try
            {
                SearchText = _scannerFocusedRow.RawBarcode ?? string.Empty;
            }
            finally
            {
                _suppressFilterReload = false;
            }
        }
    }

    void IScannerTableViewModel.SubmitScannedBarcode(string rawBarcode)
        => _ = SubmitScannedBarcodeAsync(rawBarcode);

    public async Task SubmitScannedBarcodeAsync(string rawBarcode)
    {
        var code = rawBarcode?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(code))
        {
            return;
        }

        var product = await _getCatalog.FindByBarcodeAsync(code);
        if (product is null)
        {
            _toast.ShowError($"Código no encontrado: {code}");
            return;
        }

        PurchaseProductRowViewModel row;
        if (_editedRows.TryGetValue(product.Id, out var existingEdited))
        {
            existingEdited.RefreshFromCatalogSilent(product);
            row = existingEdited;
        }
        else if (VisibleRows.FirstOrDefault(r => r.ProductId == product.Id) is { } visibleRow)
        {
            visibleRow.RefreshFromCatalogSilent(product);
            row = visibleRow;
        }
        else
        {
            row = PurchaseProductRowViewModel.FromCatalogProduct(
                product,
                existingDraftItem: null,
                onChanged: OnRowEdited,
                onOpenHelper: OpenRowHelper);
        }

        row.IncrementQuantityByOne();
        SetLastScannedRow(row);
        SetScannerFocusedRow(row);

        var supplierFilterId = FilterBySelectedSupplier ? SelectedSupplier?.Id : null;
        if (supplierFilterId.HasValue && row.SupplierId != supplierFilterId.Value)
        {
            ShowHiddenScanNotice(BuildHiddenScanNotice(row, "+1"));
        }
        else
        {
            ClearHiddenScanNotice();
        }
    }

    public void IncrementLastScanned() => AdjustLastScanned(isIncrement: true);

    public void DecrementLastScanned() => AdjustLastScanned(isIncrement: false);

    public bool CloseActiveOverlayIfAny()
    {
        if (IsRowHelperOpen)
        {
            CloseRowHelper();
            return true;
        }

        if (IsUnsavedBackConfirmOpen)
        {
            CancelLeave();
            return true;
        }

        if (IsCompleteWarningOpen)
        {
            CancelCompleteWarning();
            return true;
        }

        if (HasHiddenScanNotice)
        {
            ClearHiddenScanNotice();
            return true;
        }

        return false;
    }

    private void AdjustLastScanned(bool isIncrement)
    {
        if (_lastScannedRow is null || _lastScannedRow.IsDeletedProduct)
        {
            return;
        }

        var step = _lastScannedRow.IsBulkUnit ? 0.5m : 1m;
        var delta = isIncrement ? step : -step;
        _lastScannedRow.AdjustQuantityBy(delta, clearAtZero: true);

        if (!IsScannerFocusedView && ShowOnlyCaptured)
        {
            ApplyCapturedOnlyView();
        }

        if (_lastScannedRow.ParsedQuantityOrZero <= 0m)
        {
            ClearHiddenScanNotice();
            return;
        }

        var supplierFilterId = FilterBySelectedSupplier ? SelectedSupplier?.Id : null;
        if (supplierFilterId.HasValue && _lastScannedRow.SupplierId != supplierFilterId.Value)
        {
            var sign = isIncrement ? "+" : "−";
            ShowHiddenScanNotice(BuildHiddenScanNotice(_lastScannedRow, $"{sign}{step.ToString("0.####", CultureInfo.InvariantCulture)}"));
        }
        else
        {
            ClearHiddenScanNotice();
        }
    }

    private static string BuildHiddenScanNotice(PurchaseProductRowViewModel row, string deltaLabel)
        => $"{deltaLabel} a {row.Name} ({row.ParsedQuantityOrZero.ToString("0.####", CultureInfo.InvariantCulture)} {row.UnitSymbol}) — fuera del filtro de proveedor";

    private void SetScannerFocusedRow(PurchaseProductRowViewModel row)
    {
        var wasFocused = _scannerFocusedRow is not null;
        _scannerFocusedRow = row;
        VisibleRows = [row];
        if (!wasFocused)
        {
            OnPropertyChanged(nameof(IsScannerFocusedView));
            OnPropertyChanged(nameof(HasPaginationResults));
        }
    }

    private void ClearScannerFocusedRow()
    {
        if (_scannerFocusedRow is not null)
        {
            _scannerFocusedRow = null;
            OnPropertyChanged(nameof(IsScannerFocusedView));
            OnPropertyChanged(nameof(HasPaginationResults));
        }
    }

    private void SetLastScannedRow(PurchaseProductRowViewModel row)
    {
        if (_lastScannedRow is not null && !ReferenceEquals(_lastScannedRow, row))
        {
            _lastScannedRow.IsLastScanned = false;
        }

        _lastScannedRow = row;
        _lastScannedRow.IsLastScanned = true;
    }

    private void ClearLastScannedRow()
    {
        if (_lastScannedRow is not null)
        {
            _lastScannedRow.IsLastScanned = false;
            _lastScannedRow = null;
        }
    }

    private void ShowHiddenScanNotice(string message)
    {
        var version = ++_hiddenNoticeVersion;
        HiddenScanNotice = message;
        _ = AutoDismissHiddenScanNoticeAsync(version);
    }

    private void ClearHiddenScanNotice()
    {
        _hiddenNoticeVersion++;
        HiddenScanNotice = null;
    }

    private async Task AutoDismissHiddenScanNoticeAsync(int version)
    {
        await Task.Delay(4000);
        if (_hiddenNoticeVersion == version)
        {
            HiddenScanNotice = null;
        }
    }

    [RelayCommand]
    private void GoBack()
    {
        if (HasUnsavedChanges && CapturedItemsCount > 0)
        {
            IsUnsavedBackConfirmOpen = true;
            return;
        }

        HasUnsavedChanges = false;
        BackRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void CancelLeave() => IsUnsavedBackConfirmOpen = false;

    [RelayCommand]
    private void DiscardAndLeave()
    {
        IsUnsavedBackConfirmOpen = false;
        HasUnsavedChanges = false;
        BackRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private Task SaveDraftAndLeaveAsync()
    {
        IsUnsavedBackConfirmOpen = false;
        return SaveAsync(completeNow: false);
    }

    [RelayCommand]
    private void ToggleFilterBySupplier()
    {
        if (CanFilterBySupplier)
        {
            FilterBySelectedSupplier = !FilterBySelectedSupplier;
        }
    }

    [RelayCommand]
    private void ToggleOnlyCaptured() => ShowOnlyCaptured = !ShowOnlyCaptured;

    [RelayCommand]
    private void OpenRowHelper(PurchaseProductRowViewModel? row)
    {
        if (row is null)
        {
            return;
        }

        HelperRow = row;
        HelperProductName = row.Name;
        HelperCostText = row.UnitCostText;
        HelperCustomPercentText = string.Empty;
        HelperBonusQuantityText = row.BonusQuantity > 0m
            ? row.BonusQuantity.ToString("0.####", CultureInfo.InvariantCulture)
            : "0";
        HelperProrateBonus = row.ProrateBonusIntoCost;
        HelperError = null;
        IsRowHelperOpen = true;
        RefreshHelperPreview();
    }

    [RelayCommand]
    private void ApplyQuickTax(string percentText)
    {
        HelperError = null;
        if (!TryParseNonNegativeDecimal(HelperCostText, out var currentCost))
        {
            HelperError = "Ingresa un precio de compra válido antes de aplicar porcentaje.";
            return;
        }

        if (!TryParseNonNegativeDecimal(percentText, out var pct))
        {
            return;
        }

        var updated = PurchasePricingCalculator.ApplyTaxPercentage(currentCost, pct);
        HelperCostText = updated.ToString("0.00", CultureInfo.InvariantCulture);
    }

    [RelayCommand]
    private void ApplyCustomTax()
    {
        HelperError = null;
        if (!TryParseNonNegativeDecimal(HelperCustomPercentText, out var pct))
        {
            HelperError = "Ingresa un porcentaje válido mayor o igual a cero.";
            return;
        }

        if (!TryParseNonNegativeDecimal(HelperCostText, out var currentCost))
        {
            HelperError = "Ingresa un precio de compra válido antes de aplicar porcentaje.";
            return;
        }

        var updated = PurchasePricingCalculator.ApplyTaxPercentage(currentCost, pct);
        HelperCostText = updated.ToString("0.00", CultureInfo.InvariantCulture);
        HelperCustomPercentText = string.Empty;
    }

    [RelayCommand]
    private void ConfirmRowHelper()
    {
        if (HelperRow is null)
        {
            return;
        }

        HelperError = null;
        if (!TryParseNonNegativeDecimal(HelperCostText, out var unitCost))
        {
            HelperError = "Ingresa un precio de compra válido (0 o mayor).";
            return;
        }

        if (!TryParseNonNegativeDecimal(HelperBonusQuantityText, out var bonusQty))
        {
            HelperError = "Ingresa una cantidad de regalo válida (0 o mayor).";
            return;
        }

        HelperRow.ApplyHelperValues(unitCost, bonusQty, HelperProrateBonus);
        CloseRowHelper();
    }

    [RelayCommand]
    private void CloseRowHelper()
    {
        IsRowHelperOpen = false;
        HelperRow = null;
        HelperError = null;
    }

    [RelayCommand]
    private Task SaveDraftAsync() => SaveAsync(completeNow: false);

    [RelayCommand]
    private Task SaveAndAddStockAsync()
    {
        if (IsSaving)
        {
            return Task.CompletedTask;
        }

        if (!TryCollectValidatedItems(out var itemsToSave))
        {
            return Task.CompletedTask;
        }

        var warnings = BuildPriceWarnings(itemsToSave);
        if (warnings.Count > 0)
        {
            CompleteWarningMessage = string.Join(Environment.NewLine, warnings) +
                $"{Environment.NewLine}{Environment.NewLine}¿Deseas ingresar el stock y guardar la compra de todos modos?";
            IsCompleteWarningOpen = true;
            return Task.CompletedTask;
        }

        return SaveAsync(completeNow: true);
    }

    [RelayCommand]
    private void CancelCompleteWarning() => IsCompleteWarningOpen = false;

    [RelayCommand]
    private Task ConfirmCompleteDespiteWarningAsync()
    {
        IsCompleteWarningOpen = false;
        return SaveAsync(completeNow: true);
    }

    private bool TryCollectValidatedItems(out List<SavePurchaseItemRequest> itemsToSave)
    {
        itemsToSave = [];
        foreach (var row in _editedRows.Values)
        {
            if (!row.TryBuildSaveRequest(out var itemRequest, out var errorMessage))
            {
                _toast.ShowError($"{row.Name}: {errorMessage}");
                return false;
            }

            if (itemRequest is not null)
            {
                itemsToSave.Add(itemRequest);
            }
        }

        if (itemsToSave.Count == 0)
        {
            _toast.ShowError("Captura al menos un producto con cantidad o regalo mayor a cero.");
            return false;
        }

        return true;
    }

    private List<string> BuildPriceWarnings(IReadOnlyList<SavePurchaseItemRequest> items)
    {
        var alerts = new List<string>();

        foreach (var item in items)
        {
            if (item.Quantity <= 0m)
            {
                continue;
            }

            var name = _editedRows.TryGetValue(item.ProductId, out var row) ? row.Name : "Producto";
            if (item.UnitCost == 0m)
            {
                alerts.Add($"• {name}: Precio de compra en $0.00");
            }
            else if (item.UnitCost > item.SalePrice)
            {
                alerts.Add($"• {name}: Precio de compra (${item.UnitCost.ToString("N2", CultureInfo.InvariantCulture)}) mayor al precio de venta (${item.SalePrice.ToString("N2", CultureInfo.InvariantCulture)})");
            }
        }

        const int maxLines = 6;
        if (alerts.Count <= maxLines)
        {
            return alerts;
        }

        var extra = alerts.Count - maxLines;
        var trimmed = alerts.Take(maxLines).ToList();
        trimmed.Add($"• … y {extra} {(extra == 1 ? "producto más" : "productos más")}");
        return trimmed;
    }

    private async Task SaveAsync(bool completeNow)
    {
        if (IsSaving)
        {
            return;
        }

        if (!TryCollectValidatedItems(out var itemsToSave))
        {
            return;
        }

        IsSaving = true;
        try
        {
            var result = await _savePurchase.HandleAsync(new SavePurchaseRequest(
                PurchaseId: EditingPurchaseId,
                SupplierId: SelectedSupplier?.Id,
                Notes: Notes,
                AveragePurchasePrice: AveragePurchasePrice,
                CompleteNow: completeNow,
                Items: itemsToSave));

            if (result.IsFailure)
            {
                _toast.ShowError(result.Error.Message);
                return;
            }

            HasUnsavedChanges = false;
            if (completeNow)
            {
                _toast.ShowSuccess($"Compra {result.Value.FolioDisplay} concluida. Se actualizó el inventario.");
                PurchaseCompleted?.Invoke(this, result.Value);
            }
            else
            {
                _toast.ShowSuccess($"Compra guardada en borrador ({result.Value.FolioDisplay}).");
                PurchaseSavedAsDraft?.Invoke(this, result.Value);
            }
        }
        finally
        {
            IsSaving = false;
        }
    }

    private void OnRowEdited(PurchaseProductRowViewModel row)
    {
        if (row.HasPersistentState)
        {
            _editedRows[row.ProductId] = row;
        }
        else
        {
            _editedRows.Remove(row.ProductId);
        }

        UpdateSummary();
        MarkDirty();
    }

    private void MarkDirty()
    {
        if (!_suppressDirtyTracking)
        {
            HasUnsavedChanges = true;
        }
    }

    private async Task LoadPageFromPaginationAsync()
    {
        await LoadCurrentViewAsync();
        if (HasVisibleRows)
        {
            ScrollToTopRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    private async Task DebouncedLoadCurrentViewAsync()
    {
        CancelPendingPageLoad();
        var cts = new CancellationTokenSource();
        _pageLoadCts = cts;
        var version = ++_pageLoadVersion;

        try
        {
            await Task.Delay(180, cts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (version != _pageLoadVersion || cts.IsCancellationRequested)
        {
            return;
        }

        await LoadCurrentViewCoreAsync(version, cts.Token);
    }

    private Task LoadCurrentViewAsync()
    {
        CancelPendingPageLoad();
        var cts = new CancellationTokenSource();
        _pageLoadCts = cts;
        var version = ++_pageLoadVersion;
        return LoadCurrentViewCoreAsync(version, cts.Token);
    }

    private async Task LoadCurrentViewCoreAsync(int version, CancellationToken cancellationToken)
    {
        if (ShowOnlyCaptured)
        {
            ApplyCapturedOnlyView();
            return;
        }

        var filter = new PurchaseCatalogFilter(
            SearchText: string.IsNullOrWhiteSpace(SearchText) ? null : SearchText,
            SupplierId: FilterBySelectedSupplier ? SelectedSupplier?.Id : null);

        PagedResult<PurchaseCatalogProductDto> page;
        try
        {
            page = await _getCatalog.GetPageAsync(filter, Pagination.ToPageRequest(), cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (version != _pageLoadVersion || cancellationToken.IsCancellationRequested)
        {
            return;
        }

        var rows = new List<PurchaseProductRowViewModel>(page.Items.Count);
        foreach (var dto in page.Items)
        {
            PurchaseProductRowViewModel row;
            if (_editedRows.TryGetValue(dto.Id, out var edited))
            {
                edited.RefreshFromCatalogSilent(dto);
                row = edited;
            }
            else
            {
                row = PurchaseProductRowViewModel.FromCatalogProduct(
                    dto,
                    existingDraftItem: null,
                    onChanged: OnRowEdited,
                    onOpenHelper: OpenRowHelper);
                row.IsLastScanned = _lastScannedRow?.ProductId == dto.Id;
            }

            rows.Add(row);
        }

        Pagination.UpdateTotals(page.TotalCount, page.PageNumber);
        VisibleRows = rows;
        OnPropertyChanged(nameof(HasPaginationResults));
    }

    private void ApplyCapturedOnlyView()
    {
        var supplierFilterId = FilterBySelectedSupplier ? SelectedSupplier?.Id : null;
        var hasTerm = !string.IsNullOrWhiteSpace(SearchText);
        var normalizedTerm = hasTerm ? SearchTextNormalizer.Normalize(SearchText) : string.Empty;

        IEnumerable<PurchaseProductRowViewModel> query = _editedRows.Values.Where(r => r.IsCaptured);

        if (supplierFilterId.HasValue)
        {
            query = query.Where(r => r.SupplierId == supplierFilterId.Value);
        }

        if (hasTerm)
        {
            query = query.Where(r =>
                SearchTextNormalizer.Matches(r.Name, normalizedTerm) ||
                SearchTextNormalizer.Matches(r.RawBarcode, normalizedTerm) ||
                SearchTextNormalizer.Matches(r.CategoryName, normalizedTerm) ||
                SearchTextNormalizer.Matches(r.SupplierName, normalizedTerm));
        }

        var matched = query
            .OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(r => r.ProductId)
            .ToList();

        Pagination.UpdateTotals(matched.Count, Pagination.CurrentPage);
        var pageSize = Pagination.SelectedPageSizeOption.PageSize;
        var pageItems = pageSize is > 0
            ? matched.Skip((Pagination.CurrentPage - 1) * pageSize.Value).Take(pageSize.Value).ToList()
            : matched;

        VisibleRows = pageItems;
        OnPropertyChanged(nameof(HasPaginationResults));
    }

    private void CancelPendingPageLoad()
    {
        _pageLoadCts?.Cancel();
        _pageLoadCts?.Dispose();
        _pageLoadCts = null;
    }

    private void UpdateSummary()
    {
        var capturedCount = 0;
        decimal totalUnits = 0m;
        decimal grandTotal = 0m;

        foreach (var row in _editedRows.Values)
        {
            if (!row.IsCaptured)
            {
                continue;
            }

            capturedCount++;
            totalUnits += row.TotalReceivedQuantity;
            grandTotal += row.Subtotal;
        }

        CapturedItemsCount = capturedCount;
        TotalText = $"${PurchasePricingCalculator.RoundCurrency(grandTotal).ToString("N2", CultureInfo.InvariantCulture)}";
        SummaryText = capturedCount == 0
            ? "0 productos capturados"
            : $"{capturedCount} {(capturedCount == 1 ? "producto" : "productos")} · {totalUnits.ToString("0.####", CultureInfo.InvariantCulture)} u. a ingresar";
        OnPropertyChanged(nameof(OnlyCapturedChipText));
    }

    private void RefreshHelperPreview()
    {
        if (HelperRow is null)
        {
            HelperPreviewText = string.Empty;
            return;
        }

        var qty = HelperRow.ParsedQuantityOrZero;
        var validCost = TryParseNonNegativeDecimal(HelperCostText, out var cost);
        var validBonus = TryParseNonNegativeDecimal(HelperBonusQuantityText, out var bonus);

        if (!validCost || !validBonus)
        {
            HelperPreviewText = "Captura números válidos para ver la vista previa.";
            return;
        }

        var amounts = PurchasePricingCalculator.CalculateLine(qty, bonus, cost, HelperProrateBonus, 0m);
        HelperPreviewText = $"Entran {amounts.TotalReceivedQuantity.ToString("0.####", CultureInfo.InvariantCulture)} {HelperRow.UnitSymbol} al stock · Costo efectivo: ${amounts.EffectiveUnitCost.ToString("N2", CultureInfo.InvariantCulture)} · Subtotal: ${amounts.Subtotal.ToString("N2", CultureInfo.InvariantCulture)}";
    }

    private static bool TryParseNonNegativeDecimal(string? raw, out decimal value)
    {
        var text = (raw ?? string.Empty).Trim().Replace(',', '.');
        if (string.IsNullOrEmpty(text))
        {
            value = 0m;
            return true;
        }

        if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out value) && value >= 0m)
        {
            return true;
        }

        value = 0m;
        return false;
    }
}

public sealed partial class PurchaseProductRowViewModel : ObservableObject
{
    private readonly Action<PurchaseProductRowViewModel> _onChanged;
    private readonly Action<PurchaseProductRowViewModel> _onOpenHelper;
    private decimal _catalogPurchasePrice;
    private decimal _catalogSalePrice;
    private decimal _parsedQuantity;
    private bool _isQuantityValid;
    private decimal _parsedUnitCost;
    private bool _isUnitCostValid;
    private decimal _parsedSalePrice;
    private bool _isSalePriceValid;
    private decimal _cachedSubtotal;
    private bool _suppressNotifications;

    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    private string _barcodeDisplay = "—";

    [ObservableProperty]
    private string _unitSymbol = "pz";

    [ObservableProperty]
    private string _stockDisplay = "0 pz";

    [ObservableProperty]
    private string _minStockDisplay = "—";

    [ObservableProperty]
    private bool _isDeletedProduct;

    [ObservableProperty]
    private string _quantityText = string.Empty;

    [ObservableProperty]
    private string _unitCostText = "0.00";

    [ObservableProperty]
    private string _salePriceText = "0.00";

    [ObservableProperty]
    private decimal _bonusQuantity;

    [ObservableProperty]
    private bool _prorateBonusIntoCost = true;

    [ObservableProperty]
    private bool _isLastScanned;

    private PurchaseProductRowViewModel(
        Guid productId,
        string name,
        string? barcode,
        string unitSymbol,
        decimal currentStock,
        decimal? minStock,
        Guid? supplierId,
        string? categoryName,
        string? supplierName,
        bool isDeletedProduct,
        decimal initialQuantity,
        decimal initialBonus,
        bool initialProrate,
        decimal initialUnitCost,
        decimal initialSalePrice,
        decimal catalogPurchasePrice,
        decimal catalogSalePrice,
        Action<PurchaseProductRowViewModel> onChanged,
        Action<PurchaseProductRowViewModel> onOpenHelper)
    {
        ProductId = productId;
        _name = name;
        RawBarcode = string.IsNullOrWhiteSpace(barcode) ? null : barcode.Trim();
        _barcodeDisplay = RawBarcode ?? "—";
        _unitSymbol = unitSymbol;
        _stockDisplay = $"{currentStock.ToString("0.####", CultureInfo.InvariantCulture)} {unitSymbol}";
        _minStockDisplay = minStock.HasValue
            ? $"{minStock.Value.ToString("0.####", CultureInfo.InvariantCulture)} {unitSymbol}"
            : "—";
        SupplierId = supplierId;
        CategoryName = categoryName;
        SupplierName = supplierName;
        _isDeletedProduct = isDeletedProduct;
        _catalogPurchasePrice = PurchasePricingCalculator.RoundCurrency(catalogPurchasePrice);
        _catalogSalePrice = PurchasePricingCalculator.RoundCurrency(catalogSalePrice);
        _onChanged = onChanged;
        _onOpenHelper = onOpenHelper;

        _quantityText = initialQuantity > 0m
            ? initialQuantity.ToString("0.####", CultureInfo.InvariantCulture)
            : string.Empty;
        _unitCostText = initialUnitCost.ToString("0.00", CultureInfo.InvariantCulture);
        _salePriceText = initialSalePrice.ToString("0.00", CultureInfo.InvariantCulture);
        _bonusQuantity = initialBonus;
        _prorateBonusIntoCost = initialProrate;

        _isQuantityValid = TryParseNonNegative(_quantityText, out _parsedQuantity);
        _isUnitCostValid = TryParseNonNegative(_unitCostText, out _parsedUnitCost);
        _isSalePriceValid = TryParseNonNegative(_salePriceText, out _parsedSalePrice);
        RecalculateSubtotal();

        OpenHelperCommand = new RelayCommand(() => _onOpenHelper(this));
    }

    public static PurchaseProductRowViewModel FromCatalogProduct(
        PurchaseCatalogProductDto product,
        PurchaseDetailItemDto? existingDraftItem,
        Action<PurchaseProductRowViewModel> onChanged,
        Action<PurchaseProductRowViewModel> onOpenHelper)
        => new(
            productId: product.Id,
            name: product.Name,
            barcode: product.Barcode,
            unitSymbol: product.UnitSymbol,
            currentStock: product.CurrentStock,
            minStock: product.MinStock,
            supplierId: product.SupplierId,
            categoryName: product.CategoryName,
            supplierName: product.SupplierName,
            isDeletedProduct: false,
            initialQuantity: existingDraftItem?.Quantity ?? 0m,
            initialBonus: existingDraftItem?.BonusQuantity ?? 0m,
            initialProrate: existingDraftItem?.ProrateBonusIntoCost ?? true,
            initialUnitCost: existingDraftItem?.UnitCost ?? product.PurchasePrice ?? 0m,
            initialSalePrice: existingDraftItem?.SalePrice ?? product.SalePrice,
            catalogPurchasePrice: product.PurchasePrice ?? 0m,
            catalogSalePrice: product.SalePrice,
            onChanged: onChanged,
            onOpenHelper: onOpenHelper);

    public static PurchaseProductRowViewModel FromDeletedDraftItem(
        PurchaseDetailItemDto draftItem,
        Action<PurchaseProductRowViewModel> onChanged,
        Action<PurchaseProductRowViewModel> onOpenHelper)
        => new(
            productId: draftItem.ProductId,
            name: draftItem.ProductName,
            barcode: draftItem.BarcodeSnapshot,
            unitSymbol: draftItem.UnitSymbol,
            currentStock: 0m,
            minStock: null,
            supplierId: null,
            categoryName: null,
            supplierName: null,
            isDeletedProduct: true,
            initialQuantity: draftItem.Quantity,
            initialBonus: draftItem.BonusQuantity,
            initialProrate: draftItem.ProrateBonusIntoCost,
            initialUnitCost: draftItem.UnitCost,
            initialSalePrice: draftItem.SalePrice,
            catalogPurchasePrice: draftItem.UnitCost,
            catalogSalePrice: draftItem.SalePrice,
            onChanged: onChanged,
            onOpenHelper: onOpenHelper);

    public Guid ProductId { get; }

    public string? RawBarcode { get; private set; }

    public Guid? SupplierId { get; private set; }

    public string? CategoryName { get; private set; }

    public string? SupplierName { get; private set; }

    public IRelayCommand OpenHelperCommand { get; }

    public decimal ParsedQuantityOrZero => _parsedQuantity;

    public decimal ParsedUnitCostOrZero => _parsedUnitCost;

    public decimal ParsedSalePriceOrZero => _parsedSalePrice;

    public bool IsQuantityModified => _parsedQuantity > 0m;

    public bool IsUnitCostModified => PurchasePricingCalculator.RoundCurrency(_parsedUnitCost) != _catalogPurchasePrice;

    public bool IsSalePriceModified => PurchasePricingCalculator.RoundCurrency(_parsedSalePrice) != _catalogSalePrice;

    public bool IsCaptured => _parsedQuantity > 0m || BonusQuantity > 0m;

    public bool HasPersistentState =>
        IsCaptured ||
        IsUnitCostModified ||
        IsSalePriceModified ||
        !string.IsNullOrWhiteSpace(QuantityText) ||
        !_isUnitCostValid ||
        !_isSalePriceValid ||
        IsDeletedProduct;

    public bool IsBulkUnit => ProductUnitRules.IsBulkSymbol(UnitSymbol);

    public bool HasBonus => BonusQuantity > 0m;

    public string BonusBadgeText => $"+{BonusQuantity.ToString("0.####", CultureInfo.InvariantCulture)} reg.";

    public decimal TotalReceivedQuantity => PurchasePricingCalculator.RoundQuantity(_parsedQuantity + BonusQuantity);

    public decimal Subtotal => _cachedSubtotal;

    public string SubtotalText => $"${_cachedSubtotal.ToString("N2", CultureInfo.InvariantCulture)}";

    partial void OnQuantityTextChanged(string value)
    {
        _isQuantityValid = TryParseNonNegative(value, out _parsedQuantity);
        RecalculateSubtotal();

        if (_suppressNotifications)
        {
            return;
        }

        OnPropertyChanged(nameof(IsQuantityModified));
        OnPropertyChanged(nameof(IsCaptured));
        OnPropertyChanged(nameof(TotalReceivedQuantity));
        OnPropertyChanged(nameof(Subtotal));
        OnPropertyChanged(nameof(SubtotalText));
        _onChanged(this);
    }

    partial void OnUnitCostTextChanged(string value)
    {
        _isUnitCostValid = TryParseNonNegative(value, out _parsedUnitCost);
        RecalculateSubtotal();

        if (_suppressNotifications)
        {
            return;
        }

        OnPropertyChanged(nameof(IsUnitCostModified));
        OnPropertyChanged(nameof(Subtotal));
        OnPropertyChanged(nameof(SubtotalText));
        _onChanged(this);
    }

    partial void OnSalePriceTextChanged(string value)
    {
        _isSalePriceValid = TryParseNonNegative(value, out _parsedSalePrice);

        if (_suppressNotifications)
        {
            return;
        }

        OnPropertyChanged(nameof(IsSalePriceModified));
        _onChanged(this);
    }

    partial void OnBonusQuantityChanged(decimal value)
    {
        RecalculateSubtotal();

        if (_suppressNotifications)
        {
            return;
        }

        OnPropertyChanged(nameof(IsCaptured));
        OnPropertyChanged(nameof(HasBonus));
        OnPropertyChanged(nameof(BonusBadgeText));
        OnPropertyChanged(nameof(TotalReceivedQuantity));
        OnPropertyChanged(nameof(Subtotal));
        OnPropertyChanged(nameof(SubtotalText));
        _onChanged(this);
    }

    partial void OnProrateBonusIntoCostChanged(bool value)
    {
        RecalculateSubtotal();

        if (_suppressNotifications)
        {
            return;
        }

        OnPropertyChanged(nameof(Subtotal));
        OnPropertyChanged(nameof(SubtotalText));
        _onChanged(this);
    }

    public void ApplyHelperValues(decimal unitCost, decimal bonusQuantity, bool prorateBonusIntoCost)
    {
        UnitCostText = PurchasePricingCalculator.RoundCurrency(unitCost).ToString("0.00", CultureInfo.InvariantCulture);
        BonusQuantity = PurchasePricingCalculator.RoundQuantity(bonusQuantity);
        ProrateBonusIntoCost = prorateBonusIntoCost;
    }

    public void IncrementQuantityByOne() => AdjustQuantityBy(1m);

    public void AdjustQuantityBy(decimal delta, bool clearAtZero = false)
    {
        var next = PurchasePricingCalculator.RoundQuantity(_parsedQuantity + delta);
        if (next <= 0m)
        {
            QuantityText = clearAtZero ? string.Empty : "0";
            return;
        }

        QuantityText = next.ToString("0.####", CultureInfo.InvariantCulture);
    }

    public void RefreshFromCatalogSilent(PurchaseCatalogProductDto product)
    {
        _suppressNotifications = true;
        try
        {
            var wasCostModified = IsUnitCostModified;
            var wasSaleModified = IsSalePriceModified;

            Name = product.Name;
            RawBarcode = string.IsNullOrWhiteSpace(product.Barcode) ? null : product.Barcode.Trim();
            BarcodeDisplay = RawBarcode ?? "—";
            UnitSymbol = product.UnitSymbol;
            StockDisplay = $"{product.CurrentStock.ToString("0.####", CultureInfo.InvariantCulture)} {product.UnitSymbol}";
            MinStockDisplay = product.MinStock.HasValue
                ? $"{product.MinStock.Value.ToString("0.####", CultureInfo.InvariantCulture)} {product.UnitSymbol}"
                : "—";
            SupplierId = product.SupplierId;
            CategoryName = product.CategoryName;
            SupplierName = product.SupplierName;
            IsDeletedProduct = false;

            _catalogPurchasePrice = PurchasePricingCalculator.RoundCurrency(product.PurchasePrice ?? 0m);
            _catalogSalePrice = PurchasePricingCalculator.RoundCurrency(product.SalePrice);

            if (!wasCostModified)
            {
                UnitCostText = _catalogPurchasePrice.ToString("0.00", CultureInfo.InvariantCulture);
                _isUnitCostValid = TryParseNonNegative(UnitCostText, out _parsedUnitCost);
                RecalculateSubtotal();
            }

            if (!wasSaleModified)
            {
                SalePriceText = _catalogSalePrice.ToString("0.00", CultureInfo.InvariantCulture);
                _isSalePriceValid = TryParseNonNegative(SalePriceText, out _parsedSalePrice);
            }

            OnPropertyChanged(nameof(IsUnitCostModified));
            OnPropertyChanged(nameof(IsSalePriceModified));
            OnPropertyChanged(nameof(Subtotal));
            OnPropertyChanged(nameof(SubtotalText));
        }
        finally
        {
            _suppressNotifications = false;
        }
    }

    public void MarkDeletedFromCatalog() => IsDeletedProduct = true;

    public bool TryBuildSaveRequest(out SavePurchaseItemRequest? request, out string? errorMessage)
    {
        request = null;
        errorMessage = null;

        if (!_isQuantityValid)
        {
            errorMessage = "la cantidad comprada debe ser un número mayor o igual a cero.";
            return false;
        }

        if (_parsedQuantity <= 0m && BonusQuantity <= 0m)
        {
            return true;
        }

        if (!_isUnitCostValid)
        {
            errorMessage = "el precio de compra debe ser un número mayor o igual a cero.";
            return false;
        }

        if (!_isSalePriceValid)
        {
            errorMessage = "el precio de venta debe ser un número mayor o igual a cero.";
            return false;
        }

        request = new SavePurchaseItemRequest(
            ProductId: ProductId,
            Quantity: _parsedQuantity,
            BonusQuantity: BonusQuantity,
            ProrateBonusIntoCost: ProrateBonusIntoCost,
            UnitCost: _parsedUnitCost,
            SalePrice: _parsedSalePrice);
        return true;
    }

    private void RecalculateSubtotal()
    {
        _cachedSubtotal = PurchasePricingCalculator.CalculateLine(
            _parsedQuantity,
            BonusQuantity,
            _parsedUnitCost,
            ProrateBonusIntoCost,
            _parsedSalePrice).Subtotal;
    }

    private static bool TryParseNonNegative(string? raw, out decimal value)
    {
        var text = (raw ?? string.Empty).Trim().Replace(',', '.');
        if (string.IsNullOrEmpty(text))
        {
            value = 0m;
            return true;
        }

        if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out value) && value >= 0m)
        {
            return true;
        }

        value = 0m;
        return false;
    }
}
