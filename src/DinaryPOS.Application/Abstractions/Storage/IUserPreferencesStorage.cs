namespace DinaryPOS.Application.Abstractions.Storage;

public enum AppThemePreference
{
    Light,
    Dark,
}

public sealed record UserPreferences(
    AppThemePreference Theme = AppThemePreference.Light,
    string? RememberedUsername = null);

public interface IUserPreferencesStorage
{
    UserPreferences Load();

    void Save(UserPreferences preferences);
}
