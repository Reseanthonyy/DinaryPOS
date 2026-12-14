using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Application.Common.Pagination;
using DinaryPOS.Application.Features.Expenses.ConfirmRecurringPayment;
using DinaryPOS.Application.Features.Expenses.GetExpenseCategories;
using DinaryPOS.Application.Features.Expenses.GetExpenses;
using DinaryPOS.Application.Features.Expenses.GetRecurringExpenses;
using DinaryPOS.Application.Features.Expenses.ProcessDueRecurringExpenses;
using DinaryPOS.Application.Features.Expenses.SaveExpense;
using DinaryPOS.Application.Features.Expenses.SaveExpenseCategory;
using DinaryPOS.Application.Features.Expenses.SaveRecurringExpense;
using DinaryPOS.Application.Features.Inventory.GetProducts;
using DinaryPOS.Application.Features.InventoryCounts.CompleteInventoryCountDraft;
using DinaryPOS.Application.Features.InventoryCounts.DeleteInventoryCountDraft;
using DinaryPOS.Application.Features.InventoryCounts.GetInventoryCountCatalog;
using DinaryPOS.Application.Features.InventoryCounts.GetInventoryCountDetail;
using DinaryPOS.Application.Features.InventoryCounts.GetInventoryCounts;
using DinaryPOS.Application.Features.InventoryCounts.SaveInventoryCount;
using DinaryPOS.Application.Features.Purchases.DeletePurchaseDraft;
using DinaryPOS.Application.Features.Purchases.GetPurchaseCatalog;
using DinaryPOS.Application.Features.Purchases.GetPurchaseDetail;
using DinaryPOS.Application.Features.Purchases.GetPurchases;
using DinaryPOS.Application.Features.Purchases.SavePurchase;
using DinaryPOS.Application.Features.Suppliers.GetSuppliers;
using DinaryPOS.Application.Features.Users;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Features.Auth;
using DinaryPOS.Desktop.Features.InventoryCounts;
using DinaryPOS.Desktop.Features.Purchases;
using DinaryPOS.Desktop.Features.Users;
using DinaryPOS.Desktop.Navigation;
using DinaryPOS.Desktop.Shell;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Users;
using Xunit;

namespace DinaryPOS.Desktop.Tests;

public sealed class UsersViewModelTests
{
    private sealed class FakeUserRepository : IUserRepository
    {
        public List<User> Users { get; } = [];

        public Task<bool> AnyUsersAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(Users.Count > 0);

        public Task<User?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(Users.FirstOrDefault(u => u.Id == id));

        public Task<User?> GetByUsernameAsync(string normalizedUsername, CancellationToken cancellationToken = default)
            => Task.FromResult(Users.FirstOrDefault(u => u.NormalizedUsername == normalizedUsername));

        public Task<IReadOnlyList<UserSummaryDto>> GetUsersAsync(
            string? searchText = null,
            bool? isActiveFilter = null,
            CancellationToken cancellationToken = default)
        {
            IEnumerable<User> query = Users;
            if (isActiveFilter.HasValue)
            {
                query = query.Where(u => u.IsActive == isActiveFilter.Value);
            }

            if (!string.IsNullOrWhiteSpace(searchText))
            {
                query = query.Where(u =>
                    u.FullName.Contains(searchText, StringComparison.OrdinalIgnoreCase) ||
                    u.Username.Contains(searchText, StringComparison.OrdinalIgnoreCase) ||
                    (u.Email?.Contains(searchText, StringComparison.OrdinalIgnoreCase) ?? false));
            }

            IReadOnlyList<UserSummaryDto> rows = query
                .OrderByDescending(u => u.IsActive)
                .ThenBy(u => u.FullName)
                .Select(u => new UserSummaryDto(u.Id, u.FullName, u.Username, u.Email, u.Role, u.IsActive, u.LastLoginAtUtc, u.CreatedAtUtc))
                .ToList();
            return Task.FromResult(rows);
        }

        public Task<IReadOnlyList<UserLookupDto>> GetUserFilterOptionsAsync(CancellationToken cancellationToken = default)
        {
            IReadOnlyList<UserLookupDto> rows = Users
                .Select(u => new UserLookupDto(u.Id, u.FullName, u.Username, u.IsActive))
                .ToList();
            return Task.FromResult(rows);
        }

        public Task<bool> UsernameExistsAsync(string normalizedUsername, Guid? excludeUserId = null, CancellationToken cancellationToken = default)
            => Task.FromResult(Users.Any(u => u.NormalizedUsername == normalizedUsername && u.Id != excludeUserId));

        public Task<int> CountActiveAdministratorsAsync(Guid? excludeUserId = null, CancellationToken cancellationToken = default)
            => Task.FromResult(Users.Count(u => u.IsActive && u.Role == UserRole.Administrator && u.Id != excludeUserId));

