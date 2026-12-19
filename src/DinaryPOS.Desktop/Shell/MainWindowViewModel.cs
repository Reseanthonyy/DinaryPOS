using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Application.Features.Users;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Features.BusinessIntelligence;
using DinaryPOS.Desktop.Features.CashRegister;
using DinaryPOS.Desktop.Features.Customers;
using DinaryPOS.Desktop.Features.Dashboard;
using DinaryPOS.Desktop.Features.Expenses;
using DinaryPOS.Desktop.Features.Inventory;
using DinaryPOS.Desktop.Features.InventoryCounts;
using DinaryPOS.Desktop.Features.Pos;
using DinaryPOS.Desktop.Features.Printing;
using DinaryPOS.Desktop.Features.Purchases;
using DinaryPOS.Desktop.Features.Quotations;
using DinaryPOS.Desktop.Features.Reports;
using DinaryPOS.Desktop.Features.Settings;
using DinaryPOS.Desktop.Features.Shrinkages;
using DinaryPOS.Desktop.Features.Suppliers;
using DinaryPOS.Desktop.Features.Users;
using DinaryPOS.Desktop.Navigation;
using DinaryPOS.Desktop.Services;
using DinaryPOS.Domain.Users;
using System.Data.Common;

namespace DinaryPOS.Desktop.Shell;

public sealed partial class MainWindowViewModel : ViewModelBase
{
    private readonly INavigationService _navigationService;
    private readonly IAppThemeService _themeService;
    private readonly PurchasesHubViewModel _purchasesHub;
    private readonly InventoryCountsHubViewModel _inventoryCountsHub;
    private readonly ShrinkagesHubViewModel? _shrinkagesHub;
    private readonly LogoutHandler _logoutHandler;
    private readonly ICurrentUserService _currentUserService;
    private readonly IReadOnlyList<NavigationItem> _allNodes;

