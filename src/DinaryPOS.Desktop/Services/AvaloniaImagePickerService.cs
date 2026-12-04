using Avalonia.Controls;
using Avalonia.Platform.Storage;
using DinaryPOS.Desktop.Shell;

namespace DinaryPOS.Desktop.Services;

public sealed class AvaloniaImagePickerService : IImagePickerService
{
    private readonly MainWindow _mainWindow;

    public AvaloniaImagePickerService(MainWindow mainWindow)
    {
        _mainWindow = mainWindow;
    }

    public async Task<string?> PickImageFileAsync()
    {
        var topLevel = TopLevel.GetTopLevel(_mainWindow);
        if (topLevel?.StorageProvider is null)
        {
            return null;
        }

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Seleccionar imagen del producto",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Imágenes")
                {
                    Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp"],
                },
            ],
        });

        var selected = files.Count > 0 ? files[0] : null;
        return selected?.TryGetLocalPath();
    }
}
