namespace DinaryPOS.Application.Abstractions.Storage;

public enum AppThemePreference
{
    Light,
    Dark,
    System,
}

public enum AppAccentPreference
{
    Teal,
    Blue,
    Indigo,
    Emerald,
    Terracotta,
    Rose,
    Slate,
}

public sealed record UserPreferences(
    AppThemePreference Theme = AppThemePreference.Light,
    string? RememberedUsername = null,
    AppAccentPreference Accent = AppAccentPreference.Teal);

public interface IUserPreferencesStorage
{
    UserPreferences Load();

    void Save(UserPreferences preferences);
}
