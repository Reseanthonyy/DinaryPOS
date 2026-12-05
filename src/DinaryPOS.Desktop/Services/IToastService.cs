using System.ComponentModel;

namespace DinaryPOS.Desktop.Services;

public interface IToastService : INotifyPropertyChanged
{
    string? Message { get; }

    bool IsError { get; }

    bool IsVisible { get; }

    void ShowSuccess(string message);

    void ShowError(string message);

    void Dismiss();
}
