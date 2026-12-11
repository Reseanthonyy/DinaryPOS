using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Threading;
using DinaryPOS.Application;
using DinaryPOS.Application.Abstractions.Persistence;
using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Application.Features.Users;
using DinaryPOS.Desktop.Features.Auth;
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
            desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;

            var shellViewModel = _serviceProvider.GetRequiredService<MainWindowViewModel>();
            shellViewModel.LoggedOut += (_, _) => ShowAuthWindow(desktop, isInitialSetup: false, showImmediately: true);
            desktop.Exit += (_, _) => _serviceProvider.Dispose();

            var authStatus = _serviceProvider
                .GetRequiredService<GetAuthStatusHandler>()
                .HandleAsync()
                .GetAwaiter()
                .GetResult();

            ShowAuthWindow(
                desktop,
                isInitialSetup: authStatus.State == AuthStartupState.NeedsInitialSetup,
                showImmediately: false);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void ShowAuthWindow(
        IClassicDesktopStyleApplicationLifetime desktop,
        bool isInitialSetup,
        bool showImmediately)
    {
        if (_serviceProvider is not { } services)
        {
            return;
        }

        var previousWindow = desktop.MainWindow;
        var authViewModel = services.GetRequiredService<AuthViewModel>();
        authViewModel.ConfigureMode(isInitialSetup);

        var authWindow = services.GetRequiredService<AuthWindow>();
        authWindow.DataContext = authViewModel;
        authViewModel.Authenticated += (_, args) =>
            ShowMainWindow(desktop, args.WelcomeMessage, authWindow, showImmediately: true);

        desktop.MainWindow = authWindow;
        CloseWindow(previousWindow);

        if (showImmediately)
        {
            authWindow.Show();
            authWindow.Activate();
            Dispatcher.UIThread.Post(authWindow.Activate, DispatcherPriority.Loaded);
        }
    }

    private void ShowMainWindow(
        IClassicDesktopStyleApplicationLifetime desktop,
        string? welcomeMessage,
        Window? previousWindow,
        bool showImmediately)
    {
        if (_serviceProvider is not { } services)
        {
            return;
        }

        var shellViewModel = services.GetRequiredService<MainWindowViewModel>();
        shellViewModel.EnterAuthenticatedWorkspace(navigateToDashboard: true);

        var mainWindow = services.GetRequiredService<MainWindow>();
        mainWindow.DataContext = shellViewModel;

        desktop.MainWindow = mainWindow;
        CloseWindow(previousWindow);

        if (showImmediately)
        {
            mainWindow.Show();
            mainWindow.Activate();
            Dispatcher.UIThread.Post(mainWindow.Activate, DispatcherPriority.Loaded);
        }

        if (!string.IsNullOrWhiteSpace(welcomeMessage))
        {
            shellViewModel.Toast.ShowSuccess(welcomeMessage);
        }
    }

    private static void CloseWindow(Window? window)
    {
        if (window is MainWindow oldMainWindow)
        {
            oldMainWindow.CloseWithoutAutoSave();
        }
        else
        {
            window?.Close();
        }
    }
}