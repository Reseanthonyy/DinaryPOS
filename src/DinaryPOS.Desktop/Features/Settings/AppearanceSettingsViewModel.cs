using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Desktop.Common;
using DinaryPOS.Desktop.Services;

namespace DinaryPOS.Desktop.Features.Settings;

public sealed partial class AccentSwatchOptionViewModel : ObservableObject
{
    private readonly Action<AppAccentPreference> _onSelect;

    [ObservableProperty]
    private bool _isSelected;

    public AccentSwatchOptionViewModel(AppAccentPalette palette, Action<AppAccentPreference> onSelect)
    {
        Preference = palette.Preference;
        DisplayName = palette.DisplayName;
        SwatchBrush = new SolidColorBrush(Color.Parse(palette.SwatchHex));
        _onSelect = onSelect;
    }

    public AppAccentPreference Preference { get; }

    public string DisplayName { get; }

    public IBrush SwatchBrush { get; }

    [RelayCommand]
    private void Select() => _onSelect(Preference);
}

public sealed partial class AppearanceSettingsViewModel : PageViewModelBase
{
    private readonly IAppThemeService _themeService;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLightThemeSelected))]
    [NotifyPropertyChangedFor(nameof(IsDarkThemeSelected))]
    [NotifyPropertyChangedFor(nameof(IsSystemThemeSelected))]
    [NotifyPropertyChangedFor(nameof(ActiveThemeSummary))]
    [NotifyPropertyChangedFor(nameof(CanResetDefaults))]
    private AppThemePreference _selectedTheme;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ActiveAccentName))]
    [NotifyPropertyChangedFor(nameof(CanResetDefaults))]
    private AppAccentPreference _selectedAccent;

    public AppearanceSettingsViewModel(IAppThemeService themeService)
    {
        _themeService = themeService;

        foreach (var palette in AppAccentPalette.All)
        {
            AccentOptions.Add(new AccentSwatchOptionViewModel(palette, SelectAccent));
        }

        _themeService.AppearanceChanged += (_, _) => SyncFromService();
        SyncFromService();
    }

    public override string ModuleKey => "settings-appearance";

    public override string Title => "Apariencia";

    public override string Subtitle => string.Empty;

    public override string IconData => AppIcons.Palette;

    public override string StatusLabel => "Activo";

    public ObservableCollection<AccentSwatchOptionViewModel> AccentOptions { get; } = [];

    public bool IsLightThemeSelected => SelectedTheme == AppThemePreference.Light;

    public bool IsDarkThemeSelected => SelectedTheme == AppThemePreference.Dark;

    public bool IsSystemThemeSelected => SelectedTheme == AppThemePreference.System;

    public string ActiveThemeSummary => SelectedTheme switch
    {
        AppThemePreference.Dark => "Oscuro",
        AppThemePreference.System => "Seguir al sistema",
        _ => "Claro",
    };

    public string ActiveAccentName => AppAccentPalette.Get(SelectedAccent).DisplayName;

    public bool CanResetDefaults =>
        SelectedTheme != AppThemePreference.Light ||
        SelectedAccent != AppAccentPreference.Teal;

    public override void OnNavigatedTo()
        => SyncFromService();

    [RelayCommand]
    private void SelectTheme(string themeKey)
    {
        var target = themeKey switch
        {
            "dark" => AppThemePreference.Dark,
            "system" => AppThemePreference.System,
            _ => AppThemePreference.Light,
        };

        _themeService.SetTheme(target);
    }

    [RelayCommand]
    private void ResetDefaults()
        => _themeService.ResetDefaults();

    private void SelectAccent(AppAccentPreference accent)
        => _themeService.SetAccent(accent);

    private void SyncFromService()
    {
        SelectedTheme = _themeService.CurrentTheme;
        SelectedAccent = _themeService.CurrentAccent;

        foreach (var option in AccentOptions)
        {
            option.IsSelected = option.Preference == SelectedAccent;
        }
    }
}
