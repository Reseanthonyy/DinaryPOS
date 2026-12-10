using Avalonia.Controls;
using Avalonia.Platform.Storage;
using DinaryPOS.Application.Abstractions.Export;
using DinaryPOS.Desktop.Shell;

namespace DinaryPOS.Desktop.Services;

public sealed class AvaloniaCatalogFilePickerService : ICatalogFilePickerService
{
    private readonly MainWindow _mainWindow;

    public AvaloniaCatalogFilePickerService(MainWindow mainWindow)
    {
        _mainWindow = mainWindow;
    }

    public async Task<string?> PickCatalogFileAsync()
    {
        var topLevel = TopLevel.GetTopLevel(_mainWindow);
        if (topLevel?.StorageProvider is null)
        {
            return null;
        }

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Seleccionar archivo de catálogo (.xlsx o .csv)",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Catálogo Excel / CSV")
                {
                    Patterns = ["*.xlsx", "*.csv"],
                },
            ],
        });

        var selected = files.Count > 0 ? files[0] : null;
        return selected?.TryGetLocalPath();
    }

    public async Task<string?> PickCatalogExportFileAsync(
        string suggestedFileName,
        TabularExportFormat format)
    {
        var topLevel = TopLevel.GetTopLevel(_mainWindow);
        if (topLevel?.StorageProvider is null)
        {
            return null;
        }

        var isCsv = format == TabularExportFormat.Csv;
        var ext = isCsv ? "csv" : "xlsx";
        var fileType = isCsv
            ? new FilePickerFileType("CSV (delimitado por comas)") { Patterns = ["*.csv"] }
            : new FilePickerFileType("Libro de Excel (.xlsx)") { Patterns = ["*.xlsx"] };

        var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Exportar catálogo de productos",
            SuggestedFileName = suggestedFileName,
            DefaultExtension = ext,
            ShowOverwritePrompt = true,
            SuggestedFileType = fileType,
            FileTypeChoices = [fileType],
        });

        var localPath = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(localPath))
        {
            return null;
        }

        var expectedExt = $".{ext}";
        if (!string.Equals(Path.GetExtension(localPath), expectedExt, StringComparison.OrdinalIgnoreCase))
        {
            localPath = $"{localPath}{expectedExt}";
        }

        return localPath;
    }
}
