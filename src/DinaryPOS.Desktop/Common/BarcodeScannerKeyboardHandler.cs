using Avalonia.Input;
using DinaryPOS.Desktop.Features.Pos;

namespace DinaryPOS.Desktop.Common;

/// <summary>
/// Shared HID barcode scanner burst capture and +/- last-item shortcut handling for views.
/// </summary>
public sealed class BarcodeScannerKeyboardHandler
{
    private readonly BarcodeScannerInputBuffer _buffer = new();
    private bool _suppressNextPlusMinusTextInput;

    public void Reset()
    {
        _buffer.Reset();
        _suppressNextPlusMinusTextInput = false;
    }

    public void HandleScannerModeKeyDown(
        KeyEventArgs e,
        bool canAdjustLastItem,
        Action onIncrementLast,
        Action onDecrementLast,
        Action<string> onBarcodeScanned)
    {
        if ((e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta)) != 0 ||
            IsPureModifierKey(e.Key))
        {
            return;
        }

        var nowMs = Environment.TickCount64;

        if (e.Key is Key.Enter or Key.Tab)
        {
            if (_buffer.TryCompleteScan(nowMs, out var scannedCode))
            {
                e.Handled = true;
                onBarcodeScanned(scannedCode);
            }

            return;
        }

        if (!_buffer.IsActiveBurst(nowMs) && canAdjustLastItem)
        {
            if (IsPlusKey(e))
            {
                _buffer.Reset();
                onIncrementLast();
                e.Handled = true;
                return;
            }

            if (IsMinusKey(e))
            {
                _buffer.Reset();
                onDecrementLast();
                e.Handled = true;
                return;
            }
        }

        var symbol = ResolvePrintableSymbol(e);
        if (symbol is not null)
        {
            _buffer.RecordCharacter(symbol, nowMs);
            e.Handled = true;
        }
    }

    public bool TryHandleManualPlusMinusKeyDown(
        KeyEventArgs e,
        bool canTriggerShortcut,
        bool canAdjustLastItem,
        Action onIncrementLast,
        Action onDecrementLast)
    {
        if (!canTriggerShortcut ||
            !canAdjustLastItem ||
            (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta)) != 0)
        {
            return false;
        }

        if (IsPlusKey(e))
        {
            onIncrementLast();
            _suppressNextPlusMinusTextInput = true;
            e.Handled = true;
            return true;
        }

        if (IsMinusKey(e))
        {
            onDecrementLast();
            _suppressNextPlusMinusTextInput = true;
            e.Handled = true;
            return true;
        }

        return false;
    }

    public void HandleTextInput(TextInputEventArgs e, bool isBarcodeScannerMode)
    {
        if (isBarcodeScannerMode)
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

    public static bool IsPlusKey(KeyEventArgs e)
        => e.Key == Key.Add || string.Equals(e.KeySymbol, "+", StringComparison.Ordinal);

    public static bool IsMinusKey(KeyEventArgs e)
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