    [ObservableProperty]
    private PageViewModelBase? _currentPage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBreadcrumb))]
    private string? _currentBreadcrumb;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SidebarWidth))]
    [NotifyPropertyChangedFor(nameof(IsSidebarCollapsed))]
    private bool _isSidebarExpanded = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ThemeButtonLabel))]
    private bool _isDarkTheme;

    [ObservableProperty]
    private bool _isAuthenticated;

    // Active user display
    [ObservableProperty]
    private string _activeUserName = string.Empty;

    [ObservableProperty]
    private string _activeUserInitials = string.Empty;

    [ObservableProperty]
    private string _activeUserRoleLabel = string.Empty;

    [ObservableProperty]
    private bool _isAdministrator;

    public MainWindowViewModel(
        INavigationService navigationService,
        IToastService toastService,
        IUserPreferencesStorage preferencesStorage,
        PurchasesHubViewModel purchasesHub,
        InventoryCountsHubViewModel inventoryCountsHub,
        LogoutHandler logoutHandler,
        ICurrentUserService currentUserService,
        IAppThemeService? themeService = null,
        ShrinkagesHubViewModel? shrinkagesHub = null,
        TicketPreviewViewModel? ticketPreview = null)
    {
        _navigationService = navigationService;
        _themeService = themeService ?? new AppThemeService(preferencesStorage);
        _purchasesHub = purchasesHub;
        _inventoryCountsHub = inventoryCountsHub;
        _shrinkagesHub = shrinkagesHub;
        _logoutHandler = logoutHandler;
        _currentUserService = currentUserService;
        Toast = toastService;
        TicketPreview = ticketPreview;
        _isDarkTheme = _themeService.IsEffectiveDarkTheme;
        _themeService.AppearanceChanged += (_, _) => IsDarkTheme = _themeService.IsEffectiveDarkTheme;
        _navigationService.CurrentPageChanged += OnCurrentPageChanged;
        _currentUserService.CurrentUserChanged += OnCurrentUserChanged;

        NavigationItems =
        [
            new NavigationItem
            {
                ModuleKey = "dashboard",
                Label = "Tablero",
                IconData = AppIcons.Dashboard,
                TargetViewModelType = typeof(DashboardViewModel),
                OnSelected = HandleNavigationItemClick,
            },
            new NavigationItem
            {
                ModuleKey = "business-intelligence",
                Label = "Inteligencia",
                IconData = AppIcons.Intelligence,
                TargetViewModelType = typeof(BusinessIntelligenceHubViewModel),
                OnSelected = HandleNavigationItemClick,
            },
            new NavigationItem
            {
                ModuleKey = "pos",
                Label = "Punto de Venta",
                IconData = AppIcons.Pos,
                TargetViewModelType = typeof(PosViewModel),
                OnSelected = HandleNavigationItemClick,
            },
            new NavigationItem
            {
                ModuleKey = "directories",
                Label = "Directorios",
                IconData = AppIcons.Directories,
                OnSelected = HandleNavigationItemClick,
                Children =
                [
                    new NavigationItem
                    {
                        ModuleKey = "inventory",
                        Label = "Productos",
                        TargetViewModelType = typeof(ProductsHubViewModel),
                        OnSelected = HandleNavigationItemClick,
                    },
                    new NavigationItem
                    {
                        ModuleKey = "suppliers",
                        Label = "Proveedores",
                        TargetViewModelType = typeof(SuppliersViewModel),
                        OnSelected = HandleNavigationItemClick,
                    },
                    new NavigationItem
                    {
                        ModuleKey = "customers",
                        Label = "Clientes",
                        TargetViewModelType = typeof(CustomersViewModel),
                        OnSelected = HandleNavigationItemClick,
                    },
                    new NavigationItem
                    {
                        ModuleKey = "users",
                        Label = "Usuarios",
                        TargetViewModelType = typeof(UsersViewModel),
                        RequiresAdministrator = true,
                        OnSelected = HandleNavigationItemClick,
                    },
                ],
            },
            new NavigationItem
            {
                ModuleKey = "tools-section",
                Label = "Herramientas",
                IconData = AppIcons.Tools,
                OnSelected = HandleNavigationItemClick,
                Children =
                [
                    new NavigationItem
                    {
                        ModuleKey = "purchases",
                        Label = "Compras",
                        TargetViewModelType = typeof(PurchasesHubViewModel),
                        OnSelected = HandleNavigationItemClick,
                    },
                    new NavigationItem
                    {
                        ModuleKey = "expenses",
                        Label = "Gastos",
                        TargetViewModelType = typeof(ExpensesHubViewModel),
                        OnSelected = HandleNavigationItemClick,
                    },
                    new NavigationItem
                    {
                        ModuleKey = "inventory-counts",
                        Label = "Inventariar",
                        TargetViewModelType = typeof(InventoryCountsHubViewModel),
                        OnSelected = HandleNavigationItemClick,
                    },
                    new NavigationItem
                    {
                        ModuleKey = "shrinkages",
                        Label = "Mermas",
                        TargetViewModelType = typeof(ShrinkagesHubViewModel),
                        OnSelected = HandleNavigationItemClick,
                    },
                    new NavigationItem
                    {
                        ModuleKey = "quotations",
                        Label = "Cotizaciones",
                        TargetViewModelType = typeof(QuotationsHubViewModel),
                        OnSelected = HandleNavigationItemClick,
                    },
                ],
            },
            new NavigationItem
            {
                ModuleKey = "reports-section",
                Label = "Reportes",
                IconData = AppIcons.Reports,
                OnSelected = HandleNavigationItemClick,
                Children =
                [
                    new NavigationItem
                    {
                        ModuleKey = "reports-sales-group",
                        Label = "Ventas",
                        OnSelected = HandleNavigationItemClick,
                        Children =
                        [
                            new NavigationItem
                            {
                                ModuleKey = "reports-sales",
                                Label = "Ventas",
                                TargetViewModelType = typeof(SalesReportViewModel),
                                OnSelected = HandleNavigationItemClick,
                            },
                            new NavigationItem
                            {
                                ModuleKey = "reports-sales-collections",
                                Label = "Ventas y cobranza",
                                TargetViewModelType = typeof(SalesCollectionsReportViewModel),
                                OnSelected = HandleNavigationItemClick,
                            },
                            new NavigationItem
                            {
                                ModuleKey = "reports-sales-by-customer",
                                Label = "Ventas por cliente",
                                TargetViewModelType = typeof(SalesByCustomerReportViewModel),
                                OnSelected = HandleNavigationItemClick,
                            },
                        ],
                    },
                    new NavigationItem
                    {
                        ModuleKey = "reports-profit-group",
                        Label = "Ganancias",
                        OnSelected = HandleNavigationItemClick,
                        Children =
                        [
                            new NavigationItem
                            {
                                ModuleKey = "reports-profit-by-product",
                                Label = "Por producto",
                                TargetViewModelType = typeof(ProfitByProductReportViewModel),
                                OnSelected = HandleNavigationItemClick,
                            },
                            new NavigationItem
                            {
                                ModuleKey = "reports-profit-by-customer",
                                Label = "Por cliente",
                                TargetViewModelType = typeof(ProfitByCustomerReportViewModel),
                                OnSelected = HandleNavigationItemClick,
                            },
                            new NavigationItem
                            {
                                ModuleKey = "reports-profit-monthly",
                                Label = "Utilidad mensual",
                                TargetViewModelType = typeof(MonthlyProfitReportViewModel),
                                OnSelected = HandleNavigationItemClick,
                            },
                        ],
                    },
                    new NavigationItem
                    {
                        ModuleKey = "reports-other-group",
                        Label = "Otros",
                        OnSelected = HandleNavigationItemClick,
                        Children =
                        [
                            new NavigationItem
                            {
                                ModuleKey = "cash-register",
                                Label = "Cortes",
                                TargetViewModelType = typeof(CashRegisterViewModel),
                                OnSelected = HandleNavigationItemClick,
                            },
                            new NavigationItem
                            {
                                ModuleKey = "reports-shrinkages",
                                Label = "Mermas",
                                TargetViewModelType = typeof(ShrinkageReportViewModel),
                                OnSelected = HandleNavigationItemClick,
                            },
                        ],
                    },
                ],
            },
            new NavigationItem
            {
                ModuleKey = "settings",
                Label = "Configuración",
                IconData = AppIcons.Settings,
                TargetViewModelType = typeof(SettingsViewModel),
                OnSelected = HandleNavigationItemClick,
            },
        ];

        foreach (var root in NavigationItems)
        {
            root.AttachHierarchy();
        }

        _allNodes = NavigationItems.SelectMany(n => n.Flatten()).ToList();
        SyncCurrentUserState();
    }

    public IReadOnlyList<NavigationItem> NavigationItems { get; }

    public IToastService Toast { get; }

    public TicketPreviewViewModel? TicketPreview { get; }

    public bool HasPendingPurchaseAutoSave => _purchasesHub.HasPendingAutoSaveDraft;

    public bool HasPendingInventoryCountAutoSave => _inventoryCountsHub.HasPendingAutoSaveDraft;

    public bool HasPendingShrinkageAutoSave => _shrinkagesHub?.HasPendingAutoSaveDraft ?? false;

    public bool HasPendingAutoSave => HasPendingPurchaseAutoSave || HasPendingInventoryCountAutoSave || HasPendingShrinkageAutoSave;

    public double SidebarWidth => IsSidebarExpanded ? 244 : 56;

    public bool IsSidebarCollapsed => !IsSidebarExpanded;

    public bool HasBreadcrumb => !string.IsNullOrWhiteSpace(CurrentBreadcrumb);

    public string ThemeButtonLabel => IsDarkTheme ? "Modo claro" : "Modo oscuro";

    public static string MenuIconData => AppIcons.Menu;

    public static string ThemeIconData => AppIcons.ThemeToggle;

    public static string LogoutIconData => AppIcons.Logout;

    public event EventHandler? LoggedOut;

    [RelayCommand]
    private async Task LogoutAsync()
    {
        try
        {
            await AutoSavePendingDraftsAsync();
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or OperationCanceledException)
        {
            // Never block sign-out if auto-save fails unexpectedly
        }

        _logoutHandler.Handle();
        IsAuthenticated = false;
        LoggedOut?.Invoke(this, EventArgs.Empty);
    }

    public Task AutoSavePendingPurchaseDraftAsync() => _purchasesHub.AutoSavePendingDraftAsync();

    public async Task AutoSavePendingDraftsAsync()
    {
        if (HasPendingPurchaseAutoSave)
        {
            await _purchasesHub.AutoSavePendingDraftAsync();
        }

        if (HasPendingInventoryCountAutoSave)
        {
            await _inventoryCountsHub.AutoSavePendingDraftAsync();
        }

        if (HasPendingShrinkageAutoSave && _shrinkagesHub is not null)
        {
            await _shrinkagesHub.AutoSavePendingDraftAsync();
        }
    }

    [RelayCommand]
    private void DismissToast() => Toast.Dismiss();

    [RelayCommand]
    private void ToggleSidebar() => IsSidebarExpanded = !IsSidebarExpanded;

    [RelayCommand]
    private void ToggleTheme() => _themeService.ToggleDarkLight();

    public void EnterAuthenticatedWorkspace(bool navigateToDashboard = true)
    {
        IsDarkTheme = _themeService.IsEffectiveDarkTheme;
        IsAuthenticated = true;
        SyncCurrentUserState();

        if (navigateToDashboard)
        {
            SelectLeafItem(_allNodes.First(i => i.ModuleKey == "dashboard"));
        }
    }

    private void OnCurrentUserChanged(object? sender, EventArgs e) => SyncCurrentUserState();

    private void SyncCurrentUserState()
    {
        var user = _currentUserService.CurrentUser;
        if (user is null)
        {
            ActiveUserName = string.Empty;
            ActiveUserInitials = string.Empty;
            ActiveUserRoleLabel = string.Empty;
            IsAdministrator = false;
        }
        else
        {
            ActiveUserName = user.FullName;
            ActiveUserInitials = ComputeInitials(user.FullName);
            IsAdministrator = user.Role == UserRole.Administrator;
            ActiveUserRoleLabel = IsAdministrator ? "Administrador" : "Cajero";
        }

        foreach (var node in _allNodes)
        {
            node.IsVisible = !node.RequiresAdministrator || IsAdministrator;
        }

        if (IsAuthenticated && !IsAdministrator && CurrentPage is UsersViewModel)
        {
            SelectLeafItem(_allNodes.First(i => i.ModuleKey == "dashboard"));
        }
    }

    private static string ComputeInitials(string fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName))
        {
            return "U";
        }

        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 1)
        {
            return parts[0][..1].ToUpperInvariant();
        }

        return string.Concat(parts[0][0], parts[^1][0]).ToUpperInvariant();
    }

    private void HandleNavigationItemClick(NavigationItem item)
    {
        if (item.HasChildren)
        {
            if (IsSidebarCollapsed)
            {
                IsSidebarExpanded = true;
                CollapseSiblings(item);
                item.IsExpanded = true;
            }
            else
            {
                var nextExpanded = !item.IsExpanded;
                if (nextExpanded)
                {
                    CollapseSiblings(item);
                }

                item.IsExpanded = nextExpanded;
            }

            RefreshSiblingIndicatorSuppression();
            return;
        }

        SelectLeafItem(item);
    }

    private void CollapseSiblings(NavigationItem item)
    {
        var siblings = item.Parent is null ? NavigationItems : item.Parent.Children;
        foreach (var sibling in siblings)
        {
            if (!ReferenceEquals(sibling, item))
            {
                sibling.IsExpanded = false;
            }
        }
    }

    private void SelectLeafItem(NavigationItem item)
    {
        if (item.TargetViewModelType is null)
        {
            return;
        }

        foreach (var node in _allNodes)
        {
            node.IsSelected = ReferenceEquals(node, item);
            node.HasSelectedDescendant = false;
        }

        if (item.Parent is null)
        {
            // Direct top-level item: collapse any expanded section so only this item holds the accent bar
            CollapseSiblings(item);
        }
        else
        {
            for (var parent = item.Parent; parent is not null; parent = parent.Parent)
            {
                CollapseSiblings(parent);
                parent.HasSelectedDescendant = true;
                parent.IsExpanded = true;
            }
        }

        RefreshSiblingIndicatorSuppression();
        CurrentBreadcrumb = item.Level > 0 ? item.BreadcrumbPath : null;
        _navigationService.NavigateTo(item.TargetViewModelType);
    }

    private void SyncSidebarSelection(Type targetViewModelType)
    {
        var matchingNode = _allNodes.FirstOrDefault(n => n.TargetViewModelType == targetViewModelType);
        if (matchingNode is null)
        {
            return;
        }

        foreach (var node in _allNodes)
        {
            node.IsSelected = ReferenceEquals(node, matchingNode);
            node.HasSelectedDescendant = false;
        }

        if (matchingNode.Parent is null)
        {
            CollapseSiblings(matchingNode);
        }
        else
        {
            for (var parent = matchingNode.Parent; parent is not null; parent = parent.Parent)
            {
                CollapseSiblings(parent);
                parent.HasSelectedDescendant = true;
                parent.IsExpanded = true;
            }
        }

        RefreshSiblingIndicatorSuppression();
        CurrentBreadcrumb = matchingNode.Level > 0 ? matchingNode.BreadcrumbPath : null;
    }

    private void RefreshSiblingIndicatorSuppression()
    {
        var hasExpandedTopLevel = NavigationItems.Any(n => n.HasChildren && n.IsExpanded);
        foreach (var root in NavigationItems)
        {
            root.IsSuppressedByExpandedSibling = hasExpandedTopLevel && !root.IsExpanded;
        }
    }

    private void OnCurrentPageChanged(object? sender, PageViewModelBase page)
    {
        CurrentPage = page;
        SyncSidebarSelection(page.GetType());
    }
}
