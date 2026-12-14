using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace DinaryPOS.Desktop.Common;

/// <summary>
/// ViewModel contract for table views supporting dual Lupa / Barcode Scanner mode.
/// </summary>
public interface IScannerTableViewModel
{
    bool IsBarcodeScannerMode { get; }

    bool IsManualSearchMode { get; }

    bool HasOpenModal { get; }

    bool CanAdjustLastScanned { get; }

    string SearchText { get; }

    event EventHandler? FocusSearchRequested;

    event EventHandler? ClearSearchFocusRequested;

    event EventHandler? ScrollToTopRequested;

    void SwitchToManualModeForCellEdit();

    void SubmitScannedBarcode(string rawBarcode);

    void IncrementLastScanned();

    void DecrementLastScanned();

    bool CloseActiveOverlayIfAny();
}

/// <summary>
/// Attaches TopLevel HID barcode scanner capture, cell-edit auto-fallback to manual mode,
/// and F2/Escape/+/- shortcuts to a UserControl hosting a search box and product ListBox.
/// </summary>
public sealed class ScannerTableViewAttachment
{
    private readonly UserControl _host;
    private readonly TextBox _searchBox;
    private readonly ListBox _productsList;
    private readonly Func<IScannerTableViewModel?> _getViewModel;
    private readonly BarcodeScannerKeyboardHandler _keyboard = new();

    private IScannerTableViewModel? _subscribedViewModel;
    private TopLevel? _attachedTopLevel;

    public ScannerTableViewAttachment(
        UserControl host,
        TextBox searchBox,
        ListBox productsList,
        Func<IScannerTableViewModel?> getViewModel)
    {
        _host = host;
        _searchBox = searchBox;
        _productsList = productsList;
        _getViewModel = getViewModel;

        _host.DataContextChanged += OnDataContextChanged;
        _host.AddHandler(InputElement.GotFocusEvent, OnHostGotFocus, RoutingStrategies.Bubble);
    }

    public void OnAttachedToVisualTree()
    {
        AttachTopLevelHandlers();
        SubscribeToViewModel(_getViewModel());
    }

    public void OnDetachedFromVisualTree()
    {
        DetachTopLevelHandlers();
        _keyboard.Reset();
        UnsubscribeFromViewModel();
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
        => SubscribeToViewModel(_getViewModel());

    private void AttachTopLevelHandlers()
    {
        var topLevel = TopLevel.GetTopLevel(_host);
        if (ReferenceEquals(_attachedTopLevel, topLevel))
        {
            return;
        }

        DetachTopLevelHandlers();

        if (topLevel is not null)
        {
            topLevel.AddHandler(InputElement.KeyDownEvent, OnTopLevelKeyDown, RoutingStrategies.Tunnel);
            topLevel.AddHandler(InputElement.TextInputEvent, OnTopLevelTextInput, RoutingStrategies.Tunnel);
            _attachedTopLevel = topLevel;
        }
    }

    private void DetachTopLevelHandlers()
    {
        if (_attachedTopLevel is not null)
        {
            _attachedTopLevel.RemoveHandler(InputElement.KeyDownEvent, OnTopLevelKeyDown);
            _attachedTopLevel.RemoveHandler(InputElement.TextInputEvent, OnTopLevelTextInput);
            _attachedTopLevel = null;
        }
    }

    private void SubscribeToViewModel(IScannerTableViewModel? vm)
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
            vm.ScrollToTopRequested += OnScrollToTopRequested;
            _subscribedViewModel = vm;
        }
    }

    private void UnsubscribeFromViewModel()
    {
        if (_subscribedViewModel is not null)
        {
            _subscribedViewModel.FocusSearchRequested -= OnFocusSearchRequested;
            _subscribedViewModel.ClearSearchFocusRequested -= OnClearSearchFocusRequested;
            _subscribedViewModel.ScrollToTopRequested -= OnScrollToTopRequested;
            _subscribedViewModel = null;
        }
    }

    private void OnFocusSearchRequested(object? sender, EventArgs e) => FocusSearchBox();

    private void OnClearSearchFocusRequested(object? sender, EventArgs e)
    {
        _keyboard.Reset();
        Dispatcher.UIThread.Post(() =>
            _attachedTopLevel?.FocusManager?.Focus(null, NavigationMethod.Unspecified, KeyModifiers.None));
    }

    private void OnScrollToTopRequested(object? sender, EventArgs e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_productsList.ItemCount > 0)
            {
                _productsList.ScrollIntoView(0);
            }
        }, DispatcherPriority.Loaded);
    }

    private void FocusSearchBox()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_getViewModel() is { IsManualSearchMode: true })
            {
                _searchBox.Focus();
            }
        });
    }

    private void OnHostGotFocus(object? sender, FocusChangedEventArgs e)
    {
        if (_getViewModel() is not { IsBarcodeScannerMode: true, HasOpenModal: false } vm)
        {
            return;
        }

        var focusedTextBox = FindAncestorTextBox(e.Source as Visual);
        if (focusedTextBox is not null && !ReferenceEquals(focusedTextBox, _searchBox))
        {
            _keyboard.Reset();
            vm.SwitchToManualModeForCellEdit();
        }
    }

    private void OnTopLevelKeyDown(object? sender, KeyEventArgs e)
    {
        var vm = _getViewModel();
        if (vm is null)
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

        if (e.Key == Key.F2)
        {
            if (vm.IsManualSearchMode)
            {
                FocusSearchBox();
            }

            e.Handled = true;
            return;
        }

        if (vm.IsBarcodeScannerMode)
        {
            _keyboard.HandleScannerModeKeyDown(
                e,
                vm.CanAdjustLastScanned,
                vm.IncrementLastScanned,
                vm.DecrementLastScanned,
                vm.SubmitScannedBarcode);
            return;
        }

        var isEditingTextBox = FindAncestorTextBox(_attachedTopLevel?.FocusManager?.GetFocusedElement() as Visual) is not null;
        _keyboard.TryHandleManualPlusMinusKeyDown(
            e,
            canTriggerShortcut: string.IsNullOrEmpty(vm.SearchText) && !isEditingTextBox,
            vm.CanAdjustLastScanned,
            vm.IncrementLastScanned,
            vm.DecrementLastScanned);
    }

    private void OnTopLevelTextInput(object? sender, TextInputEventArgs e)
    {
        var vm = _getViewModel();
        if (vm is null || vm.HasOpenModal)
        {
            return;
        }

        _keyboard.HandleTextInput(e, vm.IsBarcodeScannerMode);
    }

    private static TextBox? FindAncestorTextBox(Visual? visual)
        => visual is TextBox tb
            ? tb
            : visual?.FindAncestorOfType<TextBox>();
}
