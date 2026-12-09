using System.Text;

namespace DinaryPOS.Desktop.Features.Pos;

/// <summary>
/// Distinguishes fast HID barcode scanner bursts from slow manual keyboard typing.
/// </summary>
public sealed class BarcodeScannerInputBuffer
{
    public const int DefaultMaxInterKeyDelayMs = 100;
    public const int DefaultMaxEnterDelayMs = 150;
    public const int DefaultMinLength = 2;

    private readonly int _maxInterKeyDelayMs;
    private readonly int _maxEnterDelayMs;
    private readonly int _minLength;
    private readonly StringBuilder _buffer = new();
    private long _lastInputMs;

    public BarcodeScannerInputBuffer(
        int maxInterKeyDelayMs = DefaultMaxInterKeyDelayMs,
        int maxEnterDelayMs = DefaultMaxEnterDelayMs,
        int minLength = DefaultMinLength)
    {
        _maxInterKeyDelayMs = maxInterKeyDelayMs;
        _maxEnterDelayMs = maxEnterDelayMs;
        _minLength = minLength;
    }

    public void RecordCharacter(string? text, long timestampMs)
    {
        if (string.IsNullOrEmpty(text) || text.Any(char.IsControl))
        {
            return;
        }

        if (_buffer.Length > 0 && (timestampMs - _lastInputMs) > _maxInterKeyDelayMs)
        {
            _buffer.Clear();
        }

        _buffer.Append(text);
        _lastInputMs = timestampMs;
    }

    public bool IsActiveBurst(long timestampMs)
        => _buffer.Length > 0 && (timestampMs - _lastInputMs) <= _maxInterKeyDelayMs;

    public bool TryCompleteScan(long timestampMs, out string barcode)
    {
        var isValidBurst = _buffer.Length >= _minLength &&
                           (timestampMs - _lastInputMs) <= _maxEnterDelayMs;

        if (!isValidBurst)
        {
            Reset();
            barcode = string.Empty;
            return false;
        }

        var candidate = _buffer.ToString().Trim();
        Reset();

        if (string.IsNullOrEmpty(candidate) || candidate.Length < _minLength)
        {
            barcode = string.Empty;
            return false;
        }

        barcode = candidate;
        return true;
    }

    public void Reset()
    {
        _buffer.Clear();
        _lastInputMs = 0;
    }
}
