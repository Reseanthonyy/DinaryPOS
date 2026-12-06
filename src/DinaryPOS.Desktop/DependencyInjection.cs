using DinaryPOS.Desktop.Features.CashRegister;
using DinaryPOS.Desktop.Features.Categories;
using DinaryPOS.Desktop.Features.Dashboard;
using DinaryPOS.Desktop.Features.Inventory;
using DinaryPOS.Desktop.Features.Pos;
using DinaryPOS.Desktop.Features.Purchases;
using DinaryPOS.Desktop.Features.Reports;
using DinaryPOS.Desktop.Features.SalesGroups;
using DinaryPOS.Desktop.Features.Settings;
using DinaryPOS.Desktop.Features.Suppliers;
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
        services.AddSingleton<IToastService, ToastService>();
        services.AddSingleton<MainWindowViewModel>();
        services.AddSingleton<MainWindow>();

        // Feature ViewModels
        services.AddTransient<DashboardViewModel>();
        services.AddSingleton<PosSessionState>();
        services.AddSingleton<PosViewModel>();
        services.AddTransient<ProductsHubViewModel>();
        services.AddTransient<InventoryViewModel>();
        services.AddTransient<CategoriesViewModel>();
        services.AddTransient<SuppliersViewModel>();
        services.AddTransient<SalesGroupsViewModel>();
        services.AddTransient<CashRegisterViewModel>();
        services.AddTransient<ReportsViewModel>();
        services.AddTransient<SalesReportViewModel>();
        services.AddTransient<SalesCollectionsReportViewModel>();
        services.AddTransient<SalesByCustomerReportViewModel>();
        services.AddTransient<ProfitByProductReportViewModel>();
        services.AddTransient<ProfitByCustomerReportViewModel>();
        services.AddTransient<PurchasesHubViewModel>();
        services.AddTransient<PurchaseDraftsViewModel>();
        services.AddTransient<PurchaseCreateViewModel>();
        services.AddTransient<CompletedPurchasesViewModel>();
        services.AddTransient<SettingsViewModel>();

        return services;
    }
}
