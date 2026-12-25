namespace MyIsland;

/// <summary>Cỡ dock trên từng màn hình.</summary>
public static class DockSize
{
    public const double Step = 1.12;

    /// <summary>
    /// Màn hình phụ nhỏ hơn màn hình chính bao nhiêu thì dock nhỏ lại bấy nhiêu. So cạnh dài, để màn hình dựng dọc vẫn đúng.
    /// </summary>
    public static double RatioTo(int width, int height, int primaryWidth, int primaryHeight) =>
        Math.Clamp((double)Math.Max(width, height) / Math.Max(primaryWidth, primaryHeight), 0.6, 1.3);

    /// <summary>Kết hợp tỉ lệ màn hình với mức người dùng tự chỉnh.</summary>
    public static double Combine(double ratio, double chosen) => Math.Clamp(ratio * chosen, 0.5, 1.8);
}
