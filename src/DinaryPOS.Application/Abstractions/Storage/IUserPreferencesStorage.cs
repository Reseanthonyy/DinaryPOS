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

public enum TicketOutputMode
{
    Preview,
    DirectPrinter,
}

public enum TicketPaperWidth
{
    Width80Mm = 80,
    Width58Mm = 58,
}

public sealed record PrintingPreferences(
    TicketOutputMode OutputMode = TicketOutputMode.Preview,
    string? PrinterName = null,
    TicketPaperWidth PaperWidth = TicketPaperWidth.Width80Mm,
    bool AutoCut = true);

public sealed record UserPreferences(
    AppThemePreference Theme = AppThemePreference.Light,
    string? RememberedUsername = null,
    AppAccentPreference Accent = AppAccentPreference.Teal,
    PrintingPreferences? Printing = null)
{
    public PrintingPreferences GetPrintingPreferences() => Printing ?? new PrintingPreferences();
}

public interface IUserPreferencesStorage
{
    UserPreferences Load();

    void Save(UserPreferences preferences);
}
