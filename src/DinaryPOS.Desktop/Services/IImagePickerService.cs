namespace DinaryPOS.Desktop.Services;

public interface IImagePickerService
{
    Task<string?> PickImageFileAsync();
}
