using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace DinaryPOS.Desktop.Features.Pos;

public partial class PosView : UserControl
{
    private PosViewModel? _subscribedViewModel;

    public PosView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        KeyDown += OnViewKeyDown;
        PosSearchBox.KeyDown += OnSearchBoxKeyDown;
        BulkInputBox.KeyDown += OnBulkInputKeyDown;
        LinePriceInputBox.KeyDown += OnLinePriceInputKeyDown;
        CashInputBox.KeyDown += OnCashInputKeyDown;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        SubscribeToViewModel(DataContext as PosViewModel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        UnsubscribeFromViewModel();
        base.OnDetachedFromVisualTree(e);
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        SubscribeToViewModel(DataContext as PosViewModel);
    }

    private void SubscribeToViewModel(PosViewModel? vm)
    {
        if (ReferenceEquals(_subscribedViewModel, vm))
        {
            return;
        }

        UnsubscribeFromViewModel();

        if (vm is not null)
        {
            vm.FocusSearchRequested += OnFocusSearchRequested;
            _subscribedViewModel = vm;
        }
    }

    private void UnsubscribeFromViewModel()
    {
        if (_subscribedViewModel is not null)
        {
            _subscribedViewModel.FocusSearchRequested -= OnFocusSearchRequested;
            _subscribedViewModel = null;
        }
    }

    private void OnFocusSearchRequested(object? sender, EventArgs e)
    {
        FocusSearchBox();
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

    private void OnLinePriceInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is PosViewModel vm)
        {
            vm.ConfirmLinePriceModalCommand.Execute(null);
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
                if (vm.CloseActiveOverlayIfAny())
                {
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
                if (!vm.HasOpenModal)
                {
                    vm.QuickPayCommand.Execute(null);
                    e.Handled = true;
                }
                break;

            case Key.F12:
                if (!vm.HasOpenModal)
                {
                    vm.OpenPaymentModalCommand.Execute(null);
                    e.Handled = true;
                }
                break;
        }
    }
}
