using DinaryPOS.Application.Abstractions.Storage;
using SkiaSharp;

namespace DinaryPOS.Infrastructure.Printing;

/// <summary>
/// Converts a business logo image into a monochrome ESC/POS GS v 0 raster bit image command.
/// </summary>
internal static class EscPosRasterLogoEncoder
{
    public static byte[] Encode(string? absolutePath, TicketPaperWidth paperWidth)
    {
        if (string.IsNullOrWhiteSpace(absolutePath) || !File.Exists(absolutePath))
        {
            return [];
        }

        try
        {
            using var original = SKBitmap.Decode(absolutePath);
            if (original is null || original.Width <= 0 || original.Height <= 0)
            {
                return [];
            }

            var maxWidthPx = paperWidth == TicketPaperWidth.Width58Mm ? 240 : 360;
            const int maxHeightPx = 140;

            var scale = Math.Min(
                1.0,
                Math.Min((double)maxWidthPx / original.Width, (double)maxHeightPx / original.Height));

            var targetWidth = Math.Max(8, (int)Math.Round(original.Width * scale));
            var targetHeight = Math.Max(1, (int)Math.Round(original.Height * scale));

            using var resized = new SKBitmap(targetWidth, targetHeight, SKColorType.Rgba8888, SKAlphaType.Premul);
            using (var canvas = new SKCanvas(resized))
            {
                canvas.Clear(SKColors.White);
                var destRect = new SKRect(0, 0, targetWidth, targetHeight);
                using var paint = new SKPaint
                {
                    IsAntialias = true,
                };
                canvas.DrawBitmap(original, destRect, paint);
            }

            var widthBytes = (targetWidth + 7) / 8;
            var payload = new byte[8 + (widthBytes * targetHeight)];
            // GS v 0 m xL xH yL yH
            payload[0] = 0x1D;
            payload[1] = 0x76;
            payload[2] = 0x30;
            payload[3] = 0x00; // Normal mode
            payload[4] = (byte)(widthBytes & 0xFF);
            payload[5] = (byte)((widthBytes >> 8) & 0xFF);
            payload[6] = (byte)(targetHeight & 0xFF);
            payload[7] = (byte)((targetHeight >> 8) & 0xFF);

            var dataOffset = 8;
            for (var y = 0; y < targetHeight; y++)
            {
                for (var xByte = 0; xByte < widthBytes; xByte++)
                {
                    byte b = 0;
                    for (var bit = 0; bit < 8; bit++)
                    {
                        var x = (xByte * 8) + bit;
                        if (x >= targetWidth)
                        {
                            continue;
                        }

                        var pixel = resized.GetPixel(x, y);
                        var luminance = (0.299 * pixel.Red) + (0.587 * pixel.Green) + (0.114 * pixel.Blue);
                        if (luminance < 160)
                        {
                            b |= (byte)(0x80 >> bit);
                        }
                    }

                    payload[dataOffset++] = b;
                }
            }

            return payload;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException)
        {
            return [];
        }
    }
}
