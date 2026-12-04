using Avalonia.Styling;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Features.CashRegister;
using DinaryPOS.Desktop.Features.Categories;
using DinaryPOS.Desktop.Features.Inventory;
using DinaryPOS.Desktop.Features.Pos;
using DinaryPOS.Desktop.Features.Reports;
using DinaryPOS.Desktop.Features.SalesGroups;
using DinaryPOS.Desktop.Features.Settings;
using DinaryPOS.Desktop.Features.Suppliers;
using DinaryPOS.Desktop.Navigation;

namespace DinaryPOS.Desktop.Shell;

public sealed partial class MainWindowViewModel : ViewModelBase
{
    private readonly INavigationService _navigationService;
    private readonly IReadOnlyList<NavigationItem> _allItems;

    [ObservableProperty]
    private PageViewModelBase? _currentPage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SidebarWidth))]
    [NotifyPropertyChangedFor(nameof(IsSidebarCollapsed))]
    private bool _isSidebarExpanded = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ThemeButtonLabel))]
    private bool _isDarkTheme = true;

    public MainWindowViewModel(INavigationService navigationService)
    {
        _navigationService = navigationService;
        _navigationService.CurrentPageChanged += OnCurrentPageChanged;

        _allItems =
        [
            new NavigationItem
            {
                ModuleKey = "pos",
                Label = "Punto de Venta",
                Group = "Operación",
                IconData = AppIcons.Pos,
                TargetViewModelType = typeof(PosViewModel),
                OnSelected = SelectNavigationItem,
            },
            new NavigationItem
            {
                ModuleKey = "cash-register",
                Label = "Cortes de Caja",
                Group = "Operación",
                IconData = AppIcons.CashRegister,
                TargetViewModelType = typeof(CashRegisterViewModel),
                OnSelected = SelectNavigationItem,
            },
            new NavigationItem
            {
                ModuleKey = "inventory",
                Label = "Inventario",
                Group = "Catálogo",
                IconData = AppIcons.Inventory,
                TargetViewModelType = typeof(InventoryViewModel),
                OnSelected = SelectNavigationItem,
            },
            new NavigationItem
            {
                ModuleKey = "categories",
                Label = "Categorías",
                Group = "Catálogo",
                IconData = AppIcons.Categories,
                TargetViewModelType = typeof(CategoriesViewModel),
                OnSelected = SelectNavigationItem,
            },
            new NavigationItem
            {
                ModuleKey = "suppliers",
                Label = "Proveedores",
                Group = "Catálogo",
                IconData = AppIcons.Suppliers,
                TargetViewModelType = typeof(SuppliersViewModel),
                OnSelected = SelectNavigationItem,
            },
            new NavigationItem
            {
                ModuleKey = "sales-groups",
                Label = "Grupos de Venta",
                Group = "Catálogo",
                IconData = AppIcons.SalesGroups,
                TargetViewModelType = typeof(SalesGroupsViewModel),
                OnSelected = SelectNavigationItem,
            },
            new NavigationItem
            {
                ModuleKey = "reports",
                Label = "Reportes",
                Group = "Administración",
                IconData = AppIcons.Reports,
                TargetViewModelType = typeof(ReportsViewModel),
                OnSelected = SelectNavigationItem,
            },
            new NavigationItem
            {
                ModuleKey = "settings",
                Label = "Configuración",
                Group = "Administración",
                IconData = AppIcons.Settings,
                TargetViewModelType = typeof(SettingsViewModel),
                OnSelected = SelectNavigationItem,
            },
        ];

        NavigationGroups = _allItems
            .GroupBy(i => i.Group)
            .Select((g, index) => new NavigationGroup(g.Key, g.ToList(), ShowDividerWhenCollapsed: index > 0))
            .ToList();

        // Open Inventory by default while it is the active implemented module
        SelectNavigationItem(_allItems.First(i => i.ModuleKey == "inventory"));
    }

    public IReadOnlyList<NavigationGroup> NavigationGroups { get; }

    public double SidebarWidth => IsSidebarExpanded ? 236 : 56;

    public bool IsSidebarCollapsed => !IsSidebarExpanded;

    public string ThemeButtonLabel => IsDarkTheme ? "Modo claro" : "Modo oscuro";

    public static string MenuIconData => AppIcons.Menu;

    public static string ThemeIconData => AppIcons.ThemeToggle;

    [RelayCommand]
    private void ToggleSidebar() => IsSidebarExpanded = !IsSidebarExpanded;

    [RelayCommand]
    private void ToggleTheme()
    {
        IsDarkTheme = !IsDarkTheme;
        if (Avalonia.Application.Current is not null)
        {
            Avalonia.Application.Current.RequestedThemeVariant = IsDarkTheme
                ? ThemeVariant.Dark
                : ThemeVariant.Light;
        }
    }

    private void SelectNavigationItem(NavigationItem item)
    {
        foreach (var nav in _allItems)
        {
            nav.IsSelected = ReferenceEquals(nav, item);
        }

        _navigationService.NavigateTo(item.TargetViewModelType);
    }

    private void OnCurrentPageChanged(object? sender, PageViewModelBase page)
    {
        CurrentPage = page;
    }
}
