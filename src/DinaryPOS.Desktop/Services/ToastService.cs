using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace DinaryPOS.Desktop.Services;

public sealed partial class ToastService : ObservableObject, IToastService
{
    private int _version;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVisible))]
    private string? _message;

    [ObservableProperty]
    private bool _isError;

    public bool IsVisible => !string.IsNullOrWhiteSpace(Message);

    public void ShowSuccess(string message) => Show(message, isError: false, delayMs: 3500);

    public void ShowError(string message) => Show(message, isError: true, delayMs: 5000);

    [RelayCommand]
    public void Dismiss()
    {
        _version++;
        Message = null;
        IsError = false;
    }

    private void Show(string message, bool isError, int delayMs)
    {
        var version = ++_version;
        Message = message;
        IsError = isError;

        _ = AutoDismissAsync(version, delayMs);
    }

    private async Task AutoDismissAsync(int version, int delayMs)
    {
        await Task.Delay(delayMs);
        if (_version == version)
        {
            Message = null;
            IsError = false;
        }
    }
}
