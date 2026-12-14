using DinaryPOS.Application;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Application.Features.Expenses.GetExpenses;
using DinaryPOS.Application.Features.Expenses.ProcessDueRecurringExpenses;
using DinaryPOS.Application.Features.Expenses.SaveExpense;
using DinaryPOS.Application.Features.Expenses.SaveRecurringExpense;
using DinaryPOS.Application.Features.Inventory.SaveProduct;
using DinaryPOS.Application.Features.Purchases.GetPurchases;
using DinaryPOS.Application.Features.Purchases.SavePurchase;
using DinaryPOS.Application.Features.Reports.GetSaleDetail;
using DinaryPOS.Application.Features.Reports.GetSalesReport;
using DinaryPOS.Application.Features.Sales.CompleteSale;
using DinaryPOS.Application.Features.Users;
using DinaryPOS.Domain.Expenses;
using DinaryPOS.Domain.Users;
using DinaryPOS.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DinaryPOS.Infrastructure.Tests;

public sealed class UsersAndAuditIntegrationTests : IAsyncLifetime
{
    private readonly string _tempDir;
    private readonly ServiceProvider _services;

    public UsersAndAuditIntegrationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"dinarypos-users-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        var dbPath = Path.Combine(_tempDir, "test.db");

        var collection = new ServiceCollection();
        collection
            .AddApplication()
            .AddInfrastructure(
                sqliteConnectionString: $"Data Source={dbPath}",
                dataDirectory: _tempDir);