        public Task AddAsync(User user, CancellationToken cancellationToken = default)
        {
            Users.Add(user);
            return Task.CompletedTask;
        }

        public Task UpdateAsync(User user, CancellationToken cancellationToken = default)
        {
            var idx = Users.FindIndex(u => u.Id == user.Id);
            if (idx >= 0)
            {
                Users[idx] = user;
            }

            return Task.CompletedTask;
        }
    }

    private sealed class FakePasswordHasher : IPasswordHasher
    {
        public string Hash(string plainPassword) => $"HASH:{plainPassword}";

        public bool Verify(string plainPassword, string passwordHash)
            => string.Equals(passwordHash, $"HASH:{plainPassword}", StringComparison.Ordinal);
    }

    private sealed class FakePreferencesStorage : IUserPreferencesStorage
    {
        public UserPreferences Current { get; set; } = new();

        public UserPreferences Load() => Current;

        public void Save(UserPreferences preferences) => Current = preferences;
    }

    private sealed class FakeShellNavigationService : INavigationService
    {
        public List<Type> NavigatedTypes { get; } = [];

        public PageViewModelBase? CurrentPage => null;

        public event EventHandler<PageViewModelBase>? CurrentPageChanged
        {
            add { }
            remove { }
        }

        public void NavigateTo(Type viewModelType) => NavigatedTypes.Add(viewModelType);

        public void NavigateTo<TViewModel>() where TViewModel : PageViewModelBase
            => NavigatedTypes.Add(typeof(TViewModel));
    }

    private sealed class StubExpenseRepository : IExpenseRepository
    {
        public Task<IReadOnlyList<ExpenseCategoryDto>> GetCategoriesAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<ExpenseCategoryDto>>([]);

        public Task<Result<Guid>> SaveCategoryAsync(SaveExpenseCategoryRequest request, DateTimeOffset utcNow, CancellationToken cancellationToken = default)
            => Task.FromResult(Result.Success(Guid.CreateVersion7()));

        public Task<Result> DeleteCategoryAsync(Guid categoryId, CancellationToken cancellationToken = default)
            => Task.FromResult(Result.Success());

        public Task<ExpensesQueryResult> GetExpensesAsync(
            ExpensesFilter filter,
            PageRequest? pageRequest = null,
            CancellationToken cancellationToken = default)
            => Task.FromResult(new ExpensesQueryResult([], 0, 0m, 1, pageRequest?.NormalizedPageSize));

        public Task<Result<Guid>> SaveExpenseAsync(SaveExpenseRequest request, DateTimeOffset utcNow, CancellationToken cancellationToken = default)
            => Task.FromResult(Result.Success(Guid.CreateVersion7()));

        public Task<Result> DeleteExpenseAsync(Guid expenseId, CancellationToken cancellationToken = default)
            => Task.FromResult(Result.Success());

        public Task<IReadOnlyList<RecurringExpenseDto>> GetRecurringExpensesAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<RecurringExpenseDto>>([]);

        public Task<Result<Guid>> SaveRecurringExpenseAsync(SaveRecurringExpenseRequest request, DateOnly localToday, DateTimeOffset utcNow, CancellationToken cancellationToken = default)
            => Task.FromResult(Result.Success(Guid.CreateVersion7()));

        public Task<Result> DeleteRecurringExpenseAsync(Guid id, CancellationToken cancellationToken = default)
            => Task.FromResult(Result.Success());

        public Task<Result> SetRecurringActiveAsync(Guid id, bool isActive, DateOnly localToday, DateTimeOffset utcNow, CancellationToken cancellationToken = default)
            => Task.FromResult(Result.Success());

        public Task<RecurringProcessSummaryDto> ProcessDueRecurringExpensesAsync(DateOnly localToday, DateTimeOffset utcNow, CancellationToken cancellationToken = default)
            => Task.FromResult(new RecurringProcessSummaryDto(0, 0m, []));

        public Task<Result<Guid>> ConfirmRecurringPaymentAsync(ConfirmRecurringPaymentRequest request, DateTimeOffset utcNow, CancellationToken cancellationToken = default)
            => Task.FromResult(Result.Success(Guid.CreateVersion7()));

        public Task<Result> SkipRecurringPeriodAsync(Guid recurringExpenseId, DateTimeOffset utcNow, CancellationToken cancellationToken = default)
            => Task.FromResult(Result.Success());
    }

