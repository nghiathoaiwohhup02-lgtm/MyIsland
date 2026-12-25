namespace MyIsland;

/// <summary>Cỡ dock trên từng màn hình.</summary>
public static class DockSize
{
    public const double Step = 1.12;

    private const double ReferenceWidth = 1920; // Màn hình Full HD ở Scale 100%.
    private const double AtReference = 0.86;    // Icon 43 px trên màn hình đó.

    /// <summary>
    /// Dock chiếm cùng một phần của mọi màn hình. Tính theo cỡ sau khi áp Scale: màn hình 2560 điểm ảnh ở Scale 200%
    /// chỉ rộng bằng 1280, nên dock phải nhỏ hơn trên màn hình 1920 ở 100%. So cạnh dài, để màn hình dựng dọc vẫn đúng.
    /// </summary>
    public static double For(int pixelWidth, int pixelHeight, double scale) =>
        Math.Clamp(Math.Max(pixelWidth, pixelHeight) / scale / ReferenceWidth, 0.6, 1.15) * AtReference;

    /// <summary>Kết hợp cỡ theo màn hình với mức người dùng tự chỉnh.</summary>
    public static double Combine(double size, double chosen) => Math.Clamp(size * chosen, 0.42, 1.8);
}
