using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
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
        var activeWindow = (Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow
            ?? _mainWindow;
        var topLevel = TopLevel.GetTopLevel(activeWindow);
        if (topLevel?.StorageProvider is null)
        {
            return null;
        }

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Seleccionar imagen",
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
