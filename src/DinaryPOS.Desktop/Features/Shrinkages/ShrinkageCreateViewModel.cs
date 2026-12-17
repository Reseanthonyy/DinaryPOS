using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Inventory;
using DinaryPOS.Application.Features.Shrinkages.GetShrinkageCatalog;
using DinaryPOS.Application.Features.Shrinkages.GetShrinkageDetail;
using DinaryPOS.Application.Features.Shrinkages.SaveShrinkage;
using DinaryPOS.Application.Features.Suppliers.GetSuppliers;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Controls;
using DinaryPOS.Desktop.Services;

namespace DinaryPOS.Desktop.Features.Shrinkages;

public sealed record ShrinkageSupplierFilterOption(
    Guid? SupplierId,
    bool WithoutSupplierOnly,
    string Name)
{
    public override string ToString() => Name;
}

public sealed partial class ShrinkageCreateViewModel : PageViewModelBase, IScannerTableViewModel
{
    private static readonly ShrinkageSupplierFilterOption AllSuppliersOption =
        new(null, WithoutSupplierOnly: false, "Todos los proveedores");

    private static readonly ShrinkageSupplierFilterOption WithoutSupplierOption =
        new(null, WithoutSupplierOnly: true, "Sin proveedor");

    private readonly GetShrinkageCatalogHandler _getCatalog;
    private readonly GetSuppliersHandler _getSuppliers;
    private readonly GetShrinkageDetailHandler _getShrinkageDetail;
    private readonly SaveShrinkageHandler _saveShrinkage;
    private readonly IToastService _toast;

