using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Printing;
using DinaryPOS.Application.Abstractions.Security;
using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Application.Features.CashRegister;
using DinaryPOS.Application.Features.CashRegister.CloseCashRegister;
using DinaryPOS.Application.Features.CashRegister.DepositCash;
using DinaryPOS.Application.Features.CashRegister.GetActiveCashRegister;
using DinaryPOS.Application.Features.CashRegister.GetCashRegisterCutDetail;
using DinaryPOS.Application.Features.CashRegister.GetUnpaidPurchasesForCash;
using DinaryPOS.Application.Features.CashRegister.OpenCashRegister;
using DinaryPOS.Application.Features.CashRegister.WithdrawCash;
using DinaryPOS.Application.Features.Expenses.GetExpenseCategories;
using DinaryPOS.Application.Features.Inventory.GetInventoryLookups;
using DinaryPOS.Application.Features.Quotations;
using DinaryPOS.Application.Features.Reports.GetSaleDetail;
using DinaryPOS.Application.Features.Sales.CompleteSale;
using DinaryPOS.Application.Features.Sales.GetPosCatalog;
using DinaryPOS.Application.Features.Sales.PosCustomers;
using DinaryPOS.Application.Features.Settings.GetBusinessProfile;
using DinaryPOS.Application.Features.Settings.SaveBusinessProfile;
using DinaryPOS.Desktop.Features.CashRegister;
using DinaryPOS.Desktop.Features.Pos;
using DinaryPOS.Desktop.Features.Printing;
using DinaryPOS.Desktop.Features.Reports;
using DinaryPOS.Desktop.Features.Settings;
using DinaryPOS.Desktop.Services;
using DinaryPOS.Domain.CashRegister;
using DinaryPOS.Domain.Common;
using DinaryPOS.Domain.Sales;
using DinaryPOS.Domain.Settings;
using DinaryPOS.Domain.Users;
using Xunit;

namespace DinaryPOS.Desktop.Tests;

public sealed class TicketPrintingViewModelTests
{
    private sealed class FakePrintWorkflowService : ITicketPrintWorkflowService
    {
        public TicketPreviewViewModel PreviewModal { get; }

        public List<(Guid? SaleId, SaleDetailDto? Detail, bool IsReprint)> SalePrints { get; } = [];

        public List<CashRegisterCutDetailDto> CashCutPrints { get; } = [];

        public List<(CashRegisterMovementDto Movement, string ShiftFolio)> MovementPrints { get; } = [];

        public List<PrintingPreferences?> TestPrints { get; } = [];

        public FakePrintWorkflowService()
        {
            PreviewModal = new TicketPreviewViewModel(
                new NoOpFormatter(),
                new NoOpPdfExporter(),
                new NoOpTicketPrinter(),
                new NoOpPdfPicker(),
                new FakeToastService());
        }

        public Task PrintOrPreviewSaleAsync(Guid saleId, bool isReprint = false, CancellationToken cancellationToken = default)
        {
            SalePrints.Add((saleId, null, isReprint));
            return Task.CompletedTask;
        }

        public Task PrintOrPreviewSaleAsync(SaleDetailDto detail, bool isReprint = false, CancellationToken cancellationToken = default)
        {
            SalePrints.Add((detail.Id, detail, isReprint));
            return Task.CompletedTask;
        }

