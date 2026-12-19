using System.Text.Json;
using System.Text.Json.Serialization;
using DinaryPOS.Application.Abstractions.Storage;

namespace DinaryPOS.Infrastructure.Storage;

public sealed class LocalUserPreferencesStorage : IUserPreferencesStorage
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _baseDataDirectory;
    private readonly string _filePath;

    public LocalUserPreferencesStorage(string? baseDataDirectory = null)
    {
        _baseDataDirectory = baseDataDirectory ?? AppPaths.DataDirectory;
        _filePath = Path.Combine(_baseDataDirectory, "preferences.json");
    }

    public UserPreferences Load()
    {
        if (!File.Exists(_filePath))
        {
            return new UserPreferences();
        }

        try
        {
            var json = File.ReadAllText(_filePath);
            var parsed = JsonSerializer.Deserialize<UserPreferences>(json, SerializerOptions);
            if (parsed is null)
            {
                return new UserPreferences();
            }

            return Normalize(parsed);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return new UserPreferences();
        }
    }

    public void Save(UserPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);

        var normalized = Normalize(preferences);

        try
        {
            Directory.CreateDirectory(_baseDataDirectory);
            var json = JsonSerializer.Serialize(normalized, SerializerOptions);
            var tempPath = _filePath + ".tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, _filePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Persisting a UI preference should never fail or block the theme toggle
        }
    }

    private static UserPreferences Normalize(UserPreferences preferences)
    {
        var theme = Enum.IsDefined(preferences.Theme)
            ? preferences.Theme
            : AppThemePreference.Light;

        var accent = Enum.IsDefined(preferences.Accent)
            ? preferences.Accent
            : AppAccentPreference.Teal;

        var printing = preferences.Printing;
        PrintingPreferences normalizedPrinting;
        if (printing is null)
        {
            normalizedPrinting = new PrintingPreferences();
        }
        else
        {
            var outputMode = Enum.IsDefined(printing.OutputMode)
                ? printing.OutputMode
                : TicketOutputMode.Preview;
            var paperWidth = Enum.IsDefined(printing.PaperWidth)
                ? printing.PaperWidth
                : TicketPaperWidth.Width80Mm;
            var printerName = string.IsNullOrWhiteSpace(printing.PrinterName)
                ? null
                : printing.PrinterName.Trim();

            normalizedPrinting = printing with
            {
                OutputMode = outputMode,
                PaperWidth = paperWidth,
                PrinterName = printerName,
            };
        }

        return preferences with
        {
            Theme = theme,
            Accent = accent,
            Printing = normalizedPrinting,
        };
    }
}
