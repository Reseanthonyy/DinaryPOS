using DinaryPOS.Application.Abstractions.Export;

namespace DinaryPOS.Desktop.Services;

public interface ICatalogFilePickerService
{
    Task<string?> PickCatalogFileAsync();

    Task<string?> PickCatalogExportFileAsync(string suggestedFileName, TabularExportFormat format);
}
