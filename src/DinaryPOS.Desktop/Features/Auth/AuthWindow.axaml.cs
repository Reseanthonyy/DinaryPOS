using Avalonia.Controls;

namespace DinaryPOS.Desktop.Features.Auth;

public partial class AuthWindow : Window
{
    public AuthWindow()
    {
        InitializeComponent();
        Opened += OnOpened;
    }

    private void OnOpened(object? sender, EventArgs e)
    {
        if (DataContext is AuthViewModel vm)
        {
            if (vm.IsInitialSetup)
            {
                SetupFullNameBox.Focus();
            }
            else if (!string.IsNullOrWhiteSpace(vm.LoginUsername))
            {
                LoginPasswordBox.Focus();
            }
            else
            {
                LoginUsernameBox.Focus();
            }
        }
    }
}
