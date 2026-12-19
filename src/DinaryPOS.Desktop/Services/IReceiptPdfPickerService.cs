namespace DinaryPOS.Desktop.Services;

public interface IReceiptPdfPickerService
{
    Task<string?> PickPdfSavePathAsync(string suggestedFileName);
}
