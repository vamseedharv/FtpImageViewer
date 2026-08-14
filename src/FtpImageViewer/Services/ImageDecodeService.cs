using System.IO;
using System.Windows.Media.Imaging;
using SkiaSharp;

namespace FtpImageViewer.Services;

/// <summary>
/// Decodes image bytes via SkiaSharp (broad format support: JPEG, PNG, GIF, BMP, WEBP, ICO, etc.),
/// corrects for EXIF orientation (phone photos are frequently stored with landscape pixel
/// dimensions plus a rotation tag rather than pre-rotated pixels), and re-encodes to PNG so
/// WPF's native BitmapImage can display formats it can't decode itself.
/// </summary>
public static class ImageDecodeService
{
    public static BitmapImage Decode(byte[] data) => Decode(data, maxDimension: null);

    /// <summary>Decodes and downscales to at most <paramref name="maxDimension"/> px on the long side —
    /// used for thumbnail grids/filmstrips so full-resolution photos aren't decoded at full size
    /// just to be shrunk by the UI afterward.</summary>
    public static BitmapImage DecodeThumbnail(byte[] data, int maxDimension = 220) => Decode(data, maxDimension);

    private static BitmapImage Decode(byte[] data, int? maxDimension)
    {
        using var codec = SKCodec.Create(new MemoryStream(data))
            ?? throw new InvalidOperationException("Unable to decode image data — unsupported or corrupt file.");
        using var decoded = SKBitmap.Decode(codec)
            ?? throw new InvalidOperationException("Unable to decode image data — unsupported or corrupt file.");

        using var oriented = ApplyExifOrientation(decoded, codec.EncodedOrigin);
        using var final = maxDimension is int max ? Downscale(oriented, max) : null;
        var toEncode = final ?? oriented;

        using var image = SKImage.FromBitmap(toEncode);
        using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = new MemoryStream();
        encoded.SaveTo(stream);
        stream.Position = 0;

        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    private static SKBitmap? Downscale(SKBitmap source, int maxDimension)
    {
        var longSide = Math.Max(source.Width, source.Height);
        if (longSide <= maxDimension)
        {
            return null;
        }

        var scale = (double)maxDimension / longSide;
        var info = new SKImageInfo(Math.Max(1, (int)(source.Width * scale)), Math.Max(1, (int)(source.Height * scale)));
        return source.Resize(info, new SKSamplingOptions(SKFilterMode.Linear));
    }

    /// <summary>
    /// Rotates/flips decoded pixels to match the EXIF orientation tag. Covers the orientations
    /// that occur in practice (upright, 180°, 90° CW, 90° CCW, and simple mirrors); the two
    /// "mirror + rotate" values (5/7) are effectively never produced by real cameras/phones and
    /// are left unrotated rather than risking an incorrect transform.
    /// </summary>
    private static SKBitmap ApplyExifOrientation(SKBitmap source, SKEncodedOrigin origin)
    {
        if (origin is SKEncodedOrigin.Default or SKEncodedOrigin.TopLeft or SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightBottom)
        {
            return CopyOf(source);
        }

        var sw = source.Width;
        var sh = source.Height;
        var swapDimensions = origin is SKEncodedOrigin.RightTop or SKEncodedOrigin.LeftBottom;
        var destWidth = swapDimensions ? sh : sw;
        var destHeight = swapDimensions ? sw : sh;

        var destination = new SKBitmap(destWidth, destHeight, source.ColorType, source.AlphaType);
        using (var canvas = new SKCanvas(destination))
        {
            switch (origin)
            {
                case SKEncodedOrigin.TopRight: // mirrored horizontally
                    canvas.Translate(sw, 0);
                    canvas.Scale(-1, 1);
                    break;
                case SKEncodedOrigin.BottomRight: // rotated 180
                    canvas.Translate(sw, sh);
                    canvas.RotateDegrees(180);
                    break;
                case SKEncodedOrigin.BottomLeft: // mirrored vertically
                    canvas.Translate(0, sh);
                    canvas.Scale(1, -1);
                    break;
                case SKEncodedOrigin.RightTop: // rotated 90 CW (common: portrait phone photo)
                    canvas.Translate(destWidth, 0);
                    canvas.RotateDegrees(90);
                    break;
                case SKEncodedOrigin.LeftBottom: // rotated 90 CCW (common: portrait phone photo)
                    canvas.Translate(0, destHeight);
                    canvas.RotateDegrees(270);
                    break;
            }

            canvas.DrawBitmap(source, 0, 0, new SKSamplingOptions(SKFilterMode.Linear), paint: null);
        }

        return destination;
    }

    private static SKBitmap CopyOf(SKBitmap source)
    {
        var copy = new SKBitmap(source.Width, source.Height, source.ColorType, source.AlphaType);
        using var canvas = new SKCanvas(copy);
        canvas.DrawBitmap(source, 0, 0, new SKSamplingOptions(SKFilterMode.Linear), paint: null);
        return copy;
    }
}
