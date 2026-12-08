using System.Data.Common;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Application.Features.Expenses.Recurring;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Features.CashRegister;
using DinaryPOS.Desktop.Features.Dashboard;
using DinaryPOS.Desktop.Features.Expenses;
using DinaryPOS.Desktop.Features.Inventory;
using DinaryPOS.Desktop.Features.Pos;
using DinaryPOS.Desktop.Features.Purchases;
using DinaryPOS.Desktop.Features.Reports;
using DinaryPOS.Desktop.Features.Settings;
using DinaryPOS.Desktop.Features.Shrinkage;
using DinaryPOS.Desktop.Features.Suppliers;
using DinaryPOS.Desktop.Navigation;
using DinaryPOS.Desktop.Services;

namespace DinaryPOS.Desktop.Shell;

public sealed partial class MainWindowViewModel : ViewModelBase
{
    private readonly INavigationService _navigationService;
    private readonly IUserPreferencesStorage _preferencesStorage;
    private readonly PurchasesHubViewModel _purchasesHub;
    private readonly ShrinkageHubViewModel _shrinkageHub;
    private readonly ProcessDueRecurringExpensesHandler _processRecurringExpenses;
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

    public MainWindowViewModel(
        INavigationService navigationService,
        IToastService toastService,
        IUserPreferencesStorage preferencesStorage,
        PurchasesHubViewModel purchasesHub,
        ShrinkageHubViewModel shrinkageHub,
        ProcessDueRecurringExpensesHandler processRecurringExpenses)
    {
        _navigationService = navigationService;
        _preferencesStorage = preferencesStorage;
        _purchasesHub = purchasesHub;
        _shrinkageHub = shrinkageHub;
        _processRecurringExpenses = processRecurringExpenses;
        Toast = toastService;
        _isDarkTheme = _preferencesStorage.Load().Theme == AppThemePreference.Dark;
        _navigationService.CurrentPageChanged += OnCurrentPageChanged;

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
                ModuleKey = "pos",
                Label = "Punto de Venta",
                IconData = AppIcons.Pos,
                TargetViewModelType = typeof(PosViewModel),
                OnSelected = HandleNavigationItemClick,
            },
            new NavigationItem
            {
                ModuleKey = "cash-register",
                Label = "Cortes de Caja",
                IconData = AppIcons.CashRegister,
                TargetViewModelType = typeof(CashRegisterViewModel),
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
                        ModuleKey = "shrinkage",
                        Label = "Mermas",
                        TargetViewModelType = typeof(ShrinkageHubViewModel),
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

        // Open Tablero by default when the application starts
        SelectLeafItem(_allNodes.First(i => i.ModuleKey == "dashboard"));
        _ = ProcessStartupRecurringExpensesAsync();
    }

    public IReadOnlyList<NavigationItem> NavigationItems { get; }

    public IToastService Toast { get; }

    public bool HasPendingPurchaseAutoSave => _purchasesHub.HasPendingAutoSaveDraft;

    public bool HasPendingShrinkageAutoSave => _shrinkageHub.HasPendingAutoSaveDraft;

    public bool HasPendingAutoSave => HasPendingPurchaseAutoSave || HasPendingShrinkageAutoSave;

    public Task AutoSavePendingPurchaseDraftAsync() => _purchasesHub.AutoSavePendingDraftAsync();

    public async Task AutoSavePendingDraftsAsync()
    {
        if (HasPendingPurchaseAutoSave)
        {
            await _purchasesHub.AutoSavePendingDraftAsync();
        }

        if (HasPendingShrinkageAutoSave)
        {
            await _shrinkageHub.AutoSavePendingDraftAsync();
        }
    }

    private async Task ProcessStartupRecurringExpensesAsync()
    {
        try
        {
            var summary = await _processRecurringExpenses.HandleAsync();
            if (summary.AutoRegisteredCount > 0)
            {
                var label = summary.AutoRegisteredCount == 1
                    ? "Se registró automáticamente 1 gasto fijo."
                    : $"Se registraron automáticamente {summary.AutoRegisteredCount} gastos fijos.";
                Toast.ShowSuccess(label);
            }
        }
        catch (Exception ex) when (ex is DbException or InvalidOperationException or OperationCanceledException)
        {
            // Startup auto-registration should never prevent the shell from opening
        }
    }

    [RelayCommand]
    private void DismissToast() => Toast.Dismiss();

    public double SidebarWidth => IsSidebarExpanded ? 244 : 56;

    public bool IsSidebarCollapsed => !IsSidebarExpanded;

    public bool HasBreadcrumb => !string.IsNullOrWhiteSpace(CurrentBreadcrumb);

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

        _preferencesStorage.Save(new UserPreferences(
            IsDarkTheme ? AppThemePreference.Dark : AppThemePreference.Light));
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
