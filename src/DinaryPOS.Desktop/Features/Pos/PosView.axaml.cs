using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using DinaryPOS.Desktop.Common;

namespace DinaryPOS.Desktop.Features.Pos;

public partial class PosView : UserControl
{
    private readonly BarcodeScannerKeyboardHandler _scannerKeyboard = new();
    private PosViewModel? _subscribedViewModel;
    private TopLevel? _attachedTopLevel;

    public PosView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        PosSearchBox.KeyDown += OnSearchBoxKeyDown;
        BulkInputBox.KeyDown += OnBulkInputKeyDown;
        LinePriceInputBox.KeyDown += OnLinePriceInputKeyDown;
        CashInputBox.KeyDown += OnCashInputKeyDown;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        AttachTopLevelHandlers();
        SubscribeToViewModel(DataContext as PosViewModel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        DetachTopLevelHandlers();
        _scannerKeyboard.Reset();
        UnsubscribeFromViewModel();
        base.OnDetachedFromVisualTree(e);
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        SubscribeToViewModel(DataContext as PosViewModel);
    }

    private void AttachTopLevelHandlers()
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (ReferenceEquals(_attachedTopLevel, topLevel))
        {
            return;
        }

        DetachTopLevelHandlers();

        if (topLevel is not null)
        {
            topLevel.AddHandler(KeyDownEvent, OnTopLevelKeyDown, RoutingStrategies.Tunnel);
            topLevel.AddHandler(TextInputEvent, OnTopLevelTextInput, RoutingStrategies.Tunnel);
            _attachedTopLevel = topLevel;
        }
    }

    private void DetachTopLevelHandlers()
    {
        if (_attachedTopLevel is not null)
        {
            _attachedTopLevel.RemoveHandler(KeyDownEvent, OnTopLevelKeyDown);
            _attachedTopLevel.RemoveHandler(TextInputEvent, OnTopLevelTextInput);
            _attachedTopLevel = null;
        }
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
            vm.ClearSearchFocusRequested += OnClearSearchFocusRequested;
            vm.HighlightedSearchIndexChanged += OnHighlightedSearchIndexChanged;
            _subscribedViewModel = vm;
        }
    }

    private void UnsubscribeFromViewModel()
    {
        if (_subscribedViewModel is not null)
        {
            _subscribedViewModel.FocusSearchRequested -= OnFocusSearchRequested;
            _subscribedViewModel.ClearSearchFocusRequested -= OnClearSearchFocusRequested;
            _subscribedViewModel.HighlightedSearchIndexChanged -= OnHighlightedSearchIndexChanged;
            _subscribedViewModel = null;
        }
    }

    private void OnFocusSearchRequested(object? sender, EventArgs e)
    {
        FocusSearchBox();
    }

    private void OnClearSearchFocusRequested(object? sender, EventArgs e)
    {
        _scannerKeyboard.Reset();
        Dispatcher.UIThread.Post(() =>
            _attachedTopLevel?.FocusManager?.Focus(null, NavigationMethod.Unspecified, KeyModifiers.None));
    }

    private void OnHighlightedSearchIndexChanged(object? sender, int index)
    {
        if (index < 0)
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            SearchResultsItemsControl.ContainerFromIndex(index)?.BringIntoView();
        }, DispatcherPriority.Loaded);
    }

    private void FocusSearchBox()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (DataContext is PosViewModel { IsManualSearchMode: true })
            {
                PosSearchBox.Focus();
            }
        });
    }

    private void OnSearchResultPointerEntered(object? sender, PointerEventArgs e)
    {
        if (sender is Control { DataContext: PosProductCardViewModel item } &&
            DataContext is PosViewModel vm)
        {
            vm.HighlightSearchResult(item);
        }
    }

    private void OnSearchBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (!e.Handled && e.Key is Key.Enter or Key.Return && DataContext is PosViewModel vm)
        {
            vm.SubmitSearchCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnBulkInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Return && DataContext is PosViewModel vm)
        {
            vm.ConfirmBulkModalCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnLinePriceInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Return && DataContext is PosViewModel vm)
        {
            vm.ConfirmLinePriceModalCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnCashInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Return && DataContext is PosViewModel vm)
        {
            vm.ConfirmPaymentCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnTopLevelKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not PosViewModel vm)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            if (vm.CloseActiveOverlayIfAny())
            {
                e.Handled = true;
            }

            return;
        }

        if (vm.HasOpenModal)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.F2:
                if (vm.IsManualSearchMode)
                {
                    FocusSearchBox();
                }

                e.Handled = true;
                return;

            case Key.F8:
                vm.NewTicketCommand.Execute(null);
                e.Handled = true;
                return;

            case Key.F11:
                vm.QuickPayCommand.Execute(null);
                e.Handled = true;
                return;

            case Key.F12:
                vm.OpenPaymentModalCommand.Execute(null);
                e.Handled = true;
                return;
        }

        if (IsReceivedCashInputFocused())
        {
            return;
        }

        if (vm.IsBarcodeScannerMode)
        {
            HandleScannerModeKeyDown(vm, e);
            return;
        }

        HandleManualModeKeyDown(vm, e);
    }

    private void HandleScannerModeKeyDown(PosViewModel vm, KeyEventArgs e)
        => _scannerKeyboard.HandleScannerModeKeyDown(
            e,
            vm.CanAdjustLastAddedLine,
            () => vm.IncrementLastAddedLineCommand.Execute(null),
            () => vm.DecrementLastAddedLineCommand.Execute(null),
            scannedCode => _ = vm.SubmitScannedBarcodeAsync(scannedCode));

    private void HandleManualModeKeyDown(PosViewModel vm, KeyEventArgs e)
    {
        if (vm.IsSearchDropdownOpen)
        {
            switch (e.Key)
            {
                case Key.Down:
                    vm.MoveSearchSelectionDownCommand.Execute(null);
                    e.Handled = true;
                    return;

                case Key.Up:
                    vm.MoveSearchSelectionUpCommand.Execute(null);
                    e.Handled = true;
                    return;

                case Key.Enter:
                    vm.SubmitSearchCommand.Execute(null);
                    e.Handled = true;
                    return;
            }
        }

        _scannerKeyboard.TryHandleManualPlusMinusKeyDown(
            e,
            canTriggerShortcut: string.IsNullOrEmpty(vm.SearchText),
            vm.CanAdjustLastAddedLine,
            () => vm.IncrementLastAddedLineCommand.Execute(null),
            () => vm.DecrementLastAddedLineCommand.Execute(null));
    }

    private void OnTopLevelTextInput(object? sender, TextInputEventArgs e)
    {
        if (DataContext is not PosViewModel vm || vm.HasOpenModal || IsReceivedCashInputFocused())
        {
            return;
        }

        _scannerKeyboard.HandleTextInput(e, vm.IsBarcodeScannerMode);
    }

    private bool IsReceivedCashInputFocused() => ReceivedCashInputBox.IsFocused;
}