        public Task PrintOrPreviewQuotationAsync(Guid quotationId, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task PrintOrPreviewQuotationAsync(QuotationDetailDto detail, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task PrintOrPreviewCashCutAsync(CashRegisterCutDetailDto cutDetail, CancellationToken cancellationToken = default)
        {
            CashCutPrints.Add(cutDetail);
            return Task.CompletedTask;
        }

        public Task PrintOrPreviewCashMovementAsync(CashRegisterMovementDto movement, string shiftFolioDisplay, CancellationToken cancellationToken = default)
        {
            MovementPrints.Add((movement, shiftFolioDisplay));
            return Task.CompletedTask;
        }

        public Task PrintOrPreviewTestAsync(PrintingPreferences? overridePreferences = null, CancellationToken cancellationToken = default)
        {
            TestPrints.Add(overridePreferences);
            return Task.CompletedTask;
        }
    }

    private sealed class NoOpFormatter : IReceiptFormatter
    {
        public ReceiptFormattedOutput Format(ReceiptDocument document, TicketPaperWidth paperWidth, bool autoCut)
            => new(document.DocumentTitle, [0x1B, 0x40]);
    }

    private sealed class NoOpPdfExporter : IReceiptPdfExporter
    {
        public Task ExportAsync(ReceiptDocument document, TicketPaperWidth paperWidth, string outputFilePath, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }

    private sealed class NoOpTicketPrinter : ITicketPrinterService
    {
        public Task<Result> PrintDirectAsync(ReceiptDocument document, PrintingPreferences preferences, CancellationToken cancellationToken = default)
            => Task.FromResult(Result.Success());
    }

    private sealed class NoOpPdfPicker : IReceiptPdfPickerService
    {
        public Task<string?> PickPdfSavePathAsync(string suggestedFileName) => Task.FromResult<string?>(null);
    }

    private sealed class FakePrinterDiscovery : ISystemPrinterDiscovery
    {
        public List<string> Printers { get; } = ["EPSON TM-T20III", "Xprinter XP-58"];

        public Task<IReadOnlyList<string>> GetInstalledPrintersAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<string>>(Printers);
    }

    private sealed class InMemoryBusinessProfileRepository : IBusinessProfileRepository
    {
        public BusinessProfile? Profile { get; private set; }

        public Task<BusinessProfile?> GetAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(Profile);

        public Task UpsertAsync(BusinessProfile profile, CancellationToken cancellationToken = default)
        {
            Profile = profile;
            return Task.CompletedTask;
        }
    }

    private sealed class FakeLogoStorage : IBusinessLogoStorage
    {
        public string? LastSaved { get; private set; }

        public Task<string> SaveLogoAsync(string sourceFilePath, CancellationToken cancellationToken = default)
        {
            LastSaved = "branding/logo_test.png";
            return Task.FromResult(LastSaved);
        }

        public string? ResolveAbsolutePath(string? relativePath) => relativePath;

        public void DeleteLogo(string? relativePath)
        {
        }
    }

    private sealed class FakeImagePicker : IImagePickerService
    {
        public string? NextPath { get; set; }

        public Task<string?> PickImageFileAsync() => Task.FromResult(NextPath);
    }

    private sealed class InMemoryUserPreferencesStorage : IUserPreferencesStorage
    {
        public UserPreferences Current { get; private set; } = new(
            AppThemePreference.Dark,
            "maria",
            AppAccentPreference.Rose);

        public UserPreferences Load() => Current;

        public void Save(UserPreferences preferences) => Current = preferences;
    }

    private sealed class FakeCurrentUserService : ICurrentUserService
    {
        public AuthenticatedUser? CurrentUser { get; private set; }

        public bool IsAuthenticated => CurrentUser is not null;

        public bool IsAdministrator => CurrentUser?.Role == UserRole.Administrator;

        public event EventHandler? CurrentUserChanged;

        public void SetCurrentUser(AuthenticatedUser? user)
        {
            CurrentUser = user;
            CurrentUserChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private static FakeCurrentUserService CreateCurrentUserService() => new();

    [Fact]
    public async Task PosViewModel_PrintTicketOnSale_DefaultsFalseAndRemainsStickyAcrossSales()
    {
        var saleRepo = new FakeSaleRepository();
        var customerRepo = new FakeCustomerRepository();
        var cashRepo = new FakeCashRegisterRepository();
        cashRepo.SeedOpenShift(500m);

        var groupId = Guid.CreateVersion7();
        saleRepo.Groups.Add(new SalesGroupLookupDto(groupId, "Favoritos", "#F59E0B", true));
        saleRepo.Catalog.Add((
            new PosProductDto(Guid.CreateVersion7(), "Coca 600ml", "75010001", "pz", 20m, 20m, null, null, null, null, null),
            new HashSet<Guid> { groupId }));

        var printWorkflow = new FakePrintWorkflowService();
        var vm = new PosViewModel(
            new PosSessionState(),
            new GetPosCatalogHandler(saleRepo, new FakeProductImageStorage()),
            new CompleteSaleHandler(saleRepo, TimeProvider.System),
            new PosCustomersHandler(customerRepo, TimeProvider.System),
            new GetActiveCashRegisterHandler(cashRepo),
            new OpenCashRegisterHandler(cashRepo, TimeProvider.System),
            new DepositCashHandler(cashRepo, TimeProvider.System),
            new WithdrawCashHandler(cashRepo, TimeProvider.System),
            new CloseCashRegisterHandler(cashRepo, TimeProvider.System),
            new GetCashRegisterCutDetailHandler(cashRepo),
            new GetUnpaidPurchasesForCashHandler(cashRepo),
            new GetExpenseCategoriesHandler(new FakeCashExpenseCategoryRepository()),
            new FakeToastService(),
            ticketPrintWorkflow: printWorkflow);

        await vm.RefreshActiveShiftAsync();
        await vm.LoadGroupCatalogAsyncForTest();

        // Default is Off (No)
        Assert.False(vm.PrintTicketOnSale);

        // Sale 1 with toggle OFF -> does not print
        vm.SearchText = "75010001";
        await vm.SubmitSearchCommand.ExecuteAsync(null);
        await vm.QuickPayCommand.ExecuteAsync(null);
        Assert.Empty(printWorkflow.SalePrints);

        // Enable toggle -> Sale 2 prints AND toggle stays true (sticky)
        vm.PrintTicketOnSale = true;
        vm.SearchText = "75010001";
        await vm.SubmitSearchCommand.ExecuteAsync(null);
        await vm.QuickPayCommand.ExecuteAsync(null);

        Assert.True(vm.PrintTicketOnSale);
        Assert.Single(printWorkflow.SalePrints);
        Assert.False(printWorkflow.SalePrints[0].IsReprint);

        // Sale 3 via Payment modal also prints
        vm.SearchText = "75010001";
        await vm.SubmitSearchCommand.ExecuteAsync(null);
        vm.OpenPaymentModalCommand.Execute(null);
        vm.CashInputText = "50";
        await vm.ConfirmPaymentCommand.ExecuteAsync(null);

        Assert.True(vm.PrintTicketOnSale);
        Assert.Equal(2, printWorkflow.SalePrints.Count);
    }

    [Fact]
    public async Task PosViewModel_DepositAndWithdrawReceipts_ResetToFalseOnEachOpenAndPrintWhenEnabled()
    {
        var saleRepo = new FakeSaleRepository();
        var cashRepo = new FakeCashRegisterRepository();
        cashRepo.SeedOpenShift(1000m);
        var printWorkflow = new FakePrintWorkflowService();

        var vm = new PosViewModel(
            new PosSessionState(),
            new GetPosCatalogHandler(saleRepo, new FakeProductImageStorage()),
            new CompleteSaleHandler(saleRepo, TimeProvider.System),
            new PosCustomersHandler(new FakeCustomerRepository(), TimeProvider.System),
            new GetActiveCashRegisterHandler(cashRepo),
            new OpenCashRegisterHandler(cashRepo, TimeProvider.System),
            new DepositCashHandler(cashRepo, TimeProvider.System),
            new WithdrawCashHandler(cashRepo, TimeProvider.System),
            new CloseCashRegisterHandler(cashRepo, TimeProvider.System),
            new GetCashRegisterCutDetailHandler(cashRepo),
            new GetUnpaidPurchasesForCashHandler(cashRepo),
            new GetExpenseCategoriesHandler(new FakeCashExpenseCategoryRepository()),
            new FakeToastService(),
            ticketPrintWorkflow: printWorkflow);

        await vm.RefreshActiveShiftAsync();

        // Deposit with toggle enabled
        await vm.OpenDepositModalCommand.ExecuteAsync(null);
        Assert.False(vm.PrintDepositReceipt);
        vm.DepositAmountText = "100";
        vm.DepositConceptText = "Cambio";
        vm.PrintDepositReceipt = true;
        await vm.ConfirmDepositCommand.ExecuteAsync(null);
        Assert.Single(printWorkflow.MovementPrints);

        // Re-opening deposit resets toggle back to false
        await vm.OpenDepositModalCommand.ExecuteAsync(null);
        Assert.False(vm.PrintDepositReceipt);
        vm.CancelDepositModalCommand.Execute(null);

        // Withdraw with toggle enabled
        await vm.OpenWithdrawModalCommand.ExecuteAsync(null);
        Assert.False(vm.PrintWithdrawReceipt);
        vm.SetWithdrawReasonCommand.Execute("general");
        vm.WithdrawConceptText = "Retiro de seguridad";
        vm.WithdrawAmountText = "50";
        vm.PrintWithdrawReceipt = true;
        await vm.ConfirmWithdrawCommand.ExecuteAsync(null);
        Assert.Equal(2, printWorkflow.MovementPrints.Count);

        // Re-opening withdraw resets toggle back to false
        await vm.OpenWithdrawModalCommand.ExecuteAsync(null);
        Assert.False(vm.PrintWithdrawReceipt);
    }

    [Fact]
    public async Task BusinessSettingsViewModel_EnforcesAdminOnlyEditing()
    {
        var repo = new InMemoryBusinessProfileRepository();
        var logoStorage = new FakeLogoStorage();
        var currentUser = CreateCurrentUserService();
        var toast = new FakeToastService();
        var picker = new FakeImagePicker { NextPath = "/tmp/fake_logo.png" };

        var vm = new BusinessSettingsViewModel(
            new GetBusinessProfileHandler(repo, logoStorage),
            new SaveBusinessProfileHandler(repo, logoStorage, TimeProvider.System, currentUser),
            picker,
            currentUser,
            toast);

        // Cashier cannot edit or save
        currentUser.SetCurrentUser(new AuthenticatedUser(Guid.CreateVersion7(), "Rosa", "rosa", UserRole.Cashier));
        await vm.LoadAsync();
        Assert.True(vm.IsReadOnly);
        vm.BusinessName = "Intento Cajero";
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.True(vm.HasError);
        Assert.Null(repo.Profile);

        // Administrator can edit and save including logo
        currentUser.SetCurrentUser(new AuthenticatedUser(Guid.CreateVersion7(), "Admin", "admin", UserRole.Administrator));
        await vm.LoadAsync();
        Assert.False(vm.IsReadOnly);
        vm.BusinessName = "Miscelánea Central";
        vm.TaxId = "XAXX010101000";
        await vm.PickLogoCommand.ExecuteAsync(null);
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.False(vm.HasError);
        Assert.NotNull(repo.Profile);
        Assert.Equal("Miscelánea Central", repo.Profile!.BusinessName);
        Assert.Equal("branding/logo_test.png", repo.Profile.LogoRelativePath);
    }

    [Fact]
    public async Task PrintingSettingsViewModel_UpdatesPreferencesPreservingAppearanceAndTriggersTestPrint()
    {
        var storage = new InMemoryUserPreferencesStorage();
        var discovery = new FakePrinterDiscovery();
        var workflow = new FakePrintWorkflowService();
        var vm = new PrintingSettingsViewModel(storage, discovery, workflow, new FakeToastService());

        await vm.RefreshPrintersCommand.ExecuteAsync(null);
        Assert.Equal(2, vm.InstalledPrinters.Count);

        vm.SelectOutputModeCommand.Execute("direct");
        vm.SelectedPrinterName = "EPSON TM-T20III";
        vm.SelectPaperWidthCommand.Execute("58");
        vm.AutoCut = false;

        Assert.Equal(AppThemePreference.Dark, storage.Current.Theme);
        Assert.Equal("maria", storage.Current.RememberedUsername);
        Assert.Equal(AppAccentPreference.Rose, storage.Current.Accent);
        Assert.Equal(TicketOutputMode.DirectPrinter, storage.Current.GetPrintingPreferences().OutputMode);
        Assert.Equal("EPSON TM-T20III", storage.Current.GetPrintingPreferences().PrinterName);
        Assert.Equal(TicketPaperWidth.Width58Mm, storage.Current.GetPrintingPreferences().PaperWidth);
        Assert.False(storage.Current.GetPrintingPreferences().AutoCut);

        await vm.TestPrintCommand.ExecuteAsync(null);
        Assert.Single(workflow.TestPrints);
    }

    [Fact]
    public async Task SaleDetailAndCashCutModals_InvokeReprintAndCutPrinting()
    {
        var workflow = new FakePrintWorkflowService();
        var toast = new FakeToastService();

        var saleDetail = new SaleDetailDto(
            Id: Guid.CreateVersion7(),
            Folio: 42,
            FolioDisplay: "#000042",
            SoldAtUtc: DateTimeOffset.UtcNow,
            CustomerName: "Juan Pérez",
            PaymentMethod: PaymentMethod.Cash,
            Status: SaleStatus.Completed,
            Subtotal: 100m,
            TaxTotal: 0m,
            DiscountTotal: 0m,
            Total: 100m,
            CashAmount: 100m,
            CardAmount: 0m,
            TransferAmount: 0m,
            ChangeAmount: 0m,
            RefundedAmount: 0m,
            TotalProfit: 30m,
            Notes: null,
            Items: []);

        var saleModal = new SaleDetailModalViewModel(
            getSaleDetail: null,
            cancelSale: null,
            returnSaleItem: null,
            toast: toast,
            ticketPrintWorkflow: workflow)
        {
            SelectedDetail = new SaleDetailViewModel(saleDetail, _ => { }),
        };

        Assert.True(saleModal.CanPrintTicket);
        await saleModal.PrintTicketCommand.ExecuteAsync(null);
        var printedSale = Assert.Single(workflow.SalePrints);
        Assert.Equal(saleDetail.Id, printedSale.SaleId);
        Assert.True(printedSale.IsReprint);

        var cashRepo = new FakeCashRegisterRepository();
        cashRepo.SeedOpenShift(300m);
        var openShift = await cashRepo.GetActiveShiftForUserAsync(null);
        var detail = await cashRepo.GetCutDetailAsync(openShift!.ShiftId);

        var cutModal = new CashRegisterCutModalViewModel(
            new CloseCashRegisterHandler(cashRepo, TimeProvider.System),
            toast,
            ticketPrintWorkflow: workflow);

        cutModal.OpenDetail(detail!, startInClosingMode: true);
        Assert.False(cutModal.PrintCutOnClose);
        await cutModal.PrintCutCommand.ExecuteAsync(null);
        Assert.Single(workflow.CashCutPrints);

        cutModal.PrintCutOnClose = true;
        await cutModal.ConfirmCloseShiftCommand.ExecuteAsync(null);
        Assert.Equal(2, workflow.CashCutPrints.Count);
    }

    [Fact]
    public void SettingsViewModel_WhenBusinessAndPrintingProvided_ActivatesThoseTabsAndKeepsLicensePlaceholder()
    {
        var prefsStorage = new InMemoryUserPreferencesStorage();
        var themeService = new AppThemeService(prefsStorage);
        var appearanceVm = new AppearanceSettingsViewModel(themeService);
        var repo = new InMemoryBusinessProfileRepository();
        var logoStorage = new FakeLogoStorage();
        var currentUser = CreateCurrentUserService();
        var toast = new FakeToastService();

        var businessVm = new BusinessSettingsViewModel(
            new GetBusinessProfileHandler(repo, logoStorage),
            new SaveBusinessProfileHandler(repo, logoStorage, TimeProvider.System, currentUser),
            new FakeImagePicker(),
            currentUser,
            toast);

        var printingVm = new PrintingSettingsViewModel(
            prefsStorage,
            new FakePrinterDiscovery(),
            new FakePrintWorkflowService(),
            toast);

        var settingsVm = new SettingsViewModel(appearanceVm, businessVm, printingVm);

        settingsVm.SelectTabCommand.Execute("business");
        Assert.Same(businessVm, settingsVm.ActiveTabViewModel);
        Assert.Equal("Activo", settingsVm.ActiveTabViewModel.StatusLabel);

        settingsVm.SelectTabCommand.Execute("printing");
        Assert.Same(printingVm, settingsVm.ActiveTabViewModel);
        Assert.Equal("Activo", settingsVm.ActiveTabViewModel.StatusLabel);

        settingsVm.SelectTabCommand.Execute("license");
        Assert.Equal("Próximamente", settingsVm.ActiveTabViewModel.StatusLabel);
    }
}
