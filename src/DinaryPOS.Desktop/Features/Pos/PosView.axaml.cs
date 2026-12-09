using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace DinaryPOS.Desktop.Features.Pos;

public partial class PosView : UserControl
{
    private readonly BarcodeScannerInputBuffer _scannerBuffer = new();
    private PosViewModel? _subscribedViewModel;
    private TopLevel? _attachedTopLevel;
    private bool _suppressNextPlusMinusTextInput;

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
        _scannerBuffer.Reset();
        _suppressNextPlusMinusTextInput = false;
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
        _scannerBuffer.Reset();
        _suppressNextPlusMinusTextInput = false;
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

        if (vm.IsBarcodeScannerMode)
        {
            HandleScannerModeKeyDown(vm, e);
            return;
        }

        HandleManualModeKeyDown(vm, e);
    }

    private void HandleScannerModeKeyDown(PosViewModel vm, KeyEventArgs e)
    {
        if ((e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta)) != 0 ||
            IsPureModifierKey(e.Key))
        {
            return;
        }

        var nowMs = Environment.TickCount64;

        if (e.Key is Key.Enter or Key.Tab)
        {
            if (_scannerBuffer.TryCompleteScan(nowMs, out var scannedCode))
            {
                e.Handled = true;
                _ = vm.SubmitScannedBarcodeAsync(scannedCode);
            }

            return;
        }

        if (!_scannerBuffer.IsActiveBurst(nowMs) && vm.CanAdjustLastAddedLine)
        {
            if (IsPlusKey(e))
            {
                _scannerBuffer.Reset();
                vm.IncrementLastAddedLineCommand.Execute(null);
                e.Handled = true;
                return;
            }

            if (IsMinusKey(e))
            {
                _scannerBuffer.Reset();
                vm.DecrementLastAddedLineCommand.Execute(null);
                e.Handled = true;
                return;
            }
        }

        var symbol = ResolvePrintableSymbol(e);
        if (symbol is not null)
        {
            _scannerBuffer.RecordCharacter(symbol, nowMs);
            e.Handled = true;
        }
    }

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

        if (string.IsNullOrEmpty(vm.SearchText) &&
            vm.CanAdjustLastAddedLine &&
            (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta)) == 0)
        {
            if (IsPlusKey(e))
            {
                vm.IncrementLastAddedLineCommand.Execute(null);
                _suppressNextPlusMinusTextInput = true;
                e.Handled = true;
                return;
            }

            if (IsMinusKey(e))
            {
                vm.DecrementLastAddedLineCommand.Execute(null);
                _suppressNextPlusMinusTextInput = true;
                e.Handled = true;
            }
        }
    }

    private void OnTopLevelTextInput(object? sender, TextInputEventArgs e)
    {
        if (DataContext is not PosViewModel vm || vm.HasOpenModal)
        {
            return;
        }

        if (vm.IsBarcodeScannerMode)
        {
            e.Handled = true;
            return;
        }

        if (_suppressNextPlusMinusTextInput)
        {
            _suppressNextPlusMinusTextInput = false;
            if (e.Text is "+" or "-")
            {
                e.Handled = true;
            }
        }
    }

    private static bool IsPlusKey(KeyEventArgs e)
        => e.Key == Key.Add || string.Equals(e.KeySymbol, "+", StringComparison.Ordinal);

    private static bool IsMinusKey(KeyEventArgs e)
        => e.Key == Key.Subtract || string.Equals(e.KeySymbol, "-", StringComparison.Ordinal);

    private static bool IsPureModifierKey(Key key)
        => key is Key.LeftShift or Key.RightShift or
            Key.LeftCtrl or Key.RightCtrl or
            Key.LeftAlt or Key.RightAlt or
            Key.LWin or Key.RWin or
            Key.CapsLock or Key.NumLock;

    private static string? ResolvePrintableSymbol(KeyEventArgs e)
    {
        if (!string.IsNullOrEmpty(e.KeySymbol) && !e.KeySymbol.Any(char.IsControl))
        {
            return e.KeySymbol;
        }

        if (e.Key is >= Key.NumPad0 and <= Key.NumPad9)
        {
            return ((char)('0' + (e.Key - Key.NumPad0))).ToString();
        }

        if ((e.KeyModifiers & KeyModifiers.Shift) == 0 && e.Key is >= Key.D0 and <= Key.D9)
        {
            return ((char)('0' + (e.Key - Key.D0))).ToString();
        }

        return null;
    }
}
