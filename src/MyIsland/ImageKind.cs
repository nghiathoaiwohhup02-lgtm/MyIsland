namespace MyIsland;

/// <summary>Nhận loại ảnh theo nội dung, vì đuôi file có thể sai (ảnh WebP hay được lưu với tên .jpg).</summary>
public static class ImageKind
{
    /// <returns>Tên loại ảnh, hoặc null khi không phải ảnh.</returns>
    public static string? Detect(ReadOnlySpan<byte> start)
    {
        if (start.StartsWith<byte>([0x89, (byte)'P', (byte)'N', (byte)'G'])) return "PNG";
        if (start.StartsWith<byte>([0xFF, 0xD8, 0xFF])) return "JPEG";
        if (start.StartsWith("GIF8"u8)) return "GIF";
        if (start.StartsWith("BM"u8)) return "BMP";
        if (start.StartsWith<byte>([0, 0, 1, 0])) return "ICO";
        if (start.Length < 12) return null;
        if (start.StartsWith("RIFF"u8) && start[8..].StartsWith("WEBP"u8)) return "WebP";
        if (!start[4..].StartsWith("ftyp"u8)) return null;
        return start[8..].StartsWith("avif"u8) ? "AVIF" : "HEIC";
    }
}