    private static (
        MainWindowViewModel Shell,
        AuthViewModel AuthVm,
        GetAuthStatusHandler GetAuthStatus,
        UsersViewModel UsersVm,
        FakeUserRepository UserRepo,
        FakePreferencesStorage Prefs,
        CurrentUserService CurrentUser,
        FakeShellNavigationService Nav,
        FakeToastService Toast) CreateHarness()
    {
        var userRepo = new FakeUserRepository();
        var hasher = new FakePasswordHasher();
        var prefs = new FakePreferencesStorage();
        var currentUser = new CurrentUserService();
        var nav = new FakeShellNavigationService();
        var toast = new FakeToastService();

        var getAuthStatus = new GetAuthStatusHandler(userRepo, prefs, currentUser);
        var setupAdmin = new SetupInitialAdminHandler(userRepo, hasher, prefs, currentUser, TimeProvider.System);
        var login = new LoginHandler(userRepo, hasher, prefs, currentUser, TimeProvider.System);
        var logout = new LogoutHandler(currentUser);
        var getUsers = new GetUsersHandler(userRepo);
        var saveUser = new SaveUserHandler(userRepo, hasher, currentUser, TimeProvider.System);
        var toggleActive = new ToggleUserActiveHandler(userRepo, currentUser, TimeProvider.System);

        var inventoryRepo = new FakeInventoryRepository();
        var supplierRepo = new FakeSupplierRepository();
        var purchaseRepo = new FakePurchaseRepository(inventoryRepo);
        var inventoryCountRepo = new FakeInventoryCountRepository(inventoryRepo);
        var getProducts = new GetProductsHandler(inventoryRepo, new FakeProductImageStorage());
        var getPurchaseCatalog = new GetPurchaseCatalogHandler(purchaseRepo);
        var getSuppliers = new GetSuppliersHandler(supplierRepo);
        var getPurchases = new GetPurchasesHandler(purchaseRepo);
        var getPurchaseDetail = new GetPurchaseDetailHandler(purchaseRepo);
        var savePurchase = new SavePurchaseHandler(purchaseRepo, TimeProvider.System, currentUser);
        var purchasesHub = new PurchasesHubViewModel(
            new PurchaseDraftsViewModel(getPurchases, getPurchaseDetail, new DeletePurchaseDraftHandler(purchaseRepo), toast),
            new PurchaseCreateViewModel(getPurchaseCatalog, getSuppliers, getPurchaseDetail, savePurchase, toast),
            new CompletedPurchasesViewModel(getPurchases, getPurchaseDetail));

        var getInventoryCountCatalog = new GetInventoryCountCatalogHandler(inventoryCountRepo);
        var getInventoryCounts = new GetInventoryCountsHandler(inventoryCountRepo);
        var getInventoryCountDetail = new GetInventoryCountDetailHandler(inventoryCountRepo);
        var saveInventoryCount = new SaveInventoryCountHandler(inventoryCountRepo, TimeProvider.System, currentUser);
        var completeInventoryCountDraft = new CompleteInventoryCountDraftHandler(inventoryCountRepo, TimeProvider.System, currentUser);
        var inventoryCountsHub = new InventoryCountsHubViewModel(
            new InventoryCountDraftsViewModel(getInventoryCounts, getInventoryCountDetail, completeInventoryCountDraft, new DeleteInventoryCountDraftHandler(inventoryCountRepo), toast),
            new InventoryCountCreateViewModel(getInventoryCountCatalog, getSuppliers, getInventoryCountDetail, saveInventoryCount, toast),
            new CompletedInventoryCountsViewModel(getInventoryCounts, getInventoryCountDetail));

        var processRecurring = new ProcessDueRecurringExpensesHandler(new StubExpenseRepository(), TimeProvider.System);

        var shell = new MainWindowViewModel(
            nav,
            toast,
            prefs,
            purchasesHub,
            inventoryCountsHub,
            processRecurring,
            logout,
            currentUser);

        var authVm = new AuthViewModel(setupAdmin, login, prefs);
        var usersVm = new UsersViewModel(getUsers, saveUser, toggleActive, currentUser, toast);

        return (shell, authVm, getAuthStatus, usersVm, userRepo, prefs, currentUser, nav, toast);
    }

    [Fact]
    public async Task UsersViewModel_CreateMismatchEditAndToggleActive_ShouldUpdateListAndShowErrors()
    {
        var (_, _, _, usersVm, userRepo, _, currentUser, _, toast) = CreateHarness();
        var admin = User.Create("Rosa Admin", "rosa", "HASH:1234", UserRole.Administrator, null, DateTimeOffset.UtcNow).Value;
        userRepo.Users.Add(admin);
        currentUser.SetCurrentUser(new AuthenticatedUser(admin.Id, admin.FullName, admin.Username, admin.Role));

        await usersVm.LoadAsync();
        Assert.Single(usersVm.Users);

        // Password mismatch blocked inline
        usersVm.NewUserCommand.Execute(null);
        usersVm.EditorFullName = "Sofía Cajera";
        usersVm.EditorUsername = "sofia";
        usersVm.EditorPassword = "1234";
        usersVm.EditorConfirmPassword = "9999";
        await usersVm.SaveUserCommand.ExecuteAsync(null);
        Assert.True(usersVm.HasEditorError);
        Assert.True(usersVm.IsEditorOpen);

        // Matching passwords create user
        usersVm.EditorConfirmPassword = "1234";
        await usersVm.SaveUserCommand.ExecuteAsync(null);
        Assert.False(usersVm.IsEditorOpen);
        Assert.Equal(2, usersVm.Users.Count);
        Assert.Contains("creado", toast.Message, StringComparison.OrdinalIgnoreCase);

        // Deactivate Sofia
        var sofiaRow = usersVm.Users.First(u => u.Username == "sofia");
        sofiaRow.ToggleActiveCommand.Execute(null);
        Assert.True(usersVm.IsToggleConfirmOpen);
        await usersVm.ConfirmToggleActiveCommand.ExecuteAsync(null);
        Assert.False(usersVm.IsToggleConfirmOpen);
        Assert.False(usersVm.Users.First(u => u.Username == "sofia").IsActive);
    }

