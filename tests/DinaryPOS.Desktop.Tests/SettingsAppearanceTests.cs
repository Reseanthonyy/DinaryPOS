using Avalonia.Media;
using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Desktop.Features.Settings;
using DinaryPOS.Desktop.Services;
using Xunit;

namespace DinaryPOS.Desktop.Tests;

public sealed class SettingsAppearanceTests
{
    private sealed class InMemoryPreferencesStorage : IUserPreferencesStorage
    {
        public UserPreferences Current { get; private set; } = new();

        public int SaveCount { get; private set; }

        public UserPreferences Load() => Current;

        public void Save(UserPreferences preferences)
        {
            Current = preferences;
            SaveCount++;
        }
    }

    [Fact]
    public void AppAccentPalette_All_ContainsEveryEnumValueWithValidColors()
    {
        var allValues = Enum.GetValues<AppAccentPreference>();

        Assert.Equal(allValues.Length, AppAccentPalette.All.Count);
        foreach (var value in allValues)
        {
            var palette = AppAccentPalette.Get(value);
            Assert.Equal(value, palette.Preference);
            Assert.False(string.IsNullOrWhiteSpace(palette.DisplayName));
            _ = Color.Parse(palette.SwatchHex);
            _ = Color.Parse(palette.LightPrimary);
            _ = Color.Parse(palette.LightHover);
            _ = Color.Parse(palette.LightPressed);
            _ = Color.Parse(palette.LightForeground);
            _ = Color.Parse(palette.LightSoft);
            _ = Color.Parse(palette.LightPrimaryEntryBorder);
            _ = Color.Parse(palette.DarkPrimary);
            _ = Color.Parse(palette.DarkHover);
            _ = Color.Parse(palette.DarkPressed);
            _ = Color.Parse(palette.DarkForeground);
            _ = Color.Parse(palette.DarkSoft);
            _ = Color.Parse(palette.DarkPrimaryEntryBorder);
        }
    }

    [Fact]
    public void AppThemeService_SetThemeSetAccentToggleAndReset_ShouldPersistPreserveUsernameAndNotify()
    {
        var storage = new InMemoryPreferencesStorage();
        storage.Save(new UserPreferences(AppThemePreference.Light, "rosa", AppAccentPreference.Teal));

        var service = new AppThemeService(storage);
        var events = 0;
        service.AppearanceChanged += (_, _) => events++;

        service.Initialize();
        Assert.Equal(AppThemePreference.Light, service.CurrentTheme);
        Assert.Equal(AppAccentPreference.Teal, service.CurrentAccent);
        Assert.Equal(1, events);

        service.SetTheme(AppThemePreference.System);
        Assert.Equal(AppThemePreference.System, service.CurrentTheme);
        Assert.Equal(AppThemePreference.System, storage.Current.Theme);
        Assert.Equal("rosa", storage.Current.RememberedUsername);

        service.SetAccent(AppAccentPreference.Blue);
        Assert.Equal(AppAccentPreference.Blue, service.CurrentAccent);
        Assert.Equal(AppAccentPreference.Blue, storage.Current.Accent);
        Assert.Equal("rosa", storage.Current.RememberedUsername);

        service.ToggleDarkLight();
        Assert.Equal(AppThemePreference.Dark, service.CurrentTheme);
        Assert.Equal(AppAccentPreference.Blue, storage.Current.Accent);

        service.ToggleDarkLight();
        Assert.Equal(AppThemePreference.Light, service.CurrentTheme);

        service.ResetDefaults();
        Assert.Equal(AppThemePreference.Light, service.CurrentTheme);
        Assert.Equal(AppAccentPreference.Teal, service.CurrentAccent);
        Assert.Equal("rosa", storage.Current.RememberedUsername);
        Assert.Equal(6, events);
    }

    [Fact]
    public void SettingsViewModel_DefaultsToAppearanceAndSwitchesAcrossAllFourTabs()
    {
        var storage = new InMemoryPreferencesStorage();
        var themeService = new AppThemeService(storage);
        var appearanceVm = new AppearanceSettingsViewModel(themeService);
        var settingsVm = new SettingsViewModel(appearanceVm);

        Assert.True(settingsVm.IsAppearanceTab);
        Assert.Same(appearanceVm, settingsVm.ActiveTabViewModel);

        settingsVm.SelectTabCommand.Execute("business");
        Assert.True(settingsVm.IsBusinessTab);
        Assert.Equal("Negocio y tickets", settingsVm.ActiveTabViewModel.Title);
        Assert.Equal("Próximamente", settingsVm.ActiveTabViewModel.StatusLabel);

        settingsVm.SelectTabCommand.Execute("printing");
        Assert.True(settingsVm.IsPrintingTab);
        Assert.Equal("Impresión y respaldos", settingsVm.ActiveTabViewModel.Title);

        settingsVm.SelectTabCommand.Execute("license");
        Assert.True(settingsVm.IsLicenseTab);
        Assert.Equal("Licencia", settingsVm.ActiveTabViewModel.Title);

        settingsVm.SelectTabCommand.Execute("appearance");
        Assert.True(settingsVm.IsAppearanceTab);
        Assert.Same(appearanceVm, settingsVm.ActiveTabViewModel);
    }

    [Fact]
    public void AppearanceSettingsViewModel_SyncsWithServiceAndResetsDefaults()
    {
        var storage = new InMemoryPreferencesStorage();
        var themeService = new AppThemeService(storage);
        var vm = new AppearanceSettingsViewModel(themeService);

        Assert.True(vm.IsLightThemeSelected);
        Assert.False(vm.CanResetDefaults);
        Assert.Equal("Cian", vm.ActiveAccentName);

        vm.SelectThemeCommand.Execute("system");
        Assert.True(vm.IsSystemThemeSelected);
        Assert.True(vm.CanResetDefaults);

        var indigoOption = Assert.Single(vm.AccentOptions, o => o.Preference == AppAccentPreference.Indigo);
        indigoOption.SelectCommand.Execute(null);
        Assert.True(indigoOption.IsSelected);
        Assert.Equal("Índigo", vm.ActiveAccentName);
        Assert.Equal(AppAccentPreference.Indigo, storage.Current.Accent);

        // External moon toggle keeps AppearanceSettingsViewModel in sync
        themeService.ToggleDarkLight();
        Assert.True(vm.IsDarkThemeSelected);

        vm.ResetDefaultsCommand.Execute(null);
        Assert.True(vm.IsLightThemeSelected);
        Assert.Equal("Cian", vm.ActiveAccentName);
        Assert.False(vm.CanResetDefaults);
    }
}
