using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Inventory.AdjustStock;
using DinaryPOS.Application.Features.Inventory.BulkUpdateProducts;
using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;
using DinaryPOS.Application.Features.Inventory.GetProductById;
using DinaryPOS.Application.Features.Inventory.GetProducts;
using DinaryPOS.Application.Features.Inventory.QuickCreateLookup;
using DinaryPOS.Application.Features.Inventory.SaveProduct;
using DinaryPOS.Application.Features.Inventory.SetProductActive;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Controls;
using DinaryPOS.Desktop.Services;

namespace DinaryPOS.Desktop.Features.Inventory;

public sealed record BulkPickerOption(Guid? Id, string Label)
{
    public override string ToString() => Label;
}

public sealed partial class InventoryViewModel : PageViewModelBase
{
    private static readonly LookupItemDto AllSuppliersOption = new(Guid.Empty, "Todos los proveedores");

    private readonly GetProductsHandler _getProducts;
    private readonly GetProductByIdHandler _getProductById;
    private readonly GetInventoryLookupsHandler _getLookups;
    private readonly SetProductActiveHandler _setProductActive;
    private readonly AdjustStockHandler _adjustStock;
    private readonly BulkUpdateProductsHandler _bulkUpdateProducts;
    private readonly IToastService _toast;
    private readonly HashSet<Guid> _selectedIds = [];
    private readonly HashSet<Guid> _excludedIds = [];
    private InventoryLookupsDto _latestLookups = new([], [], [], []);
    private bool _suppressFilterReload;
    private bool _suppressSelectionSync;
    private int _loadVersion;
    private CancellationTokenSource? _loadCts;
    private Guid? _stockAdjustProductId;
    private Guid? _deleteConfirmProductId;
    private BulkProductActionType _pendingBulkAction;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAllFilterSelected))]
    [NotifyPropertyChangedFor(nameof(IsLowStockFilterSelected))]
    private ProductStatusFilter _statusFilter = ProductStatusFilter.ActiveOnly;

    [ObservableProperty]
    private LookupItemDto? _selectedSupplierFilter;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BarcodeSortIndicator))]
    [NotifyPropertyChangedFor(nameof(NameSortIndicator))]
    [NotifyPropertyChangedFor(nameof(SupplierSortIndicator))]
    [NotifyPropertyChangedFor(nameof(PurchasePriceSortIndicator))]
    [NotifyPropertyChangedFor(nameof(SalePriceSortIndicator))]
    [NotifyPropertyChangedFor(nameof(MinStockSortIndicator))]
    [NotifyPropertyChangedFor(nameof(CurrentStockSortIndicator))]
    [NotifyPropertyChangedFor(nameof(LocationReferenceSortIndicator))]
    private ProductSortColumn _sortColumn = ProductSortColumn.Name;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BarcodeSortIndicator))]
    [NotifyPropertyChangedFor(nameof(NameSortIndicator))]
    [NotifyPropertyChangedFor(nameof(SupplierSortIndicator))]
    [NotifyPropertyChangedFor(nameof(PurchasePriceSortIndicator))]
    [NotifyPropertyChangedFor(nameof(SalePriceSortIndicator))]
    [NotifyPropertyChangedFor(nameof(MinStockSortIndicator))]
    [NotifyPropertyChangedFor(nameof(CurrentStockSortIndicator))]
    [NotifyPropertyChangedFor(nameof(LocationReferenceSortIndicator))]
    private SortDirection _sortDirection = SortDirection.Ascending;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _isEditorOpen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBannerMessage))]
    private string? _bannerMessage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSelectAllMatching))]
    [NotifyPropertyChangedFor(nameof(SelectAllMatchingPromptText))]
    private int _totalCount;

    [ObservableProperty]
    private int _lowStockCount;

    // Multi-row selection state
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectionSummaryText))]
    [NotifyPropertyChangedFor(nameof(CanSelectAllMatching))]
    private bool _isAllMatchingSelected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSelectAllMatching))]
    private bool _isCurrentPageAllSelected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    [NotifyPropertyChangedFor(nameof(SelectionSummaryText))]
    [NotifyPropertyChangedFor(nameof(ActionsButtonText))]
    [NotifyPropertyChangedFor(nameof(CanSelectAllMatching))]
    [NotifyPropertyChangedFor(nameof(SelectAllMatchingPromptText))]
    private int _selectedCount;

    // Bulk action modal state
    [ObservableProperty]
    private bool _isBulkModalOpen;

    [ObservableProperty]
    private bool _isBulkBusy;

    [ObservableProperty]
    private string _bulkModalTitle = string.Empty;

    [ObservableProperty]
    private string _bulkModalDescription = string.Empty;

    [ObservableProperty]
    private string _bulkPickerLabel = string.Empty;

    [ObservableProperty]
    private bool _showBulkPicker;

    [ObservableProperty]
    private bool _isBulkDeleteAction;

    [ObservableProperty]
    private string _bulkConfirmButtonText = "Aplicar";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBulkModalError))]
    private string? _bulkModalError;

    [ObservableProperty]
    private BulkPickerOption? _selectedBulkPickerOption;

    // Quick stock adjustment modal state
    [ObservableProperty]
    private bool _isStockAdjustOpen;

    [ObservableProperty]
    private string _stockAdjustProductName = string.Empty;

    [ObservableProperty]
    private string _stockAdjustCurrentText = string.Empty;

    [ObservableProperty]
    private string _stockAdjustDeltaText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStockAdjustError))]
    private string? _stockAdjustError;

    // Soft-delete confirmation modal state
    [ObservableProperty]
    private bool _isDeleteConfirmOpen;

    [ObservableProperty]
    private string _deleteConfirmProductName = string.Empty;

    public InventoryViewModel(
        GetProductsHandler getProducts,
        GetProductByIdHandler getProductById,
        GetInventoryLookupsHandler getLookups,
        SaveProductHandler saveProduct,
        SetProductActiveHandler setProductActive,
        AdjustStockHandler adjustStock,
        BulkUpdateProductsHandler bulkUpdateProducts,
        QuickCreateLookupHandler quickCreateLookup,
        IImagePickerService imagePicker,
        IToastService toast)
    {
        _getProducts = getProducts;
        _getProductById = getProductById;
        _getLookups = getLookups;
        _setProductActive = setProductActive;
        _adjustStock = adjustStock;
        _bulkUpdateProducts = bulkUpdateProducts;
        _toast = toast;
        Pagination = new PaginationStateViewModel(() => _ = LoadProductsAsync(), defaultPageSize: 25);
        Editor = new ProductEditorViewModel(
            saveProduct,
            quickCreateLookup,
            imagePicker,
            onSavedAsync: OnProductEditorSavedAsync,
            onClosed: () => IsEditorOpen = false);
    }

    private async Task OnProductEditorSavedAsync()
    {
        var action = Editor.IsEditMode ? "actualizado" : "creado";
        var name = Editor.Name.Trim();
        await ReloadAllAsync();
        _toast.ShowSuccess($"Producto \"{name}\" {action}.");
    }

    public event EventHandler? ImportRequested;

    public static string SearchIconData => AppIcons.Search;

    public static string PlusIconData => AppIcons.Plus;

    public static string CloseIconData => AppIcons.Close;

    public static string UploadIconData => AppIcons.Upload;

    public static string ChevronDownIconData => AppIcons.ChevronDown;

    [RelayCommand]
    private void OpenImport() => ImportRequested?.Invoke(this, EventArgs.Empty);

    public override string ModuleKey => "inventory";

    public override string Title => "Productos";

    public override string Subtitle => "Catálogo de productos, precios, existencias y grupos de venta.";

    public override string IconData => AppIcons.Inventory;

    public ProductEditorViewModel Editor { get; }

    public PaginationStateViewModel Pagination { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    [NotifyPropertyChangedFor(nameof(HasProducts))]
    private IReadOnlyList<ProductRowViewModel> _products = [];

    public ObservableCollection<LookupItemDto> SupplierFilters { get; } = [];

    public ObservableCollection<BulkPickerOption> BulkPickerOptions { get; } = [];

    public bool IsEmpty => !IsLoading && Products.Count == 0;

    public bool HasProducts => Products.Count > 0;

    public bool HasBannerMessage => !string.IsNullOrWhiteSpace(BannerMessage);

    public bool HasStockAdjustError => !string.IsNullOrWhiteSpace(StockAdjustError);

    public bool HasBulkModalError => !string.IsNullOrWhiteSpace(BulkModalError);

    public bool IsAllFilterSelected => StatusFilter == ProductStatusFilter.ActiveOnly;

    public bool IsLowStockFilterSelected => StatusFilter == ProductStatusFilter.LowStockOnly;

    public bool HasSelection => SelectedCount > 0;

    public string ActionsButtonText => $"Acciones ({SelectedCount:N0})";

    public string SelectionSummaryText => IsAllMatchingSelected && _excludedIds.Count == 0
        ? $"Todos los {SelectedCount:N0} productos del filtro actual seleccionados."
        : SelectedCount == 1
            ? "1 producto seleccionado."
            : $"{SelectedCount:N0} productos seleccionados.";

    public bool CanSelectAllMatching =>
        !IsAllMatchingSelected &&
        IsCurrentPageAllSelected &&
        TotalCount > Products.Count &&
        Products.Count > 0;

    public string SelectAllMatchingPromptText =>
        $"Seleccionar los {TotalCount:N0} productos del filtro actual";

    public string BarcodeSortIndicator => GetSortIndicator(ProductSortColumn.Barcode);
    public string NameSortIndicator => GetSortIndicator(ProductSortColumn.Name);
    public string SupplierSortIndicator => GetSortIndicator(ProductSortColumn.Supplier);
    public string PurchasePriceSortIndicator => GetSortIndicator(ProductSortColumn.PurchasePrice);
    public string SalePriceSortIndicator => GetSortIndicator(ProductSortColumn.SalePrice);
    public string MinStockSortIndicator => GetSortIndicator(ProductSortColumn.MinStock);
    public string CurrentStockSortIndicator => GetSortIndicator(ProductSortColumn.CurrentStock);
    public string LocationReferenceSortIndicator => GetSortIndicator(ProductSortColumn.LocationReference);

    public override void OnNavigatedTo()
    {
        _ = ReloadAllAsync();
    }

    partial void OnSearchTextChanged(string value)
    {
        if (!_suppressFilterReload)
        {
            ClearSelectionInternal();
            Pagination.ResetToFirstPage();
            _ = DebouncedLoadProductsAsync();
        }
    }

    partial void OnSelectedSupplierFilterChanged(LookupItemDto? value)
    {
        if (!_suppressFilterReload)
        {
            ClearSelectionInternal();
            Pagination.ResetToFirstPage();
            _ = LoadProductsAsync();
        }
    }

    partial void OnIsCurrentPageAllSelectedChanged(bool value)
    {
        if (_suppressSelectionSync)
        {
            return;
        }

        _suppressSelectionSync = true;
        try
        {
            if (IsAllMatchingSelected)
            {
                foreach (var row in Products)
                {
                    if (value)
                    {
                        _excludedIds.Remove(row.Id);
                    }
                    else
                    {
                        _excludedIds.Add(row.Id);
                    }

                    row.SetSelectedSilent(value);
                }

                if (!value && TotalCount - _excludedIds.Count <= 0)
                {
                    IsAllMatchingSelected = false;
                    _excludedIds.Clear();
                    _selectedIds.Clear();
                }
            }
            else
            {
                foreach (var row in Products)
                {
                    if (value)
                    {
                        _selectedIds.Add(row.Id);
                    }
                    else
                    {
                        _selectedIds.Remove(row.Id);
                    }

                    row.SetSelectedSilent(value);
                }
            }
        }
        finally
        {
            _suppressSelectionSync = false;
        }

        UpdateSelectionUiState();
    }

    [RelayCommand]
    private void ToggleSort(string columnName)
    {
        if (!Enum.TryParse<ProductSortColumn>(columnName, out var column))
        {
            return;
        }

        if (SortColumn == column)
        {
            SortDirection = SortDirection == SortDirection.Ascending
                ? SortDirection.Descending
                : SortDirection.Ascending;
        }
        else
        {
            SortColumn = column;
            SortDirection = SortDirection.Ascending;
        }

        Pagination.ResetToFirstPage();
        _ = LoadProductsAsync();
    }

    [RelayCommand]
    private void SetStatusFilter(string filterKey)
    {
        StatusFilter = filterKey switch
        {
            "low" => ProductStatusFilter.LowStockOnly,
            _ => ProductStatusFilter.ActiveOnly,
        };

        ClearSelectionInternal();
        Pagination.ResetToFirstPage();
        _ = LoadProductsAsync();
    }

    [RelayCommand]
    private void SelectAllMatching()
    {
        if (TotalCount == 0)
        {
            return;
        }

        IsAllMatchingSelected = true;
        _selectedIds.Clear();
        _excludedIds.Clear();

        _suppressSelectionSync = true;
        try
        {
            foreach (var row in Products)
            {
                row.SetSelectedSilent(true);
            }
        }
        finally
        {
            _suppressSelectionSync = false;
        }

        UpdateSelectionUiState();
    }

    [RelayCommand]
    private void ClearSelection() => ClearSelectionInternal();

    [RelayCommand]
    private async Task OpenBulkActionAsync(string actionKey)
    {
        if (!HasSelection)
        {
            return;
        }

        await LoadLookupsAsync();
        BulkModalError = null;
        BulkPickerOptions.Clear();

        switch (actionKey)
        {
            case "supplier":
                _pendingBulkAction = BulkProductActionType.AssignSupplier;
                BulkModalTitle = "Vincular proveedor";
                BulkModalDescription = $"El proveedor elegido se asignará a {SelectedCount:N0} producto(s) seleccionado(s).";
                BulkPickerLabel = "Proveedor";
                ShowBulkPicker = true;
                IsBulkDeleteAction = false;
                BulkConfirmButtonText = "Aplicar proveedor";

                BulkPickerOptions.Add(new BulkPickerOption(null, "Sin proveedor"));
                foreach (var sup in _latestLookups.Suppliers)
                {
                    BulkPickerOptions.Add(new BulkPickerOption(sup.Id, sup.Name));
                }

                SelectedBulkPickerOption = BulkPickerOptions.FirstOrDefault();
                break;

            case "unit":
                _pendingBulkAction = BulkProductActionType.ChangeUnitOfMeasure;
                BulkModalTitle = "Cambiar unidad de medida";
                BulkModalDescription = $"La unidad elegida se aplicará a {SelectedCount:N0} producto(s) seleccionado(s).";
                BulkPickerLabel = "Unidad de medida";
                ShowBulkPicker = true;
                IsBulkDeleteAction = false;
                BulkConfirmButtonText = "Aplicar unidad";

                foreach (var unit in _latestLookups.Units)
                {
                    BulkPickerOptions.Add(new BulkPickerOption(unit.Id, unit.DisplayLabel));
                }

                SelectedBulkPickerOption = BulkPickerOptions.FirstOrDefault();
                break;

            case "category":
                _pendingBulkAction = BulkProductActionType.AssignCategory;
                BulkModalTitle = "Asignar categoría";
                BulkModalDescription = $"La categoría elegida se asignará a {SelectedCount:N0} producto(s) seleccionado(s).";
                BulkPickerLabel = "Categoría";
                ShowBulkPicker = true;
                IsBulkDeleteAction = false;
                BulkConfirmButtonText = "Aplicar categoría";

                BulkPickerOptions.Add(new BulkPickerOption(null, "Sin categoría"));
                foreach (var cat in _latestLookups.Categories)
                {
                    BulkPickerOptions.Add(new BulkPickerOption(cat.Id, cat.Name));
                }

                SelectedBulkPickerOption = BulkPickerOptions.FirstOrDefault();
                break;

            case "sales-group":
                _pendingBulkAction = BulkProductActionType.AddToSalesGroup;
                BulkModalTitle = "Agregar a grupo de venta";
                BulkModalDescription = $"Los {SelectedCount:N0} producto(s) seleccionado(s) se vincularán al grupo de venta elegido (se conservan sus grupos actuales).";
                BulkPickerLabel = "Grupo de venta";
                ShowBulkPicker = true;
                IsBulkDeleteAction = false;
                BulkConfirmButtonText = "Agregar al grupo";

                foreach (var group in _latestLookups.SalesGroups)
                {
                    BulkPickerOptions.Add(new BulkPickerOption(group.Id, group.Name));
                }

                SelectedBulkPickerOption = BulkPickerOptions.FirstOrDefault();
                break;

            case "delete":
                _pendingBulkAction = BulkProductActionType.SoftDelete;
                BulkModalTitle = "Eliminar productos seleccionados";
                BulkModalDescription = $"¿Seguro que deseas eliminar {SelectedCount:N0} producto(s) del catálogo activo? Dejarán de estar disponibles para ventas y compras.";
                BulkPickerLabel = string.Empty;
                ShowBulkPicker = false;
                IsBulkDeleteAction = true;
                BulkConfirmButtonText = $"Eliminar ({SelectedCount:N0})";
                SelectedBulkPickerOption = null;
                break;

            default:
                return;
        }

        IsBulkModalOpen = true;
    }

    [RelayCommand]
    private void CancelBulkAction()
    {
        if (IsBulkBusy)
        {
            return;
        }

        IsBulkModalOpen = false;
        BulkModalError = null;
    }

    [RelayCommand]
    private async Task ConfirmBulkActionAsync()
    {
        if (IsBulkBusy || !HasSelection)
        {
            return;
        }

        BulkModalError = null;
        if (ShowBulkPicker && SelectedBulkPickerOption is null)
        {
            BulkModalError = "Selecciona una opción para continuar.";
            return;
        }

        var selection = IsAllMatchingSelected
            ? new BulkProductSelection(
                ApplyToFilter: true,
                SelectedIds: [],
                Filter: BuildCurrentFilter(),
                ExcludedIds: _excludedIds.ToList())
            : new BulkProductSelection(
                ApplyToFilter: false,
                SelectedIds: _selectedIds.ToList());

        IsBulkBusy = true;
        try
        {
            var result = await _bulkUpdateProducts.HandleAsync(new BulkUpdateProductsRequest(
                Action: _pendingBulkAction,
                Selection: selection,
                TargetId: SelectedBulkPickerOption?.Id));

            if (result.IsFailure)
            {
                BulkModalError = result.Error.Message;
                return;
            }

            var affected = result.Value.AffectedCount;
            var message = _pendingBulkAction switch
            {
                BulkProductActionType.AssignSupplier => $"Proveedor actualizado en {affected:N0} producto(s).",
                BulkProductActionType.ChangeUnitOfMeasure => $"Unidad de medida actualizada en {affected:N0} producto(s).",
                BulkProductActionType.AssignCategory => $"Categoría actualizada en {affected:N0} producto(s).",
                BulkProductActionType.AddToSalesGroup => $"Se agregaron {affected:N0} producto(s) al grupo de venta.",
                BulkProductActionType.SoftDelete => $"Se eliminaron {affected:N0} producto(s) del catálogo.",
                _ => $"Acción aplicada a {affected:N0} producto(s).",
            };

            IsBulkModalOpen = false;
            ClearSelectionInternal();
            await ReloadAllAsync();
            _toast.ShowSuccess(message);
        }
        finally
        {
            IsBulkBusy = false;
        }
    }

    [RelayCommand]
    private async Task RefreshAsync() => await ReloadAllAsync();

    [RelayCommand]
    private async Task NewProductAsync()
    {
        BannerMessage = null;
        await LoadLookupsAsync();
        Editor.LoadForCreate(_latestLookups);
        IsEditorOpen = true;
    }

    [RelayCommand]
    private void DismissBanner() => BannerMessage = null;

    [RelayCommand]
    private async Task ConfirmStockAdjustAsync()
    {
        if (!_stockAdjustProductId.HasValue)
        {
            return;
        }

        StockAdjustError = null;
        var normalized = (StockAdjustDeltaText ?? string.Empty).Trim().Replace(',', '.');
        if (!decimal.TryParse(normalized, NumberStyles.Number, CultureInfo.InvariantCulture, out var delta) || delta == 0m)
        {
            StockAdjustError = "Ingresa una cantidad positiva o negativa distinta de cero (ej. 10 o -2.5).";
            return;
        }

        var result = await _adjustStock.HandleAsync(_stockAdjustProductId.Value, delta);
        if (result.IsFailure)
        {
            StockAdjustError = result.Error.Message;
            return;
        }

        var productName = StockAdjustProductName;
        IsStockAdjustOpen = false;
        _stockAdjustProductId = null;
        await LoadProductsAsync();
        _toast.ShowSuccess($"Existencia de \"{productName}\" actualizada.");
    }

    [RelayCommand]
    private void CancelStockAdjust()
    {
        IsStockAdjustOpen = false;
        _stockAdjustProductId = null;
        StockAdjustError = null;
    }

    [RelayCommand]
    private async Task ConfirmDeleteProductAsync()
    {
        if (!_deleteConfirmProductId.HasValue)
        {
            return;
        }

        var productId = _deleteConfirmProductId.Value;
        var productName = DeleteConfirmProductName;
        IsDeleteConfirmOpen = false;
        _deleteConfirmProductId = null;
        DeleteConfirmProductName = string.Empty;

        BannerMessage = null;
        var result = await _setProductActive.HandleAsync(productId, false);
        if (result.IsFailure)
        {
            _toast.ShowError(result.Error.Message);
            return;
        }

        _selectedIds.Remove(productId);
        await LoadProductsAsync();
        _toast.ShowSuccess($"Producto \"{productName}\" eliminado.");
    }

    [RelayCommand]
    private void CancelDeleteProduct()
    {
        IsDeleteConfirmOpen = false;
        _deleteConfirmProductId = null;
        DeleteConfirmProductName = string.Empty;
    }

    private string GetSortIndicator(ProductSortColumn column)
    {
        if (SortColumn != column)
        {
            return string.Empty;
        }

        return SortDirection == SortDirection.Ascending ? " ↑" : " ↓";
    }

    private ProductFilter BuildCurrentFilter() => new(
        SearchText: SearchText,
        Status: StatusFilter,
        SupplierId: SelectedSupplierFilter is { Id: var sid } && sid != Guid.Empty ? sid : null,
        SortBy: SortColumn,
        SortDirection: SortDirection);

    private bool IsProductSelected(Guid productId) =>
        IsAllMatchingSelected
            ? !_excludedIds.Contains(productId)
            : _selectedIds.Contains(productId);

    private void OnRowSelectionChanged(ProductRowViewModel row, bool isSelected)
    {
        if (_suppressSelectionSync)
        {
            return;
        }

        if (IsAllMatchingSelected)
        {
            if (isSelected)
            {
                _excludedIds.Remove(row.Id);
            }
            else
            {
                _excludedIds.Add(row.Id);
                if (TotalCount - _excludedIds.Count <= 0)
                {
                    IsAllMatchingSelected = false;
                    _excludedIds.Clear();
                    _selectedIds.Clear();
                }
            }
        }
        else
        {
            if (isSelected)
            {
                _selectedIds.Add(row.Id);
            }
            else
            {
                _selectedIds.Remove(row.Id);
            }
        }

        UpdateSelectionUiState();
    }

    private void ClearSelectionInternal()
    {
        IsAllMatchingSelected = false;
        _selectedIds.Clear();
        _excludedIds.Clear();

        _suppressSelectionSync = true;
        try
        {
            foreach (var row in Products)
            {
                row.SetSelectedSilent(false);
            }
        }
        finally
        {
            _suppressSelectionSync = false;
        }

        UpdateSelectionUiState();
    }

    private void UpdateSelectionUiState()
    {
        SelectedCount = IsAllMatchingSelected
            ? Math.Max(0, TotalCount - _excludedIds.Count)
            : _selectedIds.Count;

        var allOnPage = Products.Count > 0 && Products.All(r => r.IsSelected);
        _suppressSelectionSync = true;
        try
        {
            IsCurrentPageAllSelected = allOnPage;
        }
        finally
        {
            _suppressSelectionSync = false;
        }
    }

    private async Task ReloadAllAsync()
    {
        await LoadLookupsAsync();
        await LoadProductsAsync();
    }

    private async Task LoadLookupsAsync()
    {
        _latestLookups = await _getLookups.HandleAsync();

        var previousSupplierId = SelectedSupplierFilter?.Id ?? Guid.Empty;

        _suppressFilterReload = true;
        try
        {
            SupplierFilters.Clear();
            SupplierFilters.Add(AllSuppliersOption);
            foreach (var sup in _latestLookups.Suppliers)
            {
                SupplierFilters.Add(sup);
            }

            SelectedSupplierFilter = SupplierFilters.FirstOrDefault(s => s.Id == previousSupplierId)
                ?? AllSuppliersOption;
        }
        finally
        {
            _suppressFilterReload = false;
        }
    }

    private CancellationTokenSource ResetLoadCts()
    {
        var next = new CancellationTokenSource();
        var prev = Interlocked.Exchange(ref _loadCts, next);
        if (prev is not null)
        {
            prev.Cancel();
            prev.Dispose();
        }

        return next;
    }

    private async Task DebouncedLoadProductsAsync()
    {
        var cts = ResetLoadCts();
        try
        {
            await Task.Delay(180, cts.Token);
            await LoadProductsInternalAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task LoadProductsAsync()
    {
        var cts = ResetLoadCts();
        try
        {
            await LoadProductsInternalAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task LoadProductsInternalAsync(CancellationToken cancellationToken)
    {
        var version = ++_loadVersion;
        IsLoading = true;
        try
        {
            var filter = BuildCurrentFilter();

            var pageResult = await _getProducts.HandlePageAsync(
                filter,
                Pagination.ToPageRequest(SortColumn.ToString(), SortDirection),
                cancellationToken);

            if (version != _loadVersion || cancellationToken.IsCancellationRequested)
            {
                return;
            }

            var items = pageResult.Page.Items;
            var firstIndex = pageResult.Page.FirstItemIndex;
            var rows = new List<ProductRowViewModel>(items.Count);

            for (var i = 0; i < items.Count; i++)
            {
                var item = items[i];
                rows.Add(new ProductRowViewModel(
                    rowNumber: firstIndex + i,
                    dto: item,
                    isSelected: IsProductSelected(item.Id),
                    onEdit: row => _ = OpenEditProductAsync(row.Id),
                    onAdjustStock: OpenStockAdjustModal,
                    onDelete: RequestDeleteProduct,
                    onSelectionChanged: OnRowSelectionChanged));
            }

            Products = rows;
            TotalCount = pageResult.Page.TotalCount;
            LowStockCount = pageResult.LowStockCount;
            Pagination.UpdateTotals(pageResult.Page.TotalCount, pageResult.Page.PageNumber);
            UpdateSelectionUiState();
        }
        finally
        {
            if (version == _loadVersion)
            {
                IsLoading = false;
                OnPropertyChanged(nameof(IsEmpty));
                OnPropertyChanged(nameof(HasProducts));
            }
        }
    }

    private async Task OpenEditProductAsync(Guid productId)
    {
        BannerMessage = null;
        await LoadLookupsAsync();
        var detail = await _getProductById.HandleAsync(productId);
        if (detail is null)
        {
            _toast.ShowError("No se encontró el producto seleccionado.");
            return;
        }

        Editor.LoadForEdit(detail, _latestLookups);
        IsEditorOpen = true;
    }

    private void OpenStockAdjustModal(ProductRowViewModel row)
    {
        _stockAdjustProductId = row.Id;
        StockAdjustProductName = row.Name;
        StockAdjustCurrentText = $"Existencia actual: {row.StockText}";
        StockAdjustDeltaText = string.Empty;
        StockAdjustError = null;
        IsStockAdjustOpen = true;
    }

    private void RequestDeleteProduct(ProductRowViewModel row)
    {
        _deleteConfirmProductId = row.Id;
        DeleteConfirmProductName = row.Name;
        IsDeleteConfirmOpen = true;
    }
}
