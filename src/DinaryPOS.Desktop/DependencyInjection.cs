using DinaryPOS.Desktop.Features.CashRegister;
using DinaryPOS.Desktop.Features.Categories;
using DinaryPOS.Desktop.Features.Inventory;
using DinaryPOS.Desktop.Features.Pos;
using DinaryPOS.Desktop.Features.Reports;
using DinaryPOS.Desktop.Features.SalesGroups;
using DinaryPOS.Desktop.Features.Settings;
using DinaryPOS.Desktop.Features.Suppliers;
using DinaryPOS.Desktop.Features.Tools;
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
        services.AddSingleton<MainWindowViewModel>();
        services.AddSingleton<MainWindow>();

        // Feature ViewModels
        services.AddSingleton<PosSessionState>();
        services.AddTransient<PosViewModel>();
        services.AddTransient<InventoryViewModel>();
        services.AddTransient<CategoriesViewModel>();
        services.AddTransient<SuppliersViewModel>();
        services.AddTransient<SalesGroupsViewModel>();
        services.AddTransient<CashRegisterViewModel>();
        services.AddTransient<ReportsViewModel>();
        services.AddTransient<ToolsViewModel>();
        services.AddTransient<SettingsViewModel>();

        return services;
    }
}
