using DinaryPOS.Desktop.Features.Pos;
using Xunit;

namespace DinaryPOS.Desktop.Tests;

public sealed class BarcodeScannerInputBufferTests
{
    [Fact]
    public void TryCompleteScan_FastBurstFollowedByEnter_ReturnsBarcodeIncludingSymbols()
    {
        var buffer = new BarcodeScannerInputBuffer();
        var t = 1000L;
        const string expected = "7501-ABC";

        foreach (var ch in expected)
        {
            buffer.RecordCharacter(ch.ToString(), t);
            t += 15;
        }

        Assert.True(buffer.IsActiveBurst(t));
        Assert.True(buffer.TryCompleteScan(t, out var barcode));
        Assert.Equal(expected, barcode);
        Assert.False(buffer.IsActiveBurst(t));
    }

    [Fact]
    public void TryCompleteScan_SlowManualTyping_RejectsAndClearsBuffer()
    {
        var buffer = new BarcodeScannerInputBuffer();
        buffer.RecordCharacter("7", 1000);
        buffer.RecordCharacter("5", 1150);
        buffer.RecordCharacter("0", 1300);

        Assert.False(buffer.IsActiveBurst(1410));
        Assert.False(buffer.TryCompleteScan(1320, out var barcode));
        Assert.Equal(string.Empty, barcode);
    }

    [Fact]
    public void RecordCharacter_SlowKeyFollowedByFastBurst_DiscardsSlowPrefix()
    {
        var buffer = new BarcodeScannerInputBuffer();
        buffer.RecordCharacter("x", 1000);

        var t = 1500L;
        foreach (var ch in "75010001")
        {
            buffer.RecordCharacter(ch.ToString(), t);
            t += 12;
        }

        Assert.True(buffer.TryCompleteScan(t, out var barcode));
        Assert.Equal("75010001", barcode);
    }

    [Fact]
    public void TryCompleteScan_SingleCharacter_ReturnsFalse()
    {
        var buffer = new BarcodeScannerInputBuffer();
        buffer.RecordCharacter("7", 1000);

        Assert.False(buffer.TryCompleteScan(1010, out var barcode));
        Assert.Equal(string.Empty, barcode);
    }
}
