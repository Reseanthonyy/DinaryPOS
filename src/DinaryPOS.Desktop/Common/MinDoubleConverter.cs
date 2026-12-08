using System.Globalization;
using Avalonia.Data.Converters;

namespace DinaryPOS.Desktop.Common;

/// <summary>
/// Clamps a viewport width to at least a configured minimum pixel width so DockPanels inside
/// horizontal ScrollViewers do not auto-expand past the viewport because of '*' columns or long text.
/// </summary>
public sealed class MinDoubleConverter : IValueConverter
{
    public static MinDoubleConverter Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var minWidth = 0d;
        if (parameter is string s &&
            double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
        {
            minWidth = parsed;
        }
        else if (parameter is double d)
        {
            minWidth = d;
        }

        if (value is double width && !double.IsNaN(width) && !double.IsInfinity(width))
        {
            return Math.Max(minWidth, width);
        }

        return minWidth;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