    private readonly Dictionary<Guid, ShrinkageProductRowViewModel> _editedRows = [];
    private ShrinkageProductRowViewModel? _lastScannedRow;
    private ShrinkageProductRowViewModel? _scannerFocusedRow;
    private int _loadVersion;
    private int _pageLoadVersion;
    private CancellationTokenSource? _pageLoadCts;
    private int _hiddenNoticeVersion;
    private bool _hasLoadedOnce;
    private bool _suppressDirtyTracking;
    private bool _suppressFilterReload;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HeaderTitle))]
    private Guid? _editingShrinkageId;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HeaderTitle))]
    private string? _editingFolioDisplay;

    [ObservableProperty]
    private ShrinkageSupplierFilterOption? _selectedSupplierFilter = AllSuppliersOption;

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
    [NotifyPropertyChangedFor(nameof(OnlyCapturedChipText))]
    private int _capturedItemsCount;

    [ObservableProperty]
    private string _summaryText = "0 productos capturados";

    [ObservableProperty]
    private string _costSummaryText = "Costo estimado: $0.00";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasVisibleRows))]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    [NotifyPropertyChangedFor(nameof(HasPaginationResults))]
    private IReadOnlyList<ShrinkageProductRowViewModel> _visibleRows = [];

    public ShrinkageCreateViewModel(
        GetShrinkageCatalogHandler getCatalog,
        GetSuppliersHandler getSuppliers,
        GetShrinkageDetailHandler getShrinkageDetail,
        SaveShrinkageHandler saveShrinkage,
        IToastService toast)
    {
        _getCatalog = getCatalog;
        _getSuppliers = getSuppliers;
        _getShrinkageDetail = getShrinkageDetail;
        _saveShrinkage = saveShrinkage;
        _toast = toast;
        Pagination = new PaginationStateViewModel(() => _ = LoadPageFromPaginationAsync(), defaultPageSize: 25);
    }

    public PaginationStateViewModel Pagination { get; }

    public override string ModuleKey => "shrinkages-create";

    public override string Title => "Nueva merma";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.Shrinkage;

    public override string StatusLabel => "Activo";

    public string HeaderTitle => EditingShrinkageId.HasValue && !string.IsNullOrWhiteSpace(EditingFolioDisplay)
        ? $"Editar merma {EditingFolioDisplay}"
        : "Nueva merma";

    public ObservableCollection<ShrinkageSupplierFilterOption> SupplierFilterOptions { get; } =
    [
        AllSuppliersOption,
        WithoutSupplierOption,
    ];

    public bool HasVisibleRows => VisibleRows.Count > 0;

    public bool IsScannerFocusedView => _scannerFocusedRow is not null;

    public bool HasPaginationResults => !IsScannerFocusedView && Pagination.TotalCount > 0;

    public bool IsEmpty => !IsLoading && VisibleRows.Count == 0;

    public bool CanSave => !IsSaving;

    public bool CanAutoSaveDraft => HasUnsavedChanges && CapturedItemsCount > 0 && !IsSaving;

    public string OnlyCapturedChipText => $"Solo capturados ({CapturedItemsCount})";

    public bool IsManualSearchMode => !IsBarcodeScannerMode;

    public string SearchModeIconData => IsBarcodeScannerMode ? AppIcons.Barcode : AppIcons.Search;

    public string SearchPlaceholderText => IsBarcodeScannerMode
        ? "Listo para escanear..."
        : "Buscar por nombre, código o proveedor (F2)...";

    public string SearchModeToolTip => IsBarcodeScannerMode
        ? "Modo escáner activo: lectura automática sin escritura manual (clic para volver a búsqueda manual)"
        : "Modo búsqueda manual (clic para cambiar a escáner de código de barras)";

    public bool HasHiddenScanNotice => !string.IsNullOrWhiteSpace(HiddenScanNotice);

    public bool HasOpenModal => IsUnsavedBackConfirmOpen || IsCompleteConfirmOpen;

    public bool CanAdjustLastScanned => _lastScannedRow is not null && !_lastScannedRow.IsDeletedProduct;

    public event EventHandler? BackRequested;

    public event EventHandler<SavedShrinkageDto>? ShrinkageSavedAsDraft;

    public event EventHandler<SavedShrinkageDto>? ShrinkageCompleted;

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

    partial void OnSelectedSupplierFilterChanged(ShrinkageSupplierFilterOption? value)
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

    partial void OnNotesChanged(string value) => MarkDirty();

    public Task LoadNewAsync() => LoadFormAsync(null);

    public Task LoadDraftAsync(Guid shrinkageId) => LoadFormAsync(shrinkageId);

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

    private async Task LoadFormAsync(Guid? draftShrinkageId)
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
            var draftTask = draftShrinkageId.HasValue
                ? _getShrinkageDetail.HandleAsync(draftShrinkageId.Value)
                : Task.FromResult<ShrinkageDetailDto?>(null);

            await Task.WhenAll(suppliersTask, draftTask);

            if (version != _loadVersion)
            {
                return;
            }

            var suppliers = await suppliersTask;
            var draft = await draftTask;

            if (draftShrinkageId.HasValue && draft is null)
            {
                _toast.ShowError("No se encontró el borrador seleccionado.");
                BackRequested?.Invoke(this, EventArgs.Empty);
                return;
            }

            IReadOnlyDictionary<Guid, ShrinkageCatalogProductDto> liveDraftProducts =
                draft is { Items.Count: > 0 }
                    ? await _getCatalog.GetByIdsAsync(draft.Items.Select(i => i.ProductId).Distinct().ToList())
                    : new Dictionary<Guid, ShrinkageCatalogProductDto>();

            if (version != _loadVersion)
            {
                return;
            }

            _suppressDirtyTracking = true;
            _suppressFilterReload = true;
            try
            {
                RebuildSupplierOptions(suppliers, preserveSelection: false);

                EditingShrinkageId = draft?.Id;
                EditingFolioDisplay = draft?.FolioDisplay;
                Notes = draft?.Notes ?? string.Empty;
                ShowOnlyCaptured = draft is not null;
                SearchText = string.Empty;

                _editedRows.Clear();
                if (draft is not null)
                {
                    foreach (var item in draft.Items)
                    {
                        var row = liveDraftProducts.TryGetValue(item.ProductId, out var liveProduct)
                            ? ShrinkageProductRowViewModel.FromCatalogProduct(
                                liveProduct,
                                item,
                                onChanged: OnRowEdited)
                            : ShrinkageProductRowViewModel.FromDeletedDraftItem(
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
                else if (row.HasQuantityText)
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

        var itemsToSave = new List<SaveShrinkageItemRequest>();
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
            var result = await _saveShrinkage.HandleAsync(new SaveShrinkageRequest(
                ShrinkageId: EditingShrinkageId,
                Notes: Notes,
                CompleteNow: false,
                Items: itemsToSave));

            if (result.IsSuccess)
            {
                EditingShrinkageId = result.Value.ShrinkageId;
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

        ShrinkageProductRowViewModel row;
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
            row = ShrinkageProductRowViewModel.FromCatalogProduct(
                product,
                existingDraftItem: null,
                onChanged: OnRowEdited);
        }

        row.IncrementQuantityByOne();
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
            var current = _lastScannedRow.TryGetValidQuantity(out var value) ? value : 0m;
            _lastScannedRow.SetQuantity(current + step);
        }
        else
        {
            if (!_lastScannedRow.TryGetValidQuantity(out var current))
            {
                return;
            }

            var next = Math.Round(current - step, 4, MidpointRounding.AwayFromZero);
            if (next <= 0m)
            {
                _lastScannedRow.ClearQuantity();
            }
            else
            {
                _lastScannedRow.SetQuantity(next);
            }
        }

        if (!IsScannerFocusedView && ShowOnlyCaptured)
        {
            ApplyCapturedOnlyView();
        }

        if (!_lastScannedRow.HasQuantityText)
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

    private bool MatchesSelectedSupplierFilter(ShrinkageProductRowViewModel row)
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

    private static string BuildHiddenScanNotice(ShrinkageProductRowViewModel row, string deltaLabel)
        => $"{deltaLabel} a {row.Name} ({row.ParsedQuantityOrZero.ToString("0.####", CultureInfo.InvariantCulture)} {row.UnitSymbol}) — fuera del filtro de proveedor";

    private void SetScannerFocusedRow(ShrinkageProductRowViewModel row)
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

    private void SetLastScannedRow(ShrinkageProductRowViewModel row)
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
    private void ToggleOnlyCaptured() => ShowOnlyCaptured = !ShowOnlyCaptured;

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
            _toast.ShowError($"Quita la merma de productos eliminados antes de concluir: {string.Join(", ", deletedNames)}.");
            return;
        }

        var stats = ComputeSummaryStats();
        var missingCostNotice = stats.MissingCostCount > 0
            ? $"{Environment.NewLine}Aviso: {stats.MissingCostCount} {(stats.MissingCostCount == 1 ? "producto sin costo registrado sumará $0.00" : "productos sin costo registrado sumarán $0.00")}."
            : string.Empty;

        CompleteConfirmSummary =
            $"Se descontará del stock la merma de {itemsToSave.Count} {(itemsToSave.Count == 1 ? "producto" : "productos")} " +
            $"({ShrinkageFormatting.FormatQuantity(stats.TotalUnits)} unidades).{Environment.NewLine}" +
            $"Costo total estimado: {ShrinkageFormatting.FormatCurrency(stats.TotalCost)}.{missingCostNotice}{Environment.NewLine}{Environment.NewLine}" +
            "Una vez concluida, la merma no podrá editarse ni eliminarse y su costo se reflejará en Utilidad mensual.";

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
        out List<SaveShrinkageItemRequest> itemsToSave,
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
            _toast.ShowError("Captura la cantidad de merma (> 0) de al menos un producto.");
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
            _toast.ShowError($"Quita la merma de productos eliminados antes de concluir: {string.Join(", ", deletedNames)}.");
            return;
        }

        IsSaving = true;
        try
        {
            var result = await _saveShrinkage.HandleAsync(new SaveShrinkageRequest(
                ShrinkageId: EditingShrinkageId,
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
                _toast.ShowSuccess($"Merma {result.Value.FolioDisplay} concluida. Se descontaron {result.Value.ItemsCount} producto(s).");
                ShrinkageCompleted?.Invoke(this, result.Value);
            }
            else
            {
                _toast.ShowSuccess($"Merma guardada en borrador ({result.Value.FolioDisplay}).");
                ShrinkageSavedAsDraft?.Invoke(this, result.Value);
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
            SupplierFilterOptions.Add(new ShrinkageSupplierFilterOption(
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

    private void OnRowEdited(ShrinkageProductRowViewModel row)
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
        if (ShowOnlyCaptured && !IsScannerFocusedView)
        {
            ApplyCapturedOnlyView();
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
        if (ShowOnlyCaptured)
        {
            ApplyCapturedOnlyView();
            return;
        }

        var supplierFilter = SelectedSupplierFilter;
        var filter = new ShrinkageCatalogFilter(
            SearchText: string.IsNullOrWhiteSpace(SearchText) ? null : SearchText,
            SupplierId: supplierFilter?.WithoutSupplierOnly == true ? null : supplierFilter?.SupplierId,
            WithoutSupplierOnly: supplierFilter?.WithoutSupplierOnly == true);

        PagedResult<ShrinkageCatalogProductDto> page;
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

        var rows = new List<ShrinkageProductRowViewModel>(page.Items.Count);
        foreach (var dto in page.Items)
        {
            ShrinkageProductRowViewModel row;
            if (_editedRows.TryGetValue(dto.Id, out var edited))
            {
                edited.RefreshFromCatalogSilent(dto);
                row = edited;
            }
            else
            {
                row = ShrinkageProductRowViewModel.FromCatalogProduct(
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

    private void ApplyCapturedOnlyView()
    {
        var supplierFilter = SelectedSupplierFilter;
        var hasTerm = !string.IsNullOrWhiteSpace(SearchText);
        var normalizedTerm = hasTerm ? SearchTextNormalizer.Normalize(SearchText) : string.Empty;

        IEnumerable<ShrinkageProductRowViewModel> query = _editedRows.Values.Where(r => r.IsCaptured);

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
        CapturedItemsCount = stats.CapturedCount;

        if (stats.CapturedCount == 0)
        {
            SummaryText = "0 productos capturados";
            CostSummaryText = "Costo estimado: $0.00";
            return;
        }

        var prodWord = stats.CapturedCount == 1 ? "producto" : "productos";
        SummaryText = $"{stats.CapturedCount} {prodWord} · {ShrinkageFormatting.FormatQuantity(stats.TotalUnits)} unidades";
        CostSummaryText = $"Costo estimado: {ShrinkageFormatting.FormatCurrency(stats.TotalCost)}";
    }

    private (int CapturedCount, decimal TotalUnits, decimal TotalCost, int MissingCostCount) ComputeSummaryStats()
    {
        var capturedCount = 0;
        var totalUnits = 0m;
        var totalCost = 0m;
        var missingCost = 0;

        foreach (var row in _editedRows.Values)
        {
            if (!row.TryGetValidQuantity(out var qty))
            {
                continue;
            }

            capturedCount++;
            totalUnits += qty;
            if (row.PurchasePrice is > 0m)
            {
                totalCost += Math.Round(qty * row.PurchasePrice.Value, 2, MidpointRounding.AwayFromZero);
            }
            else
            {
                missingCost++;
            }
        }

        return (
            capturedCount,
            Math.Round(totalUnits, 4, MidpointRounding.AwayFromZero),
            Math.Round(totalCost, 2, MidpointRounding.AwayFromZero),
            missingCost);
    }
}

public sealed partial class ShrinkageProductRowViewModel : ObservableObject
{
    private readonly Action<ShrinkageProductRowViewModel> _onChanged;
    private decimal _parsedQuantity;
    private bool _hasValidQuantity;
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
    private string _quantityText = string.Empty;

    [ObservableProperty]
    private bool _isLastScanned;

    private ShrinkageProductRowViewModel(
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
        decimal? initialQuantity,
        Action<ShrinkageProductRowViewModel> onChanged)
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
        PurchasePrice = purchasePrice is > 0m ? purchasePrice : null;
        _isDeletedProduct = isDeletedProduct;
        _onChanged = onChanged;
        _quantityText = initialQuantity.HasValue
            ? initialQuantity.Value.ToString("0.####", CultureInfo.InvariantCulture)
            : string.Empty;

        UpdateCachedQuantity();
        ClearQuantityCommand = new RelayCommand(() => QuantityText = string.Empty);
    }

    public static ShrinkageProductRowViewModel FromCatalogProduct(
        ShrinkageCatalogProductDto product,
        ShrinkageDetailItemDto? existingDraftItem,
        Action<ShrinkageProductRowViewModel> onChanged)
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
            initialQuantity: existingDraftItem?.Quantity,
            onChanged: onChanged);

    public static ShrinkageProductRowViewModel FromDeletedDraftItem(
        ShrinkageDetailItemDto draftItem,
        Action<ShrinkageProductRowViewModel> onChanged)
        => new(
            productId: draftItem.ProductId,
            name: draftItem.ProductName,
            barcode: draftItem.BarcodeSnapshot,
            unitSymbol: draftItem.UnitSymbol,
            currentStock: 0m,
            supplierId: null,
            categoryName: null,
            supplierName: draftItem.SupplierNameSnapshot,
            purchasePrice: draftItem.UnitCostSnapshot,
            isDeletedProduct: true,
            initialQuantity: draftItem.Quantity,
            onChanged: onChanged);

    public Guid ProductId { get; }

    public string? RawBarcode { get; private set; }

    public Guid? SupplierId { get; private set; }

    public string? CategoryName { get; private set; }

    public decimal? PurchasePrice { get; private set; }

    public IRelayCommand ClearQuantityCommand { get; }

    public bool HasQuantityText => !string.IsNullOrWhiteSpace(QuantityText);

    public bool IsCaptured => _hasValidQuantity;

    public bool IsBulkUnit => ProductUnitRules.IsBulkSymbol(UnitSymbol);

    public bool HasPersistentState => HasQuantityText || IsDeletedProduct;

    public decimal ParsedQuantityOrZero => _hasValidQuantity ? _parsedQuantity : 0m;

    public bool WillResultInNegativeStock => _hasValidQuantity && CurrentStock - _parsedQuantity < 0m;

    public string ProjectedStockHint => WillResultInNegativeStock
        ? $"Quedará en {(CurrentStock - _parsedQuantity).ToString("0.####", CultureInfo.InvariantCulture)} {UnitSymbol}"
        : string.Empty;

    partial void OnQuantityTextChanged(string value)
    {
        UpdateCachedQuantity();
        if (_suppressNotifications)
        {
            return;
        }

        NotifyRowComputedChanged();
        _onChanged(this);
    }

    public void IncrementQuantityByOne()
    {
        var current = _hasValidQuantity ? _parsedQuantity : 0m;
        SetQuantity(current + 1m);
    }

    public void SetQuantity(decimal value)
    {
        var rounded = Math.Round(Math.Max(0m, value), 4, MidpointRounding.AwayFromZero);
        QuantityText = rounded > 0m
            ? rounded.ToString("0.####", CultureInfo.InvariantCulture)
            : string.Empty;
    }

    public void ClearQuantity() => QuantityText = string.Empty;

    public void RefreshFromCatalogSilent(ShrinkageCatalogProductDto product)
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
            PurchasePrice = product.PurchasePrice is > 0m ? product.PurchasePrice : null;
            IsDeletedProduct = false;

            UpdateCachedQuantity();
            NotifyRowComputedChanged();
        }
        finally
        {
            _suppressNotifications = false;
        }
    }

    public void MarkDeletedFromCatalog() => IsDeletedProduct = true;

    public bool TryGetValidQuantity(out decimal value)
    {
        value = _parsedQuantity;
        return _hasValidQuantity;
    }

    public bool TryBuildSaveRequest(out SaveShrinkageItemRequest? request, out string? errorMessage)
    {
        request = null;
        errorMessage = null;

        if (!HasQuantityText)
        {
            return true;
        }

        if (_parsedQuantity == 0m && decimal.TryParse((QuantityText ?? string.Empty).Trim().Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var raw) && raw == 0m)
        {
            // Explicit 0 is ignored on save (same as empty)
            return true;
        }

        if (!_hasValidQuantity)
        {
            errorMessage = "la cantidad de merma debe ser un número mayor a cero.";
            return false;
        }

        request = new SaveShrinkageItemRequest(
            ProductId: ProductId,
            Quantity: _parsedQuantity);
        return true;
    }

    private void UpdateCachedQuantity()
    {
        var text = (QuantityText ?? string.Empty).Trim().Replace(',', '.');
        if (string.IsNullOrEmpty(text))
        {
            _parsedQuantity = 0m;
            _hasValidQuantity = false;
            return;
        }

        if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) && parsed > 0m)
        {
            _parsedQuantity = parsed;
            _hasValidQuantity = true;
            return;
        }

        _parsedQuantity = 0m;
        _hasValidQuantity = false;
    }

    private void NotifyRowComputedChanged()
    {
        OnPropertyChanged(nameof(HasQuantityText));
        OnPropertyChanged(nameof(IsCaptured));
        OnPropertyChanged(nameof(WillResultInNegativeStock));
        OnPropertyChanged(nameof(ProjectedStockHint));
    }
}