        _services = collection.BuildServiceProvider();
    }

    public async Task InitializeAsync()
    {
        var initializer = _services.GetRequiredService<IDatabaseInitializer>();
        await initializer.InitializeAsync();
    }

    public async Task DisposeAsync()
    {
        await _services.DisposeAsync();
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public void PasswordHasher_ShouldCreateUniqueSaltedHashesAndVerifyCorrectly()
    {
        var hasher = _services.GetRequiredService<IPasswordHasher>();

        var hash1 = hasher.Hash("1234");
        var hash2 = hasher.Hash("1234");

        Assert.NotEqual(hash1, hash2);
        Assert.NotEqual("1234", hash1);
        Assert.True(hasher.Verify("1234", hash1));
        Assert.True(hasher.Verify("1234", hash2));
        Assert.False(hasher.Verify("1235", hash1));
        Assert.False(hasher.Verify("", hash1));
    }

    [Fact]
    public async Task AuthLifecycle_SetupRememberLoginLogoutAndLastAdminProtection_ShouldEnforceBusinessRules()
    {
        var getStatus = _services.GetRequiredService<GetAuthStatusHandler>();
        var setupAdmin = _services.GetRequiredService<SetupInitialAdminHandler>();
        var login = _services.GetRequiredService<LoginHandler>();
        var logout = _services.GetRequiredService<LogoutHandler>();
        var saveUser = _services.GetRequiredService<SaveUserHandler>();
        var toggleActive = _services.GetRequiredService<ToggleUserActiveHandler>();
        var prefs = _services.GetRequiredService<IUserPreferencesStorage>();
        var currentUser = _services.GetRequiredService<ICurrentUserService>();

        // 1. Fresh DB requires initial admin setup
        var initialStatus = await getStatus.HandleAsync();
        Assert.Equal(AuthStartupState.NeedsInitialSetup, initialStatus.State);
        Assert.False(currentUser.IsAuthenticated);

        // 2. Setup initial admin + remember username
        prefs.Save(new UserPreferences(AppThemePreference.Dark));
        var adminResult = await setupAdmin.HandleAsync(new SetupInitialAdminRequest(
            FullName: "Rosa Hernández",
            Username: "rosa",
            Email: "rosa@tienda.mx",
            Password: "1234",
            RememberUsername: true));

        Assert.True(adminResult.IsSuccess);
        Assert.Equal(UserRole.Administrator, adminResult.Value.Role);
        Assert.True(currentUser.IsAdministrator);

        // Theme is preserved alongside RememberedUsername
        var savedPrefs = prefs.Load();
        Assert.Equal(AppThemePreference.Dark, savedPrefs.Theme);
        Assert.Equal("rosa", savedPrefs.RememberedUsername);

        // 3. Cannot setup initial admin twice
        var duplicateSetup = await setupAdmin.HandleAsync(new SetupInitialAdminRequest(
            "Otro", "otro", null, "9999"));
        Assert.True(duplicateSetup.IsFailure);
        Assert.Equal("User.AlreadyInitialized", duplicateSetup.Error.Code);

        // 4. Restart with RememberedUsername still requires login and returns saved username
        currentUser.SetCurrentUser(null);
        var restartedStatus = await getStatus.HandleAsync();
        Assert.Equal(AuthStartupState.NeedsLogin, restartedStatus.State);
        Assert.Equal("rosa", restartedStatus.RememberedUsername);
        Assert.False(currentUser.IsAuthenticated);

        // Re-authenticate as admin to manage users
        var reLogin = await login.HandleAsync(new LoginRequest("rosa", "1234", RememberUsername: true));
        Assert.True(reLogin.IsSuccess);

        // 5. Create cashier and enforce username uniqueness (case-insensitive)
        var cashierResult = await saveUser.HandleAsync(new SaveUserRequest(
            Id: null,
            FullName: "Sofía Cajera",
            Username: "sofia",
            Email: null,
            Role: UserRole.Cashier,
            Password: "4321"));
        Assert.True(cashierResult.IsSuccess);

        var dupUsernameResult = await saveUser.HandleAsync(new SaveUserRequest(
            Id: null,
            FullName: "Otra",
            Username: "SOFIA",
            Email: null,
            Role: UserRole.Cashier,
            Password: "9999"));
        Assert.True(dupUsernameResult.IsFailure);
        Assert.Equal("User.DuplicateUsername", dupUsernameResult.Error.Code);

        // 6. Protect last active admin (cannot demote or deactivate self)
        var selfDeactivate = await toggleActive.HandleAsync(adminResult.Value.Id, isActive: false);
        Assert.True(selfDeactivate.IsFailure);
        Assert.Equal("User.CannotDeactivateSelf", selfDeactivate.Error.Code);

        var demoteLastAdmin = await saveUser.HandleAsync(new SaveUserRequest(
            Id: adminResult.Value.Id,
            FullName: "Rosa Hernández",
            Username: "rosa",
            Email: "rosa@tienda.mx",
            Role: UserRole.Cashier,
            Password: null));
        Assert.True(demoteLastAdmin.IsFailure);
        Assert.Equal("User.LastActiveAdmin", demoteLastAdmin.Error.Code);

        // 7. Deactivate cashier -> login blocked; logout preserves RememberedUsername
        var deactivateCashier = await toggleActive.HandleAsync(cashierResult.Value, isActive: false);
        Assert.True(deactivateCashier.IsSuccess);

        logout.Handle();
        Assert.False(currentUser.IsAuthenticated);
        Assert.Equal("rosa", prefs.Load().RememberedUsername);
        Assert.Equal(AppThemePreference.Dark, prefs.Load().Theme);

        var afterLogoutStatus = await getStatus.HandleAsync();
        Assert.Equal(AuthStartupState.NeedsLogin, afterLogoutStatus.State);
        Assert.Equal("rosa", afterLogoutStatus.RememberedUsername);

        var inactiveLogin = await login.HandleAsync(new LoginRequest("sofia", "4321", RememberUsername: false));
        Assert.True(inactiveLogin.IsFailure);
        Assert.Equal("Auth.InactiveUser", inactiveLogin.Error.Code);

        var badPassword = await login.HandleAsync(new LoginRequest("rosa", "wrong", RememberUsername: false));
        Assert.True(badPassword.IsFailure);
        Assert.Equal("Auth.InvalidCredentials", badPassword.Error.Code);

        // 8. Admin login succeeds without RememberUsername and clears saved username
        var adminLogin = await login.HandleAsync(new LoginRequest("ROSA", "1234", RememberUsername: false));
        Assert.True(adminLogin.IsSuccess);
        Assert.Null(prefs.Load().RememberedUsername);
    }

    [Fact]
    public async Task OperationalModules_ShouldPersistActiveUserAndSupportSalesReportUserFilter()
    {
        var setupAdmin = _services.GetRequiredService<SetupInitialAdminHandler>();
        var saveUser = _services.GetRequiredService<SaveUserHandler>();
        var login = _services.GetRequiredService<LoginHandler>();
        var logout = _services.GetRequiredService<LogoutHandler>();
        var saveProduct = _services.GetRequiredService<SaveProductHandler>();
        var completeSale = _services.GetRequiredService<CompleteSaleHandler>();
        var salesReport = _services.GetRequiredService<GetSalesReportHandler>();
        var getSaleDetail = _services.GetRequiredService<GetSaleDetailHandler>();
        var savePurchase = _services.GetRequiredService<SavePurchaseHandler>();
        var getPurchases = _services.GetRequiredService<GetPurchasesHandler>();
        var saveExpense = _services.GetRequiredService<SaveExpenseHandler>();
        var saveRecurring = _services.GetRequiredService<SaveRecurringExpenseHandler>();
        var processRecurring = _services.GetRequiredService<ProcessDueRecurringExpensesHandler>();
        var getExpenses = _services.GetRequiredService<GetExpensesHandler>();

        // Setup Admin ("Rosa") and Cashier ("Ana")
        var admin = (await setupAdmin.HandleAsync(new SetupInitialAdminRequest("Rosa", "rosa", null, "1234"))).Value;
        var anaId = (await saveUser.HandleAsync(new SaveUserRequest(null, "Ana Prima", "ana", null, UserRole.Cashier, "1234"))).Value;

        var productId = (await saveProduct.CreateAsync(new SaveProductRequest(
            Name: "Galletas",
            Description: null,
            LocationReference: null,
            Barcode: "750999",
            CurrentStock: 20m,
            MinStock: 2m,
            MaxStock: null,
            UnitOfMeasureId: DatabaseInitializer.DefaultPieceUnitId,
            CategoryId: null,
            SupplierId: null,
            PurchasePrice: 10m,
            SalePrice: 20m,
            WholesaleMinQuantity: null,
            WholesalePrice: null,
            TaxRate: null,
            SourceImageFilePath: null,
            RemoveExistingImage: false,
            SalesGroupIds: []))).Value;

        // Rosa registers a sale, purchase, and manual expense
        await completeSale.HandleAsync(new CompleteSaleRequest(
            [new CompleteSaleItemRequest(productId, 1m)],
            CashAmount: 20m,
            CardAmount: 0m,
            TransferAmount: 0m,
            IsQuickPayExact: true));

        await savePurchase.HandleAsync(new SavePurchaseRequest(
            PurchaseId: null,
            SupplierId: null,
            Notes: null,
            AveragePurchasePrice: true,
            CompleteNow: true,
            Items: [new SavePurchaseItemRequest(productId, 5m, 0m, false, 10m, 20m)]));

        await saveExpense.HandleAsync(new SaveExpenseRequest(
            Id: null,
            Concept: "Hielo",
            CategoryId: null,
            Amount: 30m,
            ExpenseDate: new DateOnly(2026, 12, 10),
            Frequency: ExpenseFrequency.OneTime,
            Notes: null));

        // Auto-registered fixed recurring expense should use "Automático"
        var dueDate = new DateOnly(2026, 12, 10);
        await saveRecurring.HandleAsync(new SaveRecurringExpenseRequest(
            Id: null,
            Concept: "Internet tienda",
            CategoryId: null,
            IsFixedAmount: true,
            DefaultAmount: 450m,
            Period: RecurrencePeriod.Monthly,
            NextDueDate: dueDate,
            AutoRegister: true,
            Notes: null),
            localToday: dueDate);
        await processRecurring.HandleAsync(localToday: dueDate);

        // Switch user to Ana and register a second sale
        logout.Handle();
        await login.HandleAsync(new LoginRequest("ana", "1234", RememberUsername: false));

        await completeSale.HandleAsync(new CompleteSaleRequest(
            [new CompleteSaleItemRequest(productId, 2m)],
            CashAmount: 40m,
            CardAmount: 0m,
            TransferAmount: 0m,
            IsQuickPayExact: true));

        // Sales report filters & detail
        var allSales = await salesReport.HandleAsync(new SalesReportFilter());
        Assert.Equal(2, allSales.Rows.Count);
        Assert.Contains(allSales.Rows, r => r.UserId == admin.Id && r.UserName == "Rosa");
        Assert.Contains(allSales.Rows, r => r.UserId == anaId && r.UserName == "Ana Prima");

        var onlyAna = await salesReport.HandleAsync(new SalesReportFilter(UserId: anaId));
        var anaSale = Assert.Single(onlyAna.Rows);
        Assert.Equal("Ana Prima", anaSale.UserName);
        Assert.Equal(40m, onlyAna.Summary.TotalSold);

        var searchRosa = await salesReport.HandleAsync(new SalesReportFilter(SearchText: "rosa"));
        Assert.Equal("Rosa", Assert.Single(searchRosa.Rows).UserName);

        var detail = await getSaleDetail.HandleAsync(anaSale.Id);
        Assert.Equal("Ana Prima", detail?.UserName);

        // Purchases & Expenses
        var purchase = Assert.Single(await getPurchases.GetCompletedAsync());
        Assert.Equal("Rosa", purchase.UserName);

        var expenses = await getExpenses.HandleAsync(new ExpensesFilter());
        Assert.Equal(2, expenses.Rows.Count);
        Assert.Contains(expenses.Rows, e => e.Concept == "Hielo" && e.UserName == "Rosa");
        Assert.Contains(expenses.Rows, e => e.Concept == "Internet tienda" && e.UserName == "Automático");
    }
}