    [Fact]
    public async Task AuthAndShell_AuthFlowRoleVisibilityThemeAndLogout_ShouldBehaveCorrectly()
    {
        var (shell, authVm, getAuthStatus, _, userRepo, prefs, _, nav, _) = CreateHarness();

        string? lastWelcomeMessage = null;
        var loggedOutCount = 0;
        authVm.Authenticated += (_, args) =>
        {
            lastWelcomeMessage = args.WelcomeMessage;
            shell.EnterAuthenticatedWorkspace(navigateToDashboard: true);
        };
        shell.LoggedOut += (_, _) =>
        {
            loggedOutCount++;
            authVm.ConfigureMode(isInitialSetup: false);
        };

        // 1. Fresh startup detects Initial Setup
        var startupStatus = await getAuthStatus.HandleAsync();
        Assert.Equal(AuthStartupState.NeedsInitialSetup, startupStatus.State);
        authVm.ConfigureMode(isInitialSetup: true);
        Assert.True(authVm.IsInitialSetup);
        Assert.False(authVm.IsLogin);
        Assert.False(shell.IsAuthenticated);

        // 2. Submitting initial admin authenticates and reveals Users nav item
        authVm.SetupFullName = "Rosa Hernández";
        authVm.SetupUsername = "rosa";
        authVm.SetupPassword = "1234";
        authVm.SetupConfirmPassword = "1234";
        authVm.SetupRememberUsername = true;
        await authVm.SubmitInitialSetupCommand.ExecuteAsync(null);

        Assert.NotNull(lastWelcomeMessage);
        Assert.True(shell.IsAuthenticated);
        Assert.True(shell.IsAdministrator);
        Assert.Equal("Rosa Hernández", shell.ActiveUserName);
        var directories = shell.NavigationItems.First(n => n.ModuleKey == "directories");
        var usersNav = directories.Children.First(c => c.ModuleKey == "users");
        Assert.True(usersNav.IsVisible);

        // 3. Toggling theme preserves RememberedUsername
        var rememberedBeforeTheme = prefs.Load().RememberedUsername;
        Assert.Equal("rosa", rememberedBeforeTheme);
        shell.ToggleThemeCommand.Execute(null);
        Assert.Equal(rememberedBeforeTheme, prefs.Load().RememberedUsername);
        Assert.Equal(AppThemePreference.Dark, prefs.Load().Theme);

        // 4. Logout clears session, preserves RememberedUsername, and pre-fills LoginUsername
        await shell.LogoutCommand.ExecuteAsync(null);
        Assert.False(shell.IsAuthenticated);
        Assert.Equal(1, loggedOutCount);
        Assert.True(authVm.IsLogin);
        Assert.False(authVm.IsInitialSetup);
        Assert.Equal("rosa", authVm.LoginUsername);
        Assert.True(authVm.LoginRememberUsername);
        Assert.Equal("rosa", prefs.Load().RememberedUsername);
        Assert.Equal(AppThemePreference.Dark, prefs.Load().Theme);

        // 5. Login as Cashier with RememberUsername=false hides Directorios > Usuarios and forgets username
        var cashier = User.Create("Sofía", "sofia", "HASH:4321", UserRole.Cashier, null, DateTimeOffset.UtcNow).Value;
        userRepo.Users.Add(cashier);
        authVm.LoginUsername = "sofia";
        authVm.LoginPassword = "4321";
        authVm.LoginRememberUsername = false;
        await authVm.SubmitLoginCommand.ExecuteAsync(null);

        Assert.True(shell.IsAuthenticated);
        Assert.False(shell.IsAdministrator);
        Assert.False(usersNav.IsVisible);
        Assert.Null(prefs.Load().RememberedUsername);
        Assert.Contains(typeof(Features.Dashboard.DashboardViewModel), nav.NavigatedTypes);
    }
}
