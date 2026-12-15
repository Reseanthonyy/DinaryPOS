using DinaryPOS.Application.Abstractions.Storage;

namespace DinaryPOS.Desktop.Services;

public interface IAppThemeService
{
    AppThemePreference CurrentTheme { get; }

    AppAccentPreference CurrentAccent { get; }

    AppAccentPalette CurrentPalette { get; }

    bool IsEffectiveDarkTheme { get; }

    event EventHandler? AppearanceChanged;

    void Initialize();

    void SetTheme(AppThemePreference theme);

    void SetAccent(AppAccentPreference accent);

    void ToggleDarkLight();

    void ResetDefaults();
}
