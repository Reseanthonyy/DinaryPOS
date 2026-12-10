using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using DinaryPOS.Application;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Desktop.Shell;
using DinaryPOS.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace DinaryPOS.Desktop;

public partial class App : Avalonia.Application
{
    private ServiceProvider? _serviceProvider;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var services = new ServiceCollection();
        services
            .AddApplication()
            .AddInfrastructure()
            .AddDesktop();

        _serviceProvider = services.BuildServiceProvider();

        // Initialize local SQLite schema and default seed data before opening the UI
        var dbInitializer = _serviceProvider.GetRequiredService<IDatabaseInitializer>();
        dbInitializer.InitializeAsync().GetAwaiter().GetResult();

        var preferences = _serviceProvider.GetRequiredService<IUserPreferencesStorage>().Load();
        RequestedThemeVariant = preferences.Theme == AppThemePreference.Dark
            ? ThemeVariant.Dark
            : ThemeVariant.Light;

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var mainWindow = _serviceProvider.GetRequiredService<MainWindow>();
            var shellViewModel = _serviceProvider.GetRequiredService<MainWindowViewModel>();
            mainWindow.DataContext = shellViewModel;
            desktop.MainWindow = mainWindow;
            desktop.Exit += (_, _) => _serviceProvider.Dispose();
            _ = shellViewModel.InitializeSessionAsync();
        }

        base.OnFrameworkInitializationCompleted();
    }
}