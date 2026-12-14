using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Inventory;
using DinaryPOS.Application.Features.InventoryCounts.GetInventoryCountCatalog;
using DinaryPOS.Application.Features.InventoryCounts.GetInventoryCountDetail;
using DinaryPOS.Application.Features.InventoryCounts.SaveInventoryCount;
using DinaryPOS.Application.Features.Suppliers.GetSuppliers;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Controls;
using DinaryPOS.Desktop.Services;

namespace DinaryPOS.Desktop.Features.InventoryCounts;

public sealed record InventoryCountSupplierFilterOption(
    Guid? SupplierId,
    bool WithoutSupplierOnly,
    string Name)
{
    public override string ToString() => Name;
}

public sealed partial class InventoryCountCreateViewModel : PageViewModelBase, IScannerTableViewModel
{
    private static readonly InventoryCountSupplierFilterOption AllSuppliersOption =
        new(null, WithoutSupplierOnly: false, "Todos los proveedores");

    private static readonly InventoryCountSupplierFilterOption WithoutSupplierOption =
        new(null, WithoutSupplierOnly: true, "Sin proveedor");

    private readonly GetInventoryCountCatalogHandler _getCatalog;
    private readonly GetSuppliersHandler _getSuppliers;
    private readonly GetInventoryCountDetailHandler _getInventoryCountDetail;
    private readonly SaveInventoryCountHandler _saveInventoryCount;
    private readonly IToastService _toast;

