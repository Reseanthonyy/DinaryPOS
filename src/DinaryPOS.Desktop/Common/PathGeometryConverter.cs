using System.Collections.Concurrent;
using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace DinaryPOS.Desktop.Common;

public sealed class PathGeometryConverter : IValueConverter
{
    public static readonly PathGeometryConverter Instance = new();

    private static readonly ConcurrentDictionary<string, Geometry> Cache = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string pathData || string.IsNullOrWhiteSpace(pathData))
        {
            return null;
        }

        return Cache.GetOrAdd(pathData, static data => Geometry.Parse(data));
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
