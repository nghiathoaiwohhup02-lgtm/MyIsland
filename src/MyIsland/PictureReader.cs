using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MyIsland;

public sealed class UnreadablePictureException(string reason, Exception? inner) : Exception(reason, inner);

/// <summary>Đọc ảnh người dùng chọn, chịu được nhiều loại file và cả file có thông tin màu bị lỗi.</summary>
public static class PictureReader
{
    public static BitmapSource Read(string path, int maxSize)
    {
        byte[] file = File.ReadAllBytes(path);
        Exception? last = null;
        // Ảnh có hồ sơ màu hỏng làm bộ đọc báo lỗi; bỏ qua phần màu đó thì vẫn đọc được.
        foreach (BitmapCreateOptions options in (BitmapCreateOptions[])[BitmapCreateOptions.None, BitmapCreateOptions.IgnoreColorProfile])
        {
            try
            {
                return Shrink(Decode(file, options), maxSize);
            }
            catch (Exception ex) when (IsDecodeError(ex))
            {
                last = ex;
            }
        }

        // Explorer có thể đọc được loại ảnh mà bộ đọc trên không biết.
        if (Native.GetThumbnail(path, maxSize) is BitmapSource thumbnail) return thumbnail;

        string? kind = ImageKind.Detect(file.AsSpan(0, Math.Min(file.Length, 16)));
        throw new UnreadablePictureException(kind switch
        {
            "WebP" or "HEIC" or "AVIF" => $"Ảnh này là {kind}, máy chưa có bộ đọc. Hãy lưu lại thành PNG hoặc JPG",
            null => "File này không phải ảnh, hoặc đã hỏng",
            _ => $"Ảnh {kind} này bị hỏng, không đọc được",
        }, last);
    }

    private static BitmapSource Decode(byte[] file, BitmapCreateOptions options)
    {
        var decoder = BitmapDecoder.Create(new MemoryStream(file), options, BitmapCacheOption.OnLoad);
        BitmapFrame frame = decoder.Frames.OrderByDescending(f => f.PixelWidth).First(); // File .ico chứa nhiều cỡ.
        // Ảnh chụp bằng điện thoại thường nằm ngang kèm ghi chú "xoay lại khi xem".
        int turn = Orientation(frame) switch { 3 => 180, 6 => 90, 8 => 270, _ => 0 };
        BitmapSource image = turn == 0 ? frame : new TransformedBitmap(frame, new RotateTransform(turn));
        var plain = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        var pixels = new byte[plain.PixelWidth * 4 * plain.PixelHeight];
        plain.CopyPixels(pixels, plain.PixelWidth * 4, 0); // Đọc hết ngay tại đây, để lỗi không xuất hiện muộn lúc vẽ.
        BitmapSource result = BitmapSource.Create(plain.PixelWidth, plain.PixelHeight, 96, 96, PixelFormats.Bgra32, null,
            pixels, plain.PixelWidth * 4);
        result.Freeze();
        return result;
    }

    private static int Orientation(BitmapFrame frame)
    {
        try
        {
            return frame.Metadata is BitmapMetadata metadata && metadata.GetQuery("System.Photo.Orientation") is ushort value ? value : 1;
        }
        catch (Exception ex) when (IsDecodeError(ex))
        {
            return 1; // Loại ảnh này không có thông tin xoay.
        }
    }

    private static BitmapSource Shrink(BitmapSource image, int maxSize)
    {
        double scale = (double)maxSize / Math.Max(image.PixelWidth, image.PixelHeight);
        if (scale >= 1) return image;
        int width = Math.Max(1, (int)Math.Round(image.PixelWidth * scale)), height = Math.Max(1, (int)Math.Round(image.PixelHeight * scale));
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (DrawingContext dc = visual.RenderOpen()) dc.DrawImage(image, new System.Windows.Rect(0, 0, width, height));
        var smaller = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        smaller.Render(visual);
        smaller.Freeze();
        return smaller;
    }

    private static bool IsDecodeError(Exception ex) => ex is NotSupportedException or FileFormatException or IOException
        or ArgumentException or OverflowException or InvalidOperationException or COMException;
}