    private readonly Dictionary<Guid, InventoryCountProductRowViewModel> _editedRows = [];
    private InventoryCountProductRowViewModel? _lastScannedRow;
    private InventoryCountProductRowViewModel? _scannerFocusedRow;
    private int _loadVersion;
    private int _pageLoadVersion;
    private CancellationTokenSource? _pageLoadCts;
    private int _hiddenNoticeVersion;
    private bool _hasLoadedOnce;
    private bool _suppressDirtyTracking;
    private bool _suppressFilterReload;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HeaderTitle))]
    private Guid? _editingInventoryCountId;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HeaderTitle))]
    private string? _editingFolioDisplay;

    [ObservableProperty]
    private InventoryCountSupplierFilterOption? _selectedSupplierFilter = AllSuppliersOption;

    [ObservableProperty]
    private bool _showOnlyCounted;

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
    private bool _isCompleteConfirmOpen;

    [ObservableProperty]
    private string _completeConfirmSummary = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanAutoSaveDraft))]
    [NotifyPropertyChangedFor(nameof(OnlyCountedChipText))]
    private int _countedItemsCount;

    [ObservableProperty]
    private string _summaryText = "0 productos contados";

    [ObservableProperty]
    private string _costDifferenceSummaryText = "Impacto costo: $0.00";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasVisibleRows))]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    [NotifyPropertyChangedFor(nameof(HasPaginationResults))]
    private IReadOnlyList<InventoryCountProductRowViewModel> _visibleRows = [];

    public InventoryCountCreateViewModel(
        GetInventoryCountCatalogHandler getCatalog,
        GetSuppliersHandler getSuppliers,
        GetInventoryCountDetailHandler getInventoryCountDetail,
        SaveInventoryCountHandler saveInventoryCount,
        IToastService toast)
    {
        _getCatalog = getCatalog;
        _getSuppliers = getSuppliers;
        _getInventoryCountDetail = getInventoryCountDetail;
        _saveInventoryCount = saveInventoryCount;
        _toast = toast;
        Pagination = new PaginationStateViewModel(() => _ = LoadPageFromPaginationAsync(), defaultPageSize: 25);
    }

    public PaginationStateViewModel Pagination { get; }

    public override string ModuleKey => "inventory-counts-create";

    public override string Title => "Nuevo inventario";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.InventoryCount;

    public override string StatusLabel => "Activo";

    public string HeaderTitle => EditingInventoryCountId.HasValue && !string.IsNullOrWhiteSpace(EditingFolioDisplay)
        ? $"Editar borrador {EditingFolioDisplay}"
        : "Nuevo inventario";

    public ObservableCollection<InventoryCountSupplierFilterOption> SupplierFilterOptions { get; } =
    [
        AllSuppliersOption,
        WithoutSupplierOption,
    ];

    public bool HasVisibleRows => VisibleRows.Count > 0;

    public bool IsScannerFocusedView => _scannerFocusedRow is not null;

    public bool HasPaginationResults => !IsScannerFocusedView && Pagination.TotalCount > 0;

    public bool IsEmpty => !IsLoading && VisibleRows.Count == 0;

    public bool CanSave => !IsSaving;

    public bool CanAutoSaveDraft => HasUnsavedChanges && CountedItemsCount > 0 && !IsSaving;

    public string OnlyCountedChipText => $"Solo contados ({CountedItemsCount})";

    public bool IsManualSearchMode => !IsBarcodeScannerMode;

    public string SearchModeIconData => IsBarcodeScannerMode ? AppIcons.Barcode : AppIcons.Search;

    public string SearchPlaceholderText => IsBarcodeScannerMode
        ? "Listo para escanear..."
        : "Buscar por nombre o código (F2)...";

    public string SearchModeToolTip => IsBarcodeScannerMode
        ? "Modo escáner activo: lectura automática sin escritura manual (clic para volver a búsqueda manual)"
        : "Modo búsqueda manual (clic para cambiar a escáner de código de barras)";

    public bool HasHiddenScanNotice => !string.IsNullOrWhiteSpace(HiddenScanNotice);

    public bool HasOpenModal => IsUnsavedBackConfirmOpen || IsCompleteConfirmOpen;

    public bool CanAdjustLastScanned => _lastScannedRow is not null && !_lastScannedRow.IsDeletedProduct;

    public event EventHandler? BackRequested;

    public event EventHandler<SavedInventoryCountDto>? CountSavedAsDraft;

    public event EventHandler<SavedInventoryCountDto>? CountCompleted;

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

    partial void OnSelectedSupplierFilterChanged(InventoryCountSupplierFilterOption? value)
    {
        if (!_suppressFilterReload)
        {
            ClearScannerFocusedRow();
            Pagination.ResetToFirstPage();
            _ = LoadCurrentViewAsync();
        }
    }

    partial void OnShowOnlyCountedChanged(bool value)
    {
        if (!_suppressFilterReload)
        {
            ClearScannerFocusedRow();
            Pagination.ResetToFirstPage();
            _ = LoadCurrentViewAsync();
        }
    }

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(IsEmpty));

    partial void OnNotesChanged(string value) => MarkDirty();

    public Task LoadNewAsync() => LoadFormAsync(null);

    public Task LoadDraftAsync(Guid inventoryCountId) => LoadFormAsync(inventoryCountId);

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

    private async Task LoadFormAsync(Guid? draftInventoryCountId)
    {
        var version = ++_loadVersion;
        CancelPendingPageLoad();
        IsLoading = true;
        IsBarcodeScannerMode = false;
        ClearHiddenScanNotice();
        ClearScannerFocusedRow();
        ClearLastScannedRow();
        IsUnsavedBackConfirmOpen = false;
        IsCompleteConfirmOpen = false;

        try
        {
            var suppliersTask = _getSuppliers.HandleAsync(new SupplierFilter());
            var draftTask = draftInventoryCountId.HasValue
                ? _getInventoryCountDetail.HandleAsync(draftInventoryCountId.Value)
                : Task.FromResult<InventoryCountDetailDto?>(null);

            await Task.WhenAll(suppliersTask, draftTask);

            if (version != _loadVersion)
            {
                return;
            }

            var suppliers = await suppliersTask;
            var draft = await draftTask;

            if (draftInventoryCountId.HasValue && draft is null)
            {
                _toast.ShowError("No se encontró el borrador seleccionado.");
                BackRequested?.Invoke(this, EventArgs.Empty);
                return;
            }

            IReadOnlyDictionary<Guid, InventoryCountCatalogProductDto> liveDraftProducts =
                draft is { Items.Count: > 0 }
                    ? await _getCatalog.GetByIdsAsync(draft.Items.Select(i => i.ProductId).Distinct().ToList())
                    : new Dictionary<Guid, InventoryCountCatalogProductDto>();

            if (version != _loadVersion)
            {
                return;
            }

            _suppressDirtyTracking = true;
            _suppressFilterReload = true;
            try
            {
                RebuildSupplierOptions(suppliers, preserveSelection: false);

                EditingInventoryCountId = draft?.Id;
                EditingFolioDisplay = draft?.FolioDisplay;
                Notes = draft?.Notes ?? string.Empty;
                ShowOnlyCounted = draft is not null;
                SearchText = string.Empty;

                _editedRows.Clear();
                if (draft is not null)
                {
                    foreach (var item in draft.Items)
                    {
                        var row = liveDraftProducts.TryGetValue(item.ProductId, out var liveProduct)
                            ? InventoryCountProductRowViewModel.FromCatalogProduct(
                                liveProduct,
                                item,
                                onChanged: OnRowEdited)
                            : InventoryCountProductRowViewModel.FromDeletedDraftItem(
                                item,
                                onChanged: OnRowEdited);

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
    /// from POS or Catalog without wiping out captured physical counts.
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
            RebuildSupplierOptions(suppliers, preserveSelection: true);

            foreach (var (productId, row) in _editedRows.ToList())
            {
                if (liveById.TryGetValue(productId, out var liveProduct))
                {
                    row.RefreshFromCatalogSilent(liveProduct);
                }
                else if (row.IsCountedOrDraftText)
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

        var itemsToSave = new List<SaveInventoryCountItemRequest>();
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
            var result = await _saveInventoryCount.HandleAsync(new SaveInventoryCountRequest(
                InventoryCountId: EditingInventoryCountId,
                Notes: Notes,
                CompleteNow: false,
                Items: itemsToSave));

            if (result.IsSuccess)
            {
                EditingInventoryCountId = result.Value.InventoryCountId;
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

        InventoryCountProductRowViewModel row;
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
            row = InventoryCountProductRowViewModel.FromCatalogProduct(
                product,
                existingDraftItem: null,
                onChanged: OnRowEdited);
        }

        row.IncrementCountByOne();
        SetLastScannedRow(row);
        SetScannerFocusedRow(row);

        if (!MatchesSelectedSupplierFilter(row))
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
        if (IsUnsavedBackConfirmOpen)
        {
            CancelLeave();
            return true;
        }

        if (IsCompleteConfirmOpen)
        {
            CancelCompleteConfirm();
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
        if (isIncrement)
        {
            var current = _lastScannedRow.TryGetValidCountedQuantity(out var value) ? value : 0m;
            _lastScannedRow.SetCount(current + step);
        }
        else
        {
            if (!_lastScannedRow.TryGetValidCountedQuantity(out var current))
            {
                return;
            }

            if (current == 0m)
            {
                _lastScannedRow.ClearCount();
            }
            else
            {
                var next = Math.Round(current - step, 4, MidpointRounding.AwayFromZero);
                _lastScannedRow.SetCount(next <= 0m ? 0m : next);
            }
        }

        if (!IsScannerFocusedView && ShowOnlyCounted)
        {
            ApplyCountedOnlyView();
        }

        if (!_lastScannedRow.HasCountText)
        {
            ClearHiddenScanNotice();
            return;
        }

        if (!MatchesSelectedSupplierFilter(_lastScannedRow))
        {
            var sign = isIncrement ? "+" : "−";
            ShowHiddenScanNotice(BuildHiddenScanNotice(_lastScannedRow, $"{sign}{step.ToString("0.####", CultureInfo.InvariantCulture)}"));
        }
        else
        {
            ClearHiddenScanNotice();
        }
    }

    private bool MatchesSelectedSupplierFilter(InventoryCountProductRowViewModel row)
    {
        var filter = SelectedSupplierFilter;
        if (filter is null)
        {
            return true;
        }

        if (filter.WithoutSupplierOnly)
        {
            return !row.SupplierId.HasValue;
        }

        if (filter.SupplierId.HasValue)
        {
            return row.SupplierId == filter.SupplierId.Value;
        }

        return true;
    }

    private static string BuildHiddenScanNotice(InventoryCountProductRowViewModel row, string deltaLabel)
        => $"{deltaLabel} a {row.Name} ({row.ParsedCountOrZero.ToString("0.####", CultureInfo.InvariantCulture)} {row.UnitSymbol}) — fuera del filtro de proveedor";

    private void SetScannerFocusedRow(InventoryCountProductRowViewModel row)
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

    private void SetLastScannedRow(InventoryCountProductRowViewModel row)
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
        if (HasUnsavedChanges && CountedItemsCount > 0)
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
    private void ToggleOnlyCounted() => ShowOnlyCounted = !ShowOnlyCounted;

    [RelayCommand]
    private Task SaveDraftAsync() => SaveAsync(completeNow: false);

    [RelayCommand]
    private void RequestComplete()
    {
        if (IsSaving)
        {
            return;
        }

        if (!TryCollectValidatedItems(out var itemsToSave, out var deletedNames))
        {
            return;
        }

        if (deletedNames.Count > 0)
        {
            _toast.ShowError($"Quita el conteo de productos eliminados antes de concluir: {string.Join(", ", deletedNames)}.");
            return;
        }

        var stats = ComputeSummaryStats();
        CompleteConfirmSummary =
            $"Se actualizará la existencia de {itemsToSave.Count} {(itemsToSave.Count == 1 ? "producto contado" : "productos contados")} " +
            $"(con {stats.AdjustedCount} {(stats.AdjustedCount == 1 ? "ajuste" : "ajustes")}).{Environment.NewLine}" +
            $"Sobrante: +{InventoryCountFormatting.FormatQuantity(stats.OverageUnits)} u. · " +
            $"Faltante: -{InventoryCountFormatting.FormatQuantity(stats.ShortageUnits)} u. · " +
            $"Impacto en costo: {InventoryCountFormatting.FormatSignedCurrency(stats.CostDifference)}.{Environment.NewLine}{Environment.NewLine}" +
            "Los productos con Conteo vacío conservarán su stock actual. Esta operación solo actualiza existencias y el valor del inventario; no modifica Reporte de Ventas ni Utilidad mensual.";

        IsCompleteConfirmOpen = true;
    }

    [RelayCommand]
    private void CancelCompleteConfirm() => IsCompleteConfirmOpen = false;

    [RelayCommand]
    private Task ConfirmCompleteAsync()
    {
        IsCompleteConfirmOpen = false;
        return SaveAsync(completeNow: true);
    }

    private bool TryCollectValidatedItems(
        out List<SaveInventoryCountItemRequest> itemsToSave,
        out List<string> deletedNames)
    {
        itemsToSave = [];
        deletedNames = [];

        foreach (var row in _editedRows.Values)
        {
            if (!row.TryBuildSaveRequest(out var itemRequest, out var errorMessage))
            {
                _toast.ShowError($"{row.Name}: {errorMessage}");
                return false;
            }

            if (itemRequest is not null)
            {
                if (row.IsDeletedProduct)
                {
                    deletedNames.Add(row.Name);
                }

                itemsToSave.Add(itemRequest);
            }
        }

        if (itemsToSave.Count == 0)
        {
            _toast.ShowError("Captura el conteo físico de al menos un producto (puede ser 0 si no hay existencia).");
            return false;
        }

        return true;
    }

    private async Task SaveAsync(bool completeNow)
    {
        if (IsSaving)
        {
            return;
        }

        if (!TryCollectValidatedItems(out var itemsToSave, out var deletedNames))
        {
            return;
        }

        if (completeNow && deletedNames.Count > 0)
        {
            _toast.ShowError($"Quita el conteo de productos eliminados antes de concluir: {string.Join(", ", deletedNames)}.");
            return;
        }

        IsSaving = true;
        try
        {
            var result = await _saveInventoryCount.HandleAsync(new SaveInventoryCountRequest(
                InventoryCountId: EditingInventoryCountId,
                Notes: Notes,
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
                _toast.ShowSuccess($"Inventario {result.Value.FolioDisplay} concluido. Se actualizaron {result.Value.ItemsCount} producto(s).");
                CountCompleted?.Invoke(this, result.Value);
            }
            else
            {
                _toast.ShowSuccess($"Inventario guardado en borrador ({result.Value.FolioDisplay}).");
                CountSavedAsDraft?.Invoke(this, result.Value);
            }
        }
        finally
        {
            IsSaving = false;
        }
    }

    private void RebuildSupplierOptions(IReadOnlyList<SupplierListItemDto> suppliers, bool preserveSelection)
    {
        var previousSupplierId = preserveSelection ? SelectedSupplierFilter?.SupplierId : null;
        var previousWithoutSupplier = preserveSelection && SelectedSupplierFilter?.WithoutSupplierOnly == true;

        SupplierFilterOptions.Clear();
        SupplierFilterOptions.Add(AllSuppliersOption);
        SupplierFilterOptions.Add(WithoutSupplierOption);

        foreach (var supplier in suppliers)
        {
            SupplierFilterOptions.Add(new InventoryCountSupplierFilterOption(
                SupplierId: supplier.Id,
                WithoutSupplierOnly: false,
                Name: supplier.Name));
        }

        if (previousWithoutSupplier)
        {
            SelectedSupplierFilter = WithoutSupplierOption;
        }
        else if (previousSupplierId.HasValue)
        {
            SelectedSupplierFilter = SupplierFilterOptions.FirstOrDefault(o => o.SupplierId == previousSupplierId.Value)
                ?? AllSuppliersOption;
        }
        else
        {
            SelectedSupplierFilter = AllSuppliersOption;
        }
    }

    private void OnRowEdited(InventoryCountProductRowViewModel row)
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
        if (ShowOnlyCounted && !IsScannerFocusedView)
        {
            ApplyCountedOnlyView();
        }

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
        if (ShowOnlyCounted)
        {
            ApplyCountedOnlyView();
            return;
        }

        var supplierFilter = SelectedSupplierFilter;
        var filter = new InventoryCountCatalogFilter(
            SearchText: string.IsNullOrWhiteSpace(SearchText) ? null : SearchText,
            SupplierId: supplierFilter?.WithoutSupplierOnly == true ? null : supplierFilter?.SupplierId,
            WithoutSupplierOnly: supplierFilter?.WithoutSupplierOnly == true);

        PagedResult<InventoryCountCatalogProductDto> page;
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

        var rows = new List<InventoryCountProductRowViewModel>(page.Items.Count);
        foreach (var dto in page.Items)
        {
            InventoryCountProductRowViewModel row;
            if (_editedRows.TryGetValue(dto.Id, out var edited))
            {
                edited.RefreshFromCatalogSilent(dto);
                row = edited;
            }
            else
            {
                row = InventoryCountProductRowViewModel.FromCatalogProduct(
                    dto,
                    existingDraftItem: null,
                    onChanged: OnRowEdited);
                row.IsLastScanned = _lastScannedRow?.ProductId == dto.Id;
            }

            rows.Add(row);
        }

        Pagination.UpdateTotals(page.TotalCount, page.PageNumber);
        VisibleRows = rows;
        OnPropertyChanged(nameof(HasPaginationResults));
    }

    private void ApplyCountedOnlyView()
    {
        var supplierFilter = SelectedSupplierFilter;
        var hasTerm = !string.IsNullOrWhiteSpace(SearchText);
        var normalizedTerm = hasTerm ? SearchTextNormalizer.Normalize(SearchText) : string.Empty;

        IEnumerable<InventoryCountProductRowViewModel> query = _editedRows.Values.Where(r => r.IsCounted);

        if (supplierFilter is not null)
        {
            if (supplierFilter.WithoutSupplierOnly)
            {
                query = query.Where(r => !r.SupplierId.HasValue);
            }
            else if (supplierFilter.SupplierId.HasValue)
            {
                query = query.Where(r => r.SupplierId == supplierFilter.SupplierId.Value);
            }
        }

        if (hasTerm)
        {
            query = query.Where(r =>
                SearchTextNormalizer.Matches(r.Name, normalizedTerm) ||
                SearchTextNormalizer.Matches(r.RawBarcode, normalizedTerm) ||
                SearchTextNormalizer.Matches(r.SupplierDisplay, normalizedTerm) ||
                SearchTextNormalizer.Matches(r.CategoryName, normalizedTerm));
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
        var stats = ComputeSummaryStats();
        CountedItemsCount = stats.CountedCount;

        if (stats.CountedCount == 0)
        {
            SummaryText = "0 productos contados";
            CostDifferenceSummaryText = "Impacto costo: $0.00";
            return;
        }

        var prodWord = stats.CountedCount == 1 ? "producto contado" : "productos contados";
        SummaryText = $"{stats.CountedCount} {prodWord} · Sobrante: +{InventoryCountFormatting.FormatQuantity(stats.OverageUnits)} · Faltante: -{InventoryCountFormatting.FormatQuantity(stats.ShortageUnits)}";
        CostDifferenceSummaryText = $"Impacto costo: {InventoryCountFormatting.FormatSignedCurrency(stats.CostDifference)}";
    }

    private (int CountedCount, int AdjustedCount, decimal OverageUnits, decimal ShortageUnits, decimal CostDifference) ComputeSummaryStats()
    {
        var countedCount = 0;
        var adjustedCount = 0;
        var overage = 0m;
        var shortage = 0m;
        var costDiff = 0m;

        foreach (var row in _editedRows.Values)
        {
            if (!row.TryGetValidCountedQuantity(out var counted))
            {
                continue;
            }

            countedCount++;
            var diff = counted - row.CurrentStock;
            if (diff != 0m)
            {
                adjustedCount++;
            }

            if (diff > 0m)
            {
                overage += diff;
            }
            else if (diff < 0m)
            {
                shortage += Math.Abs(diff);
            }

            if (row.PurchasePrice.HasValue)
            {
                costDiff += Math.Round(diff * row.PurchasePrice.Value, 2, MidpointRounding.AwayFromZero);
            }
        }

        return (
            countedCount,
            adjustedCount,
            Math.Round(overage, 4, MidpointRounding.AwayFromZero),
            Math.Round(shortage, 4, MidpointRounding.AwayFromZero),
            Math.Round(costDiff, 2, MidpointRounding.AwayFromZero));
    }
}

public sealed partial class InventoryCountProductRowViewModel : ObservableObject
{
    private readonly Action<InventoryCountProductRowViewModel> _onChanged;
    private decimal _parsedCount;
    private bool _hasValidCount;
    private decimal? _cachedDifference;
    private bool _suppressNotifications;

    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    private string _barcodeDisplay = "—";

    [ObservableProperty]
    private string _supplierDisplay = "Sin proveedor";

    [ObservableProperty]
    private string _unitSymbol = "pz";

    [ObservableProperty]
    private decimal _currentStock;

    [ObservableProperty]
    private string _stockDisplay = "0 pz";

    [ObservableProperty]
    private bool _isDeletedProduct;

    [ObservableProperty]
    private string _countText = string.Empty;

    [ObservableProperty]
    private bool _isLastScanned;

    private InventoryCountProductRowViewModel(
        Guid productId,
        string name,
        string? barcode,
        string unitSymbol,
        decimal currentStock,
        Guid? supplierId,
        string? categoryName,
        string? supplierName,
        decimal? purchasePrice,
        bool isDeletedProduct,
        decimal? initialCountedQuantity,
        Action<InventoryCountProductRowViewModel> onChanged)
    {
        ProductId = productId;
        _name = name;
        RawBarcode = string.IsNullOrWhiteSpace(barcode) ? null : barcode.Trim();
        _barcodeDisplay = RawBarcode ?? "—";
        _unitSymbol = unitSymbol;
        _currentStock = currentStock;
        _stockDisplay = $"{currentStock.ToString("0.####", CultureInfo.InvariantCulture)} {unitSymbol}";
        SupplierId = supplierId;
        CategoryName = categoryName;
        _supplierDisplay = string.IsNullOrWhiteSpace(supplierName) ? "Sin proveedor" : supplierName.Trim();
        PurchasePrice = purchasePrice;
        _isDeletedProduct = isDeletedProduct;
        _onChanged = onChanged;
        _countText = initialCountedQuantity.HasValue
            ? initialCountedQuantity.Value.ToString("0.####", CultureInfo.InvariantCulture)
            : string.Empty;

        UpdateCachedCount();
        ClearCountCommand = new RelayCommand(() => CountText = string.Empty);
    }

    public static InventoryCountProductRowViewModel FromCatalogProduct(
        InventoryCountCatalogProductDto product,
        InventoryCountDetailItemDto? existingDraftItem,
        Action<InventoryCountProductRowViewModel> onChanged)
        => new(
            productId: product.Id,
            name: product.Name,
            barcode: product.Barcode,
            unitSymbol: product.UnitSymbol,
            currentStock: product.CurrentStock,
            supplierId: product.SupplierId,
            categoryName: product.CategoryName,
            supplierName: product.SupplierName,
            purchasePrice: product.PurchasePrice,
            isDeletedProduct: false,
            initialCountedQuantity: existingDraftItem?.CountedQuantity,
            onChanged: onChanged);

    public static InventoryCountProductRowViewModel FromDeletedDraftItem(
        InventoryCountDetailItemDto draftItem,
        Action<InventoryCountProductRowViewModel> onChanged)
        => new(
            productId: draftItem.ProductId,
            name: draftItem.ProductName,
            barcode: draftItem.BarcodeSnapshot,
            unitSymbol: draftItem.UnitSymbol,
            currentStock: draftItem.PreviousStockSnapshot,
            supplierId: null,
            categoryName: null,
            supplierName: draftItem.SupplierNameSnapshot,
            purchasePrice: draftItem.UnitCostSnapshot,
            isDeletedProduct: true,
            initialCountedQuantity: draftItem.CountedQuantity,
            onChanged: onChanged);

    public Guid ProductId { get; }

    public string? RawBarcode { get; private set; }

    public Guid? SupplierId { get; private set; }

    public string? CategoryName { get; private set; }

    public decimal? PurchasePrice { get; private set; }

    public IRelayCommand ClearCountCommand { get; }

    public bool HasCountText => !string.IsNullOrWhiteSpace(CountText);

    public bool IsCounted => _hasValidCount;

    public bool IsBulkUnit => ProductUnitRules.IsBulkSymbol(UnitSymbol);

    public bool IsCountedOrDraftText => !string.IsNullOrWhiteSpace(CountText);

    public bool HasPersistentState => HasCountText || IsDeletedProduct;

    public decimal ParsedCountOrZero => _hasValidCount ? _parsedCount : 0m;

    public decimal? Difference => _cachedDifference;

    public bool HasPositiveDifference => _cachedDifference is > 0m;

    public bool HasNegativeDifference => _cachedDifference is < 0m;

    public bool HasZeroOrEmptyDifference => !HasPositiveDifference && !HasNegativeDifference;

    public string DifferenceText
    {
        get
        {
            if (!_hasValidCount)
            {
                return HasCountText ? "Inválido" : "—";
            }

            return InventoryCountFormatting.FormatSignedUnits(_cachedDifference ?? 0m);
        }
    }

    partial void OnCountTextChanged(string value)
    {
        UpdateCachedCount();
        if (_suppressNotifications)
        {
            return;
        }

        NotifyRowComputedChanged();
        _onChanged(this);
    }

    public void IncrementCountByOne()
    {
        var current = _hasValidCount ? _parsedCount : 0m;
        SetCount(current + 1m);
    }

    public void SetCount(decimal value)
    {
        var rounded = Math.Round(Math.Max(0m, value), 4, MidpointRounding.AwayFromZero);
        CountText = rounded.ToString("0.####", CultureInfo.InvariantCulture);
    }

    public void ClearCount() => CountText = string.Empty;

    public void RefreshFromCatalogSilent(InventoryCountCatalogProductDto product)
    {
        _suppressNotifications = true;
        try
        {
            Name = product.Name;
            RawBarcode = string.IsNullOrWhiteSpace(product.Barcode) ? null : product.Barcode.Trim();
            BarcodeDisplay = RawBarcode ?? "—";
            UnitSymbol = product.UnitSymbol;
            CurrentStock = product.CurrentStock;
            StockDisplay = $"{product.CurrentStock.ToString("0.####", CultureInfo.InvariantCulture)} {product.UnitSymbol}";
            SupplierId = product.SupplierId;
            CategoryName = product.CategoryName;
            SupplierDisplay = string.IsNullOrWhiteSpace(product.SupplierName) ? "Sin proveedor" : product.SupplierName.Trim();
            PurchasePrice = product.PurchasePrice;
            IsDeletedProduct = false;

            UpdateCachedCount();
            NotifyRowComputedChanged();
        }
        finally
        {
            _suppressNotifications = false;
        }
    }

    public void MarkDeletedFromCatalog() => IsDeletedProduct = true;

    public bool TryGetValidCountedQuantity(out decimal value)
    {
        value = _parsedCount;
        return _hasValidCount;
    }

    public bool TryBuildSaveRequest(out SaveInventoryCountItemRequest? request, out string? errorMessage)
    {
        request = null;
        errorMessage = null;

        if (!HasCountText)
        {
            // Empty = ignored (preserves existing stock)
            return true;
        }

        if (!_hasValidCount)
        {
            errorMessage = "el conteo físico debe ser un número mayor o igual a cero.";
            return false;
        }

        request = new SaveInventoryCountItemRequest(
            ProductId: ProductId,
            CountedQuantity: _parsedCount);
        return true;
    }

    private void UpdateCachedCount()
    {
        var text = (CountText ?? string.Empty).Trim().Replace(',', '.');
        if (string.IsNullOrEmpty(text))
        {
            _parsedCount = 0m;
            _hasValidCount = false;
            _cachedDifference = null;
            return;
        }

        if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) && parsed >= 0m)
        {
            _parsedCount = parsed;
            _hasValidCount = true;
            _cachedDifference = Math.Round(parsed - CurrentStock, 4, MidpointRounding.AwayFromZero);
            return;
        }

        _parsedCount = 0m;
        _hasValidCount = false;
        _cachedDifference = null;
    }

    private void NotifyRowComputedChanged()
    {
        OnPropertyChanged(nameof(HasCountText));
        OnPropertyChanged(nameof(IsCounted));
        OnPropertyChanged(nameof(Difference));
        OnPropertyChanged(nameof(HasPositiveDifference));
        OnPropertyChanged(nameof(HasNegativeDifference));
        OnPropertyChanged(nameof(HasZeroOrEmptyDifference));
        OnPropertyChanged(nameof(DifferenceText));
    }
}
