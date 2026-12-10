namespace DinaryPOS.Application.Abstractions.Storage;

public enum AppThemePreference
{
    Light,
    Dark,
}

public sealed record UserPreferences(
    AppThemePreference Theme = AppThemePreference.Light,
    Guid? RememberedUserId = null);

public interface IUserPreferencesStorage
{
    UserPreferences Load();

    void Save(UserPreferences preferences);
}
