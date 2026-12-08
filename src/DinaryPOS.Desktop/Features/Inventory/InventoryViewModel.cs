using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Inventory.AdjustStock;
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

public sealed partial class InventoryViewModel : PageViewModelBase
{
    private static readonly LookupItemDto AllSuppliersOption = new(Guid.Empty, "Todos los proveedores");

    private readonly GetProductsHandler _getProducts;
    private readonly GetProductByIdHandler _getProductById;
    private readonly GetInventoryLookupsHandler _getLookups;
    private readonly SetProductActiveHandler _setProductActive;
    private readonly AdjustStockHandler _adjustStock;
    private readonly IToastService _toast;
    private InventoryLookupsDto _latestLookups = new([], [], [], []);
    private bool _suppressFilterReload;
    private int _loadVersion;
    private CancellationTokenSource? _loadCts;
    private Guid? _stockAdjustProductId;
    private Guid? _deleteConfirmProductId;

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
    private int _totalCount;

    [ObservableProperty]
    private int _lowStockCount;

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
        QuickCreateLookupHandler quickCreateLookup,
        IImagePickerService imagePicker,
        IToastService toast)
    {
        _getProducts = getProducts;
        _getProductById = getProductById;
        _getLookups = getLookups;
        _setProductActive = setProductActive;
        _adjustStock = adjustStock;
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

    public bool IsEmpty => !IsLoading && Products.Count == 0;

    public bool HasProducts => Products.Count > 0;

    public bool HasBannerMessage => !string.IsNullOrWhiteSpace(BannerMessage);

    public bool HasStockAdjustError => !string.IsNullOrWhiteSpace(StockAdjustError);

    public bool IsAllFilterSelected => StatusFilter == ProductStatusFilter.ActiveOnly;

    public bool IsLowStockFilterSelected => StatusFilter == ProductStatusFilter.LowStockOnly;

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
            Pagination.ResetToFirstPage();
            _ = DebouncedLoadProductsAsync();
        }
    }

    partial void OnSelectedSupplierFilterChanged(LookupItemDto? value)
    {
        if (!_suppressFilterReload)
        {
            Pagination.ResetToFirstPage();
            _ = LoadProductsAsync();
        }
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

        Pagination.ResetToFirstPage();
        _ = LoadProductsAsync();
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
            var filter = new ProductFilter(
                SearchText: SearchText,
                Status: StatusFilter,
                SupplierId: SelectedSupplierFilter is { Id: var sid } && sid != Guid.Empty ? sid : null,
                SortBy: SortColumn,
                SortDirection: SortDirection);

            var pageResult = await _getProducts.HandlePageAsync(
                filter,
                Pagination.ToPageRequest(SortColumn.ToString(), SortDirection),
                cancellationToken);

            if (version != _loadVersion || cancellationToken.IsCancellationRequested)
            {
                return;
            }

            var items = pageResult.Page.Items;
            var rows = new List<ProductRowViewModel>(items.Count);

            foreach (var item in items)
            {
                rows.Add(new ProductRowViewModel(
                    item,
                    onEdit: row => _ = OpenEditProductAsync(row.Id),
                    onAdjustStock: OpenStockAdjustModal,
                    onDelete: RequestDeleteProduct));
            }

            Products = rows;
            TotalCount = pageResult.Page.TotalCount;
            LowStockCount = pageResult.LowStockCount;
            Pagination.UpdateTotals(pageResult.Page.TotalCount, pageResult.Page.PageNumber);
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
