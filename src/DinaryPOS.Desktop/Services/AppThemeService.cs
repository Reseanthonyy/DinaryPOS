using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using DinaryPOS.Application.Abstractions.Storage;

namespace DinaryPOS.Desktop.Services;

public sealed class AppThemeService : IAppThemeService
{
    private readonly IUserPreferencesStorage _preferencesStorage;
    private readonly ResourceDictionary _runtimeDictionary;
    private readonly BrushSlot _lightBrushes;
    private readonly BrushSlot _darkBrushes;
    private bool _isAttachedToApplication;

    public AppThemeService(IUserPreferencesStorage preferencesStorage)
    {
        _preferencesStorage = preferencesStorage;

        var initial = _preferencesStorage.Load();
        CurrentTheme = Enum.IsDefined(initial.Theme) ? initial.Theme : AppThemePreference.Light;
        CurrentAccent = Enum.IsDefined(initial.Accent) ? initial.Accent : AppAccentPreference.Teal;

        var palette = AppAccentPalette.Get(CurrentAccent);
        _lightBrushes = CreateSlot(palette, isDark: false);
        _darkBrushes = CreateSlot(palette, isDark: true);

        _runtimeDictionary = new ResourceDictionary();
        _runtimeDictionary.ThemeDictionaries[ThemeVariant.Light] = _lightBrushes.ToDictionary();
        _runtimeDictionary.ThemeDictionaries[ThemeVariant.Dark] = _darkBrushes.ToDictionary();
    }

    public AppThemePreference CurrentTheme { get; private set; }

    public AppAccentPreference CurrentAccent { get; private set; }

    public AppAccentPalette CurrentPalette => AppAccentPalette.Get(CurrentAccent);

    public bool IsEffectiveDarkTheme => Avalonia.Application.Current is { } app
        ? app.ActualThemeVariant == ThemeVariant.Dark
        : CurrentTheme == AppThemePreference.Dark;

    public event EventHandler? AppearanceChanged;

    public void Initialize()
    {
        var prefs = _preferencesStorage.Load();
        CurrentTheme = Enum.IsDefined(prefs.Theme) ? prefs.Theme : AppThemePreference.Light;
        CurrentAccent = Enum.IsDefined(prefs.Accent) ? prefs.Accent : AppAccentPreference.Teal;

        EnsureAttachedToApplication();
        ApplyThemeVariantToApplication();
        ApplyPaletteToApplication();
        AppearanceChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SetTheme(AppThemePreference theme)
    {
        var normalized = Enum.IsDefined(theme) ? theme : AppThemePreference.Light;
        CurrentTheme = normalized;

        var existing = _preferencesStorage.Load();
        _preferencesStorage.Save(existing with { Theme = normalized });

        EnsureAttachedToApplication();
        ApplyThemeVariantToApplication();
        AppearanceChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SetAccent(AppAccentPreference accent)
    {
        var normalized = Enum.IsDefined(accent) ? accent : AppAccentPreference.Teal;
        CurrentAccent = normalized;

        var existing = _preferencesStorage.Load();
        _preferencesStorage.Save(existing with { Accent = normalized });

        EnsureAttachedToApplication();
        ApplyPaletteToApplication();
        AppearanceChanged?.Invoke(this, EventArgs.Empty);
    }

    public void ToggleDarkLight()
        => SetTheme(IsEffectiveDarkTheme ? AppThemePreference.Light : AppThemePreference.Dark);

    public void ResetDefaults()
    {
        CurrentTheme = AppThemePreference.Light;
        CurrentAccent = AppAccentPreference.Teal;

        var existing = _preferencesStorage.Load();
        _preferencesStorage.Save(existing with
        {
            Theme = AppThemePreference.Light,
            Accent = AppAccentPreference.Teal,
        });

        EnsureAttachedToApplication();
        ApplyThemeVariantToApplication();
        ApplyPaletteToApplication();
        AppearanceChanged?.Invoke(this, EventArgs.Empty);
    }

    private void EnsureAttachedToApplication()
    {
        if (_isAttachedToApplication || Avalonia.Application.Current is not { } app)
        {
            return;
        }

        if (!app.Resources.MergedDictionaries.Contains(_runtimeDictionary))
        {
            app.Resources.MergedDictionaries.Add(_runtimeDictionary);
        }

        app.ActualThemeVariantChanged += (_, _) => AppearanceChanged?.Invoke(this, EventArgs.Empty);
        _isAttachedToApplication = true;
    }

    private void ApplyThemeVariantToApplication()
    {
        if (Avalonia.Application.Current is not { } app)
        {
            return;
        }

        app.RequestedThemeVariant = CurrentTheme switch
        {
            AppThemePreference.Dark => ThemeVariant.Dark,
            AppThemePreference.System => ThemeVariant.Default,
            _ => ThemeVariant.Light,
        };
    }

    private void ApplyPaletteToApplication()
    {
        var palette = CurrentPalette;
        _lightBrushes.Apply(palette, isDark: false);
        _darkBrushes.Apply(palette, isDark: true);

        if (Avalonia.Application.Current is not { } app)
        {
            return;
        }

        var fluentTheme = app.Styles.OfType<FluentTheme>().FirstOrDefault();
        if (fluentTheme is null)
        {
            return;
        }

        if (fluentTheme.Palettes.TryGetValue(ThemeVariant.Light, out var lightPalette))
        {
            lightPalette.Accent = Color.Parse(palette.LightPrimary);
        }

        if (fluentTheme.Palettes.TryGetValue(ThemeVariant.Dark, out var darkPalette))
        {
            darkPalette.Accent = Color.Parse(palette.DarkPrimary);
        }
    }

    private static BrushSlot CreateSlot(AppAccentPalette palette, bool isDark)
    {
        var slot = new BrushSlot();
        slot.Apply(palette, isDark);
        return slot;
    }

    private sealed class BrushSlot
    {
        public SolidColorBrush Primary { get; } = new();
        public SolidColorBrush Hover { get; } = new();
        public SolidColorBrush Pressed { get; } = new();
        public SolidColorBrush Foreground { get; } = new();
        public SolidColorBrush Soft { get; } = new();
        public SolidColorBrush PrimaryEntryBorder { get; } = new();

        public void Apply(AppAccentPalette palette, bool isDark)
        {
            Primary.Color = Color.Parse(isDark ? palette.DarkPrimary : palette.LightPrimary);
            Hover.Color = Color.Parse(isDark ? palette.DarkHover : palette.LightHover);
            Pressed.Color = Color.Parse(isDark ? palette.DarkPressed : palette.LightPressed);
            Foreground.Color = Color.Parse(isDark ? palette.DarkForeground : palette.LightForeground);
            Soft.Color = Color.Parse(isDark ? palette.DarkSoft : palette.LightSoft);
            PrimaryEntryBorder.Color = Color.Parse(isDark ? palette.DarkPrimaryEntryBorder : palette.LightPrimaryEntryBorder);
        }

        public ResourceDictionary ToDictionary()
        {
            var dict = new ResourceDictionary
            {
                ["AccentPrimaryBrush"] = Primary,
                ["AccentHoverBrush"] = Hover,
                ["AccentPressedBrush"] = Pressed,
                ["AccentForegroundBrush"] = Foreground,
                ["AccentSoftBrush"] = Soft,
                ["PrimaryEntryBorderBrush"] = PrimaryEntryBorder,
            };

            return dict;
        }
    }
}
