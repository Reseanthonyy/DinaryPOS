using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;

namespace DinaryPOS.Desktop.Common;

public sealed class FilePathToBitmapConverter : IValueConverter
{
    private const int MaxCachedThumbnails = 256;
    private static readonly Lock CacheLock = new();
    private static readonly Dictionary<string, LinkedListNode<(string Path, Bitmap Image)>> CacheMap =
        new(StringComparer.OrdinalIgnoreCase);
    private static readonly LinkedList<(string Path, Bitmap Image)> CacheLru = new();

    public static readonly FilePathToBitmapConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string path || string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        lock (CacheLock)
        {
            if (CacheMap.TryGetValue(path, out var existingNode))
            {
                CacheLru.Remove(existingNode);
                CacheLru.AddFirst(existingNode);
                return existingNode.Value.Image;
            }
        }

        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            using var stream = File.OpenRead(path);
            var bitmap = Bitmap.DecodeToWidth(stream, 160);

            lock (CacheLock)
            {
                if (CacheMap.TryGetValue(path, out var raceNode))
                {
                    bitmap.Dispose();
                    return raceNode.Value.Image;
                }

                var node = new LinkedListNode<(string Path, Bitmap Image)>((path, bitmap));
                CacheLru.AddFirst(node);
                CacheMap[path] = node;

                while (CacheMap.Count > MaxCachedThumbnails && CacheLru.Last is { } oldest)
                {
                    CacheLru.RemoveLast();
                    CacheMap.Remove(oldest.Value.Path);
                }
            }

            return bitmap;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
