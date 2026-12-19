using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;

namespace DinaryPOS.Desktop.Services;

public sealed class AvaloniaReceiptPdfPickerService : IReceiptPdfPickerService
{
    public async Task<string?> PickPdfSavePathAsync(string suggestedFileName)
    {
        var window = (Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        var topLevel = window is not null ? TopLevel.GetTopLevel(window) : null;
        if (topLevel?.StorageProvider is null)
        {
            return null;
        }

        var fileType = new FilePickerFileType("Documento PDF (.pdf)")
        {
            Patterns = ["*.pdf"],
        };

        var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Guardar ticket en PDF",
            SuggestedFileName = suggestedFileName,
            DefaultExtension = "pdf",
            ShowOverwritePrompt = true,
            SuggestedFileType = fileType,
            FileTypeChoices = [fileType],
        });

        var localPath = file?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(localPath))
        {
            return null;
        }

        if (!string.Equals(Path.GetExtension(localPath), ".pdf", StringComparison.OrdinalIgnoreCase))
        {
            localPath = $"{localPath}.pdf";
        }

        return localPath;
    }
}
