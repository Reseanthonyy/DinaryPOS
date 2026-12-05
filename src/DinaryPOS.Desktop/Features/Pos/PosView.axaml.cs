using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace DinaryPOS.Desktop.Features.Pos;

public partial class PosView : UserControl
{
    public PosView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        KeyDown += OnViewKeyDown;
        PosSearchBox.KeyDown += OnSearchBoxKeyDown;
        BulkInputBox.KeyDown += OnBulkInputKeyDown;
        CashInputBox.KeyDown += OnCashInputKeyDown;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (DataContext is PosViewModel vm)
        {
            vm.FocusSearchRequested += (_, _) => FocusSearchBox();
        }
    }

    private void FocusSearchBox()
    {
        Dispatcher.UIThread.Post(() => PosSearchBox.Focus());
    }

    private void OnSearchBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is PosViewModel vm)
        {
            vm.SubmitSearchCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnBulkInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is PosViewModel vm)
        {
            vm.ConfirmBulkModalCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnCashInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is PosViewModel vm)
        {
            vm.ConfirmPaymentCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnViewKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not PosViewModel vm)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Escape:
                if (vm.IsPaymentModalOpen)
                {
                    vm.CancelPaymentModalCommand.Execute(null);
                    e.Handled = true;
                }
                else if (vm.IsBulkModalOpen)
                {
                    vm.CancelBulkModalCommand.Execute(null);
                    e.Handled = true;
                }
                break;

            case Key.F2:
                FocusSearchBox();
                e.Handled = true;
                break;

            case Key.F8:
                vm.NewTicketCommand.Execute(null);
                e.Handled = true;
                break;

            case Key.F11:
                if (!vm.IsPaymentModalOpen && !vm.IsBulkModalOpen)
                {
                    vm.QuickPayCommand.Execute(null);
                    e.Handled = true;
                }
                break;

            case Key.F12:
                if (!vm.IsPaymentModalOpen && !vm.IsBulkModalOpen)
                {
                    vm.OpenPaymentModalCommand.Execute(null);
                    e.Handled = true;
                }
                break;
        }
    }
}
