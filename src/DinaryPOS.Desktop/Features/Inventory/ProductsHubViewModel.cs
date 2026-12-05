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

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsProductsTab))]
    [NotifyPropertyChangedFor(nameof(IsCategoriesTab))]
    [NotifyPropertyChangedFor(nameof(IsSalesGroupsTab))]
    [NotifyPropertyChangedFor(nameof(ActiveTabViewModel))]
    private string _activeTab = "products";

    public ProductsHubViewModel(
        InventoryViewModel inventoryViewModel,
        CategoriesViewModel categoriesViewModel,
        SalesGroupsViewModel salesGroupsViewModel)
    {
        _inventoryViewModel = inventoryViewModel;
        _categoriesViewModel = categoriesViewModel;
        _salesGroupsViewModel = salesGroupsViewModel;
    }

    public override string ModuleKey => "inventory";

    public override string Title => "Productos";

    public override string Subtitle => "Catálogo de productos, categorías y grupos de venta para Punto de Venta.";

    public override string IconData => AppIcons.Inventory;

    public override string StatusLabel => "Activo";

    public bool IsProductsTab => ActiveTab == "products";

    public bool IsCategoriesTab => ActiveTab == "categories";

    public bool IsSalesGroupsTab => ActiveTab == "sales-groups";

    public PageViewModelBase ActiveTabViewModel => ActiveTab switch
    {
        "categories" => _categoriesViewModel,
        "sales-groups" => _salesGroupsViewModel,
        _ => _inventoryViewModel,
    };

    public override void OnNavigatedTo()
    {
        ActiveTabViewModel.OnNavigatedTo();
    }

    [RelayCommand]
    private void SelectTab(string tab)
    {
        if (ActiveTab == tab)
        {
            return;
        }

        ActiveTab = tab;
        ActiveTabViewModel.OnNavigatedTo();
    }
}
