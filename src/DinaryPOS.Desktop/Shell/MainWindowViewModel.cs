using System.Data.Common;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Application.Features.Expenses.Recurring;
using DinaryPOS.Application.Features.Users;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Features.CashRegister;
using DinaryPOS.Desktop.Features.Dashboard;
using DinaryPOS.Desktop.Features.Expenses;
using DinaryPOS.Desktop.Features.Inventory;
using DinaryPOS.Desktop.Features.InventoryCounts;
using DinaryPOS.Desktop.Features.Pos;
using DinaryPOS.Desktop.Features.Purchases;
using DinaryPOS.Desktop.Features.Reports;
using DinaryPOS.Desktop.Features.Settings;
using DinaryPOS.Desktop.Features.Suppliers;
using DinaryPOS.Desktop.Features.Users;
using DinaryPOS.Desktop.Navigation;
using DinaryPOS.Desktop.Services;
using DinaryPOS.Domain.Users;

namespace DinaryPOS.Desktop.Shell;

public sealed partial class MainWindowViewModel : ViewModelBase
{
    private readonly INavigationService _navigationService;
    private readonly IUserPreferencesStorage _preferencesStorage;
    private readonly PurchasesHubViewModel _purchasesHub;
    private readonly InventoryCountsHubViewModel _inventoryCountsHub;
    private readonly ProcessDueRecurringExpensesHandler _processRecurringExpenses;
    private readonly GetAuthStatusHandler _getAuthStatus;
    private readonly SetupInitialAdminHandler _setupInitialAdmin;
    private readonly LoginHandler _loginHandler;
    private readonly LogoutHandler _logoutHandler;
    private readonly ICurrentUserService _currentUserService;
    private readonly IReadOnlyList<NavigationItem> _allNodes;
    private bool _hasProcessedStartupRecurringExpenses;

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

    // Auth / session views
    [ObservableProperty]
    private bool _isInitializingAuth = true;

    [ObservableProperty]
    private bool _isInitialSetupVisible;

    [ObservableProperty]
    private bool _isLoginVisible;

    [ObservableProperty]
    private bool _isAuthenticated;

    [ObservableProperty]
    private bool _isSubmittingAuth;

    // Initial setup form
    [ObservableProperty]
    private string _setupFullName = string.Empty;

    [ObservableProperty]
    private string _setupUsername = string.Empty;

    [ObservableProperty]
    private string _setupEmail = string.Empty;

    [ObservableProperty]
    private string _setupPassword = string.Empty;

    [ObservableProperty]
    private string _setupConfirmPassword = string.Empty;

