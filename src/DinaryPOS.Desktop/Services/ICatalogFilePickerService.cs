namespace DinaryPOS.Desktop.Services;

public interface ICatalogFilePickerService
{
    Task<string?> PickCatalogFileAsync();
}
