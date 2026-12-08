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
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