    [ObservableProperty]
    private bool _setupRememberSession = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSetupError))]
    private string? _setupError;

    // Login form
    [ObservableProperty]
    private string _loginUsername = string.Empty;

    [ObservableProperty]
    private string _loginPassword = string.Empty;

    [ObservableProperty]
    private bool _loginRememberSession = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLoginError))]
    private string? _loginError;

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
        ProcessDueRecurringExpensesHandler processRecurringExpenses,
        GetAuthStatusHandler getAuthStatus,
        SetupInitialAdminHandler setupInitialAdmin,
        LoginHandler loginHandler,
        LogoutHandler logoutHandler,
        ICurrentUserService currentUserService)
    {
        _navigationService = navigationService;
        _preferencesStorage = preferencesStorage;
        _purchasesHub = purchasesHub;
        _inventoryCountsHub = inventoryCountsHub;
        _processRecurringExpenses = processRecurringExpenses;
        _getAuthStatus = getAuthStatus;
        _setupInitialAdmin = setupInitialAdmin;
        _loginHandler = loginHandler;
        _logoutHandler = logoutHandler;
        _currentUserService = currentUserService;
        Toast = toastService;
        _isDarkTheme = _preferencesStorage.Load().Theme == AppThemePreference.Dark;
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

    public bool HasPendingPurchaseAutoSave => _purchasesHub.HasPendingAutoSaveDraft;

    public bool HasPendingInventoryCountAutoSave => _inventoryCountsHub.HasPendingAutoSaveDraft;

    public bool HasPendingAutoSave => HasPendingPurchaseAutoSave || HasPendingInventoryCountAutoSave;

    public bool HasSetupError => !string.IsNullOrWhiteSpace(SetupError);

    public bool HasLoginError => !string.IsNullOrWhiteSpace(LoginError);

    public double SidebarWidth => IsSidebarExpanded ? 244 : 56;

    public bool IsSidebarCollapsed => !IsSidebarExpanded;

    public bool HasBreadcrumb => !string.IsNullOrWhiteSpace(CurrentBreadcrumb);

    public string ThemeButtonLabel => IsDarkTheme ? "Modo claro" : "Modo oscuro";

    public static string MenuIconData => AppIcons.Menu;

    public static string ThemeIconData => AppIcons.ThemeToggle;

    public static string LogoutIconData => AppIcons.Logout;

    public async Task InitializeSessionAsync()
    {
        IsInitializingAuth = true;
        try
        {
            var status = await _getAuthStatus.HandleAsync();
            switch (status.State)
            {
                case AuthStartupState.NeedsInitialSetup:
                    IsAuthenticated = false;
                    IsLoginVisible = false;
                    IsInitialSetupVisible = true;
                    break;
                case AuthStartupState.Authenticated:
                    EnterAuthenticatedWorkspace(navigateToDashboard: true);
                    break;
                default:
                    IsAuthenticated = false;
                    IsInitialSetupVisible = false;
                    IsLoginVisible = true;
                    break;
            }
        }
        finally
        {
            IsInitializingAuth = false;
        }
    }

    [RelayCommand]
    private async Task SubmitInitialSetupAsync()
    {
        if (IsSubmittingAuth)
        {
            return;
        }

        SetupError = null;
        if (!string.Equals(SetupPassword, SetupConfirmPassword, StringComparison.Ordinal))
        {
            SetupError = "Las contraseñas no coinciden.";
            return;
        }

        IsSubmittingAuth = true;
        try
        {
            var result = await _setupInitialAdmin.HandleAsync(new SetupInitialAdminRequest(
                FullName: SetupFullName,
                Username: SetupUsername,
                Email: SetupEmail,
                Password: SetupPassword,
                RememberSession: SetupRememberSession));

            if (result.IsFailure)
            {
                SetupError = result.Error.Message;
                return;
            }

            SetupPassword = string.Empty;
            SetupConfirmPassword = string.Empty;
            EnterAuthenticatedWorkspace(navigateToDashboard: true);
            Toast.ShowSuccess($"Cuenta principal creada. Bienvenido, {result.Value.FullName}.");
        }
        finally
        {
            IsSubmittingAuth = false;
        }
    }

    [RelayCommand]
    private async Task SubmitLoginAsync()
    {
        if (IsSubmittingAuth)
        {
            return;
        }

        LoginError = null;
        IsSubmittingAuth = true;
        try
        {
            var result = await _loginHandler.HandleAsync(new LoginRequest(
                Username: LoginUsername,
                Password: LoginPassword,
                RememberSession: LoginRememberSession));

            if (result.IsFailure)
            {
                LoginError = result.Error.Message;
                return;
            }

            LoginPassword = string.Empty;
            EnterAuthenticatedWorkspace(navigateToDashboard: true);
            Toast.ShowSuccess($"Sesión iniciada como {result.Value.FullName}.");
        }
        finally
        {
            IsSubmittingAuth = false;
        }
    }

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
        LoginPassword = string.Empty;
        LoginError = null;
        IsAuthenticated = false;
        IsInitialSetupVisible = false;
        IsLoginVisible = true;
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
    }

    [RelayCommand]
    private void DismissToast() => Toast.Dismiss();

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

        var existing = _preferencesStorage.Load();
        _preferencesStorage.Save(existing with
        {
            Theme = IsDarkTheme ? AppThemePreference.Dark : AppThemePreference.Light,
        });
    }

    private void EnterAuthenticatedWorkspace(bool navigateToDashboard)
    {
        IsInitialSetupVisible = false;
        IsLoginVisible = false;
        IsAuthenticated = true;
        SyncCurrentUserState();

        if (navigateToDashboard)
        {
            SelectLeafItem(_allNodes.First(i => i.ModuleKey == "dashboard"));
        }

        if (!_hasProcessedStartupRecurringExpenses)
        {
            _hasProcessedStartupRecurringExpenses = true;
            _ = ProcessStartupRecurringExpensesAsync();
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
