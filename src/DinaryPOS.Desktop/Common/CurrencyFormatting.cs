using System.Globalization;

namespace DinaryPOS.Desktop.Common;

public static class CurrencyFormatting
{
    public static string FormatSignedCurrency(decimal value)
        => value < 0m
            ? $"-${Math.Abs(value).ToString("N2", CultureInfo.InvariantCulture)}"
            : $"${value.ToString("N2", CultureInfo.InvariantCulture)}";
}
