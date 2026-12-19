using DinaryPOS.Application.Abstractions.Storage;
using DinaryPOS.Infrastructure.Storage;
using Xunit;

namespace DinaryPOS.Infrastructure.Tests;

public sealed class LocalUserPreferencesStorageTests : IDisposable
{
    private readonly string _tempDir;
    private readonly LocalUserPreferencesStorage _storage;

    public LocalUserPreferencesStorageTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"dinarypos-prefs-{Guid.NewGuid():N}");
        _storage = new LocalUserPreferencesStorage(_tempDir);
    }

    [Fact]
    public void Load_WhenFileDoesNotExist_ReturnsLightDefault()
    {
        var loaded = _storage.Load();

        Assert.Equal(AppThemePreference.Light, loaded.Theme);
    }

    [Fact]
    public void SaveAndLoad_WhenThemeIsDarkThenLight_PersistsEachPreference()
    {
        _storage.Save(new UserPreferences(AppThemePreference.Dark));
        Assert.Equal(AppThemePreference.Dark, _storage.Load().Theme);

        _storage.Save(new UserPreferences(AppThemePreference.Light));
        Assert.Equal(AppThemePreference.Light, _storage.Load().Theme);
    }

    [Fact]
    public void Load_WhenFileContainsInvalidJson_ReturnsLightDefault()
    {
        Directory.CreateDirectory(_tempDir);
        File.WriteAllText(Path.Combine(_tempDir, "preferences.json"), "{ invalid json");

        var loaded = _storage.Load();

        Assert.Equal(AppThemePreference.Light, loaded.Theme);
    }

    [Fact]
    public void Load_WhenThemeValueIsUnknownOrUndefined_ReturnsLightDefault()
    {
        Directory.CreateDirectory(_tempDir);
        File.WriteAllText(Path.Combine(_tempDir, "preferences.json"), """{"theme": 999}""");

        var loaded = _storage.Load();

        Assert.Equal(AppThemePreference.Light, loaded.Theme);
        Assert.Equal(AppAccentPreference.Teal, loaded.Accent);
    }

    [Fact]
    public void SaveAndLoad_WhenThemeIsSystemAndAccentIsRose_PersistsAndPreservesRememberedUsername()
    {
        _storage.Save(new UserPreferences(AppThemePreference.System, "cajero1", AppAccentPreference.Rose));

        var loaded = _storage.Load();

        Assert.Equal(AppThemePreference.System, loaded.Theme);
        Assert.Equal("cajero1", loaded.RememberedUsername);
        Assert.Equal(AppAccentPreference.Rose, loaded.Accent);
    }

    [Fact]
    public void Load_WhenLegacyJsonHasNoAccentOrUndefinedAccent_FallsBackToTeal()
    {
        Directory.CreateDirectory(_tempDir);
        File.WriteAllText(Path.Combine(_tempDir, "preferences.json"), """{"theme": "Dark", "rememberedUsername": "rosa"}""");

        var legacyLoaded = _storage.Load();
        Assert.Equal(AppThemePreference.Dark, legacyLoaded.Theme);
        Assert.Equal("rosa", legacyLoaded.RememberedUsername);
        Assert.Equal(AppAccentPreference.Teal, legacyLoaded.Accent);

        File.WriteAllText(Path.Combine(_tempDir, "preferences.json"), """{"theme": "Light", "accent": 999}""");

        var invalidAccentLoaded = _storage.Load();
        Assert.Equal(AppThemePreference.Light, invalidAccentLoaded.Theme);
        Assert.Equal(AppAccentPreference.Teal, invalidAccentLoaded.Accent);
    }

    [Fact]
    public void SaveAndLoad_WhenPrintingPreferencesSet_PersistsAndNormalizesDefaults()
    {
        _storage.Save(new UserPreferences(
            AppThemePreference.Dark,
            "admin",
            AppAccentPreference.Emerald,
            new PrintingPreferences(
                OutputMode: TicketOutputMode.DirectPrinter,
                PrinterName: "  EPSON-TM-T20  ",
                PaperWidth: TicketPaperWidth.Width58Mm,
                AutoCut: false)));

        var loaded = _storage.Load();
        Assert.Equal(AppThemePreference.Dark, loaded.Theme);
        Assert.Equal("admin", loaded.RememberedUsername);
        Assert.Equal(AppAccentPreference.Emerald, loaded.Accent);
        Assert.Equal(TicketOutputMode.DirectPrinter, loaded.GetPrintingPreferences().OutputMode);
        Assert.Equal("EPSON-TM-T20", loaded.GetPrintingPreferences().PrinterName);
        Assert.Equal(TicketPaperWidth.Width58Mm, loaded.GetPrintingPreferences().PaperWidth);
        Assert.False(loaded.GetPrintingPreferences().AutoCut);

        File.WriteAllText(
            Path.Combine(_tempDir, "preferences.json"),
            """{"theme":"Light","printing":{"outputMode":999,"paperWidth":999,"printerName":"   ","autoCut":true}}""");

        var normalized = _storage.Load().GetPrintingPreferences();
        Assert.Equal(TicketOutputMode.Preview, normalized.OutputMode);
        Assert.Equal(TicketPaperWidth.Width80Mm, normalized.PaperWidth);
        Assert.Null(normalized.PrinterName);
        Assert.True(normalized.AutoCut);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
