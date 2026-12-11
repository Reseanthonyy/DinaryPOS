using Avalonia.Styling;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Application.Features.Users;
using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Features.Auth;

public sealed class AuthCompletedEventArgs(string welcomeMessage) : EventArgs
{
    public string WelcomeMessage { get; } = welcomeMessage;
}

public sealed partial class AuthViewModel : ViewModelBase
{
    private readonly SetupInitialAdminHandler _setupInitialAdmin;
    private readonly LoginHandler _loginHandler;
    private readonly IUserPreferencesStorage _preferencesStorage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLogin))]
    [NotifyPropertyChangedFor(nameof(WindowTitle))]
    private bool _isInitialSetup;

    [ObservableProperty]
    private bool _isSubmittingAuth;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ThemeButtonLabel))]
    private bool _isDarkTheme;

    // Initial setup form
    [ObservableProperty]
    private string _setupFullName = string.Empty;

    [ObservableProperty]
    private string _setupUsername = string.Empty;

    [ObservableProperty]
    private string _setupPassword = string.Empty;

    [ObservableProperty]
    private string _setupConfirmPassword = string.Empty;

    [ObservableProperty]
    private bool _setupRememberUsername = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSetupError))]
    private string? _setupError;

    // Login form
    [ObservableProperty]
    private string _loginUsername = string.Empty;

    [ObservableProperty]
    private string _loginPassword = string.Empty;

    [ObservableProperty]
    private bool _loginRememberUsername;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLoginError))]
    private string? _loginError;

    public AuthViewModel(
        SetupInitialAdminHandler setupInitialAdmin,
        LoginHandler loginHandler,
        IUserPreferencesStorage preferencesStorage)
    {
        _setupInitialAdmin = setupInitialAdmin;
        _loginHandler = loginHandler;
        _preferencesStorage = preferencesStorage;
        _isDarkTheme = _preferencesStorage.Load().Theme == AppThemePreference.Dark;
    }

    public bool IsLogin => !IsInitialSetup;

    public string WindowTitle => IsInitialSetup
        ? "DinaryPOS — Crear cuenta"
        : "DinaryPOS — Iniciar sesión";

    public string ThemeButtonLabel => IsDarkTheme ? "Modo claro" : "Modo oscuro";

    public static string ThemeIconData => AppIcons.ThemeToggle;

    public bool HasSetupError => !string.IsNullOrWhiteSpace(SetupError);

    public bool HasLoginError => !string.IsNullOrWhiteSpace(LoginError);

    public event EventHandler<AuthCompletedEventArgs>? Authenticated;

    public void ConfigureMode(bool isInitialSetup)
    {
        IsInitialSetup = isInitialSetup;
        SetupError = null;
        LoginError = null;
        SetupPassword = string.Empty;
        SetupConfirmPassword = string.Empty;
        LoginPassword = string.Empty;

        var prefs = _preferencesStorage.Load();
        IsDarkTheme = prefs.Theme == AppThemePreference.Dark;

        if (!isInitialSetup)
        {
            if (!string.IsNullOrWhiteSpace(prefs.RememberedUsername))
            {
                LoginUsername = prefs.RememberedUsername.Trim();
                LoginRememberUsername = true;
            }
            else
            {
                LoginUsername = string.Empty;
                LoginRememberUsername = false;
            }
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
                Email: null,
                Password: SetupPassword,
                RememberUsername: SetupRememberUsername));

            if (result.IsFailure)
            {
                SetupError = result.Error.Message;
                return;
            }

            SetupPassword = string.Empty;
            SetupConfirmPassword = string.Empty;
            Authenticated?.Invoke(this, new AuthCompletedEventArgs(
                $"Cuenta principal creada. Bienvenido, {result.Value.FullName}."));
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
                RememberUsername: LoginRememberUsername));

            if (result.IsFailure)
            {
                LoginError = result.Error.Message;
                return;
            }

            LoginPassword = string.Empty;
            Authenticated?.Invoke(this, new AuthCompletedEventArgs(
                $"Sesión iniciada como {result.Value.FullName}."));
        }
        finally
        {
            IsSubmittingAuth = false;
        }
    }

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
}
