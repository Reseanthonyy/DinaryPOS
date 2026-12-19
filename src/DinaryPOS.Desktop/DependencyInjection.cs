using DinaryPOS.Desktop.Features.Auth;
using DinaryPOS.Desktop.Features.BusinessIntelligence;
using DinaryPOS.Desktop.Features.CashRegister;
using DinaryPOS.Desktop.Features.Categories;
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
using DinaryPOS.Desktop.Features.SalesGroups;
using DinaryPOS.Desktop.Features.Settings;
using DinaryPOS.Desktop.Features.Shrinkages;
using DinaryPOS.Desktop.Features.Suppliers;
using DinaryPOS.Desktop.Features.Users;
using DinaryPOS.Desktop.Navigation;
using DinaryPOS.Desktop.Services;
using DinaryPOS.Desktop.Shell;
using Microsoft.Extensions.DependencyInjection;

namespace DinaryPOS.Desktop;

public static class DependencyInjection
{
    public static IServiceCollection AddDesktop(this IServiceCollection services)
    {
        // Shell, Navigation & UI Services
        services.AddSingleton<INavigationService, NavigationService>();
        services.AddSingleton<IImagePickerService, AvaloniaImagePickerService>();
        services.AddSingleton<ICatalogFilePickerService, AvaloniaCatalogFilePickerService>();
        services.AddSingleton<IReceiptPdfPickerService, AvaloniaReceiptPdfPickerService>();
        services.AddSingleton<IToastService, ToastService>();
        services.AddSingleton<IAppThemeService, AppThemeService>();
        services.AddSingleton<TicketPreviewViewModel>();
        services.AddSingleton<ITicketPrintWorkflowService, TicketPrintWorkflowService>();
        services.AddSingleton<MainWindowViewModel>();
        services.AddTransient<MainWindow>();
        services.AddTransient<AuthViewModel>();
        services.AddTransient<AuthWindow>();

        // Feature ViewModels
        services.AddTransient<DashboardViewModel>();
        services.AddTransient<BusinessIntelligenceHubViewModel>();
        services.AddTransient<SmartRestockViewModel>();
        services.AddTransient<AbcAnalysisViewModel>();
        services.AddTransient<DeadStockViewModel>();
        services.AddTransient<SalesPatternsViewModel>();
        services.AddSingleton<PosSessionState>();
        services.AddSingleton<PosViewModel>();
        services.AddTransient<ProductsHubViewModel>();
        services.AddTransient<InventoryViewModel>();
        services.AddTransient<CatalogImportViewModel>();
        services.AddTransient<CategoriesViewModel>();
        services.AddTransient<SuppliersViewModel>();
        services.AddTransient<CustomersViewModel>();
        services.AddTransient<UsersViewModel>();
        services.AddTransient<SalesGroupsViewModel>();
        services.AddTransient<CashRegisterViewModel>();
        services.AddTransient<ReportsViewModel>();
        services.AddTransient<SalesReportViewModel>();
        services.AddTransient<SalesCollectionsReportViewModel>();
        services.AddTransient<SalesByCustomerReportViewModel>();
        services.AddTransient<ProfitByProductReportViewModel>();
        services.AddTransient<ProfitByCustomerReportViewModel>();
        services.AddTransient<MonthlyProfitReportViewModel>();
        services.AddTransient<ShrinkageReportViewModel>();
        services.AddSingleton<PurchasesHubViewModel>();
        services.AddSingleton<PurchaseDraftsViewModel>();
        services.AddSingleton<PurchaseCreateViewModel>();
        services.AddSingleton<CompletedPurchasesViewModel>();
        services.AddSingleton<InventoryCountsHubViewModel>();
        services.AddSingleton<InventoryCountDraftsViewModel>();
        services.AddSingleton<InventoryCountCreateViewModel>();
        services.AddSingleton<CompletedInventoryCountsViewModel>();
        services.AddSingleton<ShrinkagesHubViewModel>();
        services.AddSingleton<ShrinkageDraftsViewModel>();
        services.AddSingleton<ShrinkageCreateViewModel>();
        services.AddSingleton<CompletedShrinkagesViewModel>();
        services.AddTransient<QuotationsHubViewModel>();
        services.AddTransient<PendingQuotationsViewModel>();
        services.AddTransient<CompletedQuotationsViewModel>();
        services.AddTransient<ExpensesHubViewModel>();
        services.AddTransient<ExpenseHistoryViewModel>();
        services.AddTransient<ExpenseCategoriesViewModel>();
        services.AddTransient<AppearanceSettingsViewModel>();
        services.AddTransient<BusinessSettingsViewModel>();
        services.AddTransient<PrintingSettingsViewModel>();
        services.AddTransient<SettingsViewModel>();

        return services;
    }
}
