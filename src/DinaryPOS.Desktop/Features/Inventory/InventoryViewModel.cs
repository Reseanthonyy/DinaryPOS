using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Features.Inventory.AdjustStock;
using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;
using DinaryPOS.Application.Features.Inventory.GetProductById;
using DinaryPOS.Application.Features.Inventory.GetProducts;
using DinaryPOS.Application.Features.Inventory.QuickCreateLookup;
using DinaryPOS.Application.Features.Inventory.SaveProduct;
using DinaryPOS.Application.Features.Inventory.SetProductActive;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Services;

namespace DinaryPOS.Desktop.Features.Inventory;

public sealed partial class InventoryViewModel : PageViewModelBase
{
    private static readonly LookupItemDto AllCategoriesOption = new(Guid.Empty, "Todas las categorías");
    private static readonly SalesGroupLookupDto AllGroupsOption = new(Guid.Empty, "Todos los grupos", null, false);

    private readonly GetProductsHandler _getProducts;
    private readonly GetProductByIdHandler _getProductById;
    private readonly GetInventoryLookupsHandler _getLookups;
    private readonly SetProductActiveHandler _setProductActive;
    private readonly AdjustStockHandler _adjustStock;
    private InventoryLookupsDto _latestLookups = new([], [], [], []);
    private bool _suppressFilterReload;
    private Guid? _stockAdjustProductId;
    private Guid? _deleteConfirmProductId;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsActiveFilterSelected))]
    [NotifyPropertyChangedFor(nameof(IsLowStockFilterSelected))]
    [NotifyPropertyChangedFor(nameof(IsInactiveFilterSelected))]
    [NotifyPropertyChangedFor(nameof(IsAllFilterSelected))]
    private ProductStatusFilter _statusFilter = ProductStatusFilter.ActiveOnly;

    [ObservableProperty]
    private LookupItemDto? _selectedCategoryFilter;

    [ObservableProperty]
    private SalesGroupLookupDto? _selectedSalesGroupFilter;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _isEditorOpen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBannerMessage))]
    private string? _bannerMessage;

    [ObservableProperty]
    private int _shownCount;

    [ObservableProperty]
    private int _lowStockCount;

    [ObservableProperty]
    private int _groupedProductsCount;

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
        IImagePickerService imagePicker)
    {
        _getProducts = getProducts;
        _getProductById = getProductById;
        _getLookups = getLookups;
        _setProductActive = setProductActive;
        _adjustStock = adjustStock;
        Editor = new ProductEditorViewModel(
            saveProduct,
            quickCreateLookup,
            imagePicker,
            onSavedAsync: ReloadAllAsync,
            onClosed: () => IsEditorOpen = false);
    }

    public static string SearchIconData => AppIcons.Search;

    public static string PlusIconData => AppIcons.Plus;

    public static string CloseIconData => AppIcons.Close;

    public override string ModuleKey => "inventory";

    public override string Title => "Inventario";

    public override string Subtitle => "Catálogo de productos, precios, existencias y grupos de venta.";

    public override string IconData => AppIcons.Inventory;

    public ProductEditorViewModel Editor { get; }

    public ObservableCollection<ProductRowViewModel> Products { get; } = [];

    public ObservableCollection<LookupItemDto> CategoryFilters { get; } = [];

    public ObservableCollection<SalesGroupLookupDto> SalesGroupFilters { get; } = [];

    public bool IsEmpty => !IsLoading && Products.Count == 0;

    public bool HasProducts => Products.Count > 0;

    public bool HasBannerMessage => !string.IsNullOrWhiteSpace(BannerMessage);

    public bool HasStockAdjustError => !string.IsNullOrWhiteSpace(StockAdjustError);

    public bool IsActiveFilterSelected => StatusFilter == ProductStatusFilter.ActiveOnly;

    public bool IsLowStockFilterSelected => StatusFilter == ProductStatusFilter.LowStockOnly;

    public bool IsInactiveFilterSelected => StatusFilter == ProductStatusFilter.InactiveOnly;

    public bool IsAllFilterSelected => StatusFilter == ProductStatusFilter.All;

    public override void OnNavigatedTo()
    {
        _ = ReloadAllAsync();
    }

    partial void OnSearchTextChanged(string value)
    {
        if (!_suppressFilterReload)
        {
            _ = LoadProductsAsync();
        }
    }

    partial void OnSelectedCategoryFilterChanged(LookupItemDto? value)
    {
        if (!_suppressFilterReload)
        {
            _ = LoadProductsAsync();
        }
    }

    partial void OnSelectedSalesGroupFilterChanged(SalesGroupLookupDto? value)
    {
        if (!_suppressFilterReload)
        {
            _ = LoadProductsAsync();
        }
    }

    [RelayCommand]
    private void SetStatusFilter(string filterKey)
    {
        StatusFilter = filterKey switch
        {
            "low" => ProductStatusFilter.LowStockOnly,
            "inactive" => ProductStatusFilter.InactiveOnly,
            "all" => ProductStatusFilter.All,
            _ => ProductStatusFilter.ActiveOnly,
        };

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

        IsStockAdjustOpen = false;
        _stockAdjustProductId = null;
        await LoadProductsAsync();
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
        IsDeleteConfirmOpen = false;
        _deleteConfirmProductId = null;
        DeleteConfirmProductName = string.Empty;

        BannerMessage = null;
        var result = await _setProductActive.HandleAsync(productId, false);
        if (result.IsFailure)
        {
            BannerMessage = result.Error.Message;
            return;
        }

        await LoadProductsAsync();
    }

    [RelayCommand]
    private void CancelDeleteProduct()
    {
        IsDeleteConfirmOpen = false;
        _deleteConfirmProductId = null;
        DeleteConfirmProductName = string.Empty;
    }

    private async Task ReloadAllAsync()
    {
        await LoadLookupsAsync();
        await LoadProductsAsync();
    }

    private async Task LoadLookupsAsync()
    {
        _latestLookups = await _getLookups.HandleAsync();

        var previousCategoryId = SelectedCategoryFilter?.Id ?? Guid.Empty;
        var previousGroupId = SelectedSalesGroupFilter?.Id ?? Guid.Empty;

        _suppressFilterReload = true;
        try
        {
            CategoryFilters.Clear();
            CategoryFilters.Add(AllCategoriesOption);
            foreach (var cat in _latestLookups.Categories)
            {
                CategoryFilters.Add(cat);
            }

            SelectedCategoryFilter = CategoryFilters.FirstOrDefault(c => c.Id == previousCategoryId)
                ?? AllCategoriesOption;

            SalesGroupFilters.Clear();
            SalesGroupFilters.Add(AllGroupsOption);
            foreach (var group in _latestLookups.SalesGroups)
            {
                SalesGroupFilters.Add(group);
            }

            SelectedSalesGroupFilter = SalesGroupFilters.FirstOrDefault(g => g.Id == previousGroupId)
                ?? AllGroupsOption;
        }
        finally
        {
            _suppressFilterReload = false;
        }
    }

    private async Task LoadProductsAsync()
    {
        IsLoading = true;
        OnPropertyChanged(nameof(IsEmpty));
        try
        {
            var filter = new ProductFilter(
                SearchText: SearchText,
                Status: StatusFilter,
                CategoryId: SelectedCategoryFilter is { Id: var cid } && cid != Guid.Empty ? cid : null,
                SalesGroupId: SelectedSalesGroupFilter is { Id: var gid } && gid != Guid.Empty ? gid : null);

            var items = await _getProducts.HandleAsync(filter);

            Products.Clear();
            foreach (var item in items)
            {
                Products.Add(new ProductRowViewModel(
                    item,
                    onEdit: row => _ = OpenEditProductAsync(row.Id),
                    onAdjustStock: OpenStockAdjustModal,
                    onToggleActive: HandleToggleActiveRequested));
            }

            ShownCount = Products.Count;
            LowStockCount = Products.Count(p => p.IsLowStock || p.IsNegativeStock);
            GroupedProductsCount = Products.Count(p => p.HasSalesGroups);
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(IsEmpty));
            OnPropertyChanged(nameof(HasProducts));
        }
    }

    private async Task OpenEditProductAsync(Guid productId)
    {
        BannerMessage = null;
        await LoadLookupsAsync();
        var detail = await _getProductById.HandleAsync(productId);
        if (detail is null)
        {
            BannerMessage = "No se encontró el producto seleccionado.";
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

    private void HandleToggleActiveRequested(ProductRowViewModel row)
    {
        if (row.IsActive)
        {
            _deleteConfirmProductId = row.Id;
            DeleteConfirmProductName = row.Name;
            IsDeleteConfirmOpen = true;
            return;
        }

        _ = RestoreProductAsync(row.Id);
    }

    private async Task RestoreProductAsync(Guid productId)
    {
        BannerMessage = null;
        var result = await _setProductActive.HandleAsync(productId, true);
        if (result.IsFailure)
        {
            BannerMessage = result.Error.Message;
            return;
        }

        await LoadProductsAsync();
    }
}
