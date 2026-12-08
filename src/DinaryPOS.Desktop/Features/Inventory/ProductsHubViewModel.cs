using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Features.Categories;
using DinaryPOS.Desktop.Features.SalesGroups;

namespace DinaryPOS.Desktop.Features.Inventory;

public sealed partial class ProductsHubViewModel : PageViewModelBase
{
    private readonly InventoryViewModel _inventoryViewModel;
    private readonly CategoriesViewModel _categoriesViewModel;
    private readonly SalesGroupsViewModel _salesGroupsViewModel;
    private readonly CatalogImportViewModel _catalogImportViewModel;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsProductsTab))]
    [NotifyPropertyChangedFor(nameof(IsCategoriesTab))]
    [NotifyPropertyChangedFor(nameof(IsSalesGroupsTab))]
    [NotifyPropertyChangedFor(nameof(ActiveTabViewModel))]
    private string _activeTab = "products";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowTabStrip))]
    [NotifyPropertyChangedFor(nameof(IsProductsTab))]
    [NotifyPropertyChangedFor(nameof(IsCategoriesTab))]
    [NotifyPropertyChangedFor(nameof(IsSalesGroupsTab))]
    [NotifyPropertyChangedFor(nameof(ActiveTabViewModel))]
    private bool _isImportingCatalog;

    public ProductsHubViewModel(
        InventoryViewModel inventoryViewModel,
        CategoriesViewModel categoriesViewModel,
        SalesGroupsViewModel salesGroupsViewModel,
        CatalogImportViewModel catalogImportViewModel)
    {
        _inventoryViewModel = inventoryViewModel;
        _categoriesViewModel = categoriesViewModel;
        _salesGroupsViewModel = salesGroupsViewModel;
        _catalogImportViewModel = catalogImportViewModel;

        _inventoryViewModel.ImportRequested += (_, _) => OpenCatalogImport();
        _catalogImportViewModel.BackRequested += (_, _) => ReturnFromImport();
    }

    public override string ModuleKey => "inventory";

    public override string Title => "Productos";

    public override string Subtitle => "Catálogo de productos, categorías y grupos de venta para Punto de Venta.";

    public override string IconData => AppIcons.Inventory;

    public override string StatusLabel => "Activo";

    public bool ShowTabStrip => !IsImportingCatalog;

    public bool IsProductsTab => !IsImportingCatalog && ActiveTab == "products";

    public bool IsCategoriesTab => !IsImportingCatalog && ActiveTab == "categories";

    public bool IsSalesGroupsTab => !IsImportingCatalog && ActiveTab == "sales-groups";

    public PageViewModelBase ActiveTabViewModel => IsImportingCatalog
        ? _catalogImportViewModel
        : ActiveTab switch
        {
            "categories" => _categoriesViewModel,
            "sales-groups" => _salesGroupsViewModel,
            _ => _inventoryViewModel,
        };

    public override void OnNavigatedTo()
    {
        if (!IsImportingCatalog)
        {
            ActiveTabViewModel.OnNavigatedTo();
        }
    }

    [RelayCommand]
    private void SelectTab(string tab)
    {
        if (!IsImportingCatalog && ActiveTab == tab)
        {
            return;
        }

        IsImportingCatalog = false;
        ActiveTab = tab;
        ActiveTabViewModel.OnNavigatedTo();
    }

    private void OpenCatalogImport()
    {
        _catalogImportViewModel.Reset();
        IsImportingCatalog = true;
    }

    private void ReturnFromImport()
    {
        IsImportingCatalog = false;
        ActiveTab = "products";
        _inventoryViewModel.OnNavigatedTo();
    }
}
