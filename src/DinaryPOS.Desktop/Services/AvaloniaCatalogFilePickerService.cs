using Avalonia.Controls;
using Avalonia.Platform.Storage;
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
}
