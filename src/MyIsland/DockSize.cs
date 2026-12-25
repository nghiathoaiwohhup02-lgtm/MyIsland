namespace MyIsland;

/// <summary>Cỡ dock trên từng màn hình.</summary>
public static class DockSize
{
    public const double Step = 1.12;

    private const double ReferenceWidth = 1920; // Màn hình Full HD ở Scale 100%.
    private const double AtReference = 0.86;    // Icon 43 px trên màn hình đó.
    private const double Gentle = 0.2;

    /// <summary>
    /// Tính theo bề rộng sau khi áp Scale: màn hình 2560 điểm ảnh ở Scale 200% rộng bằng 1280. Dock chỉ nhỏ lại nhẹ trên màn
    /// hình như vậy; thu đúng theo bề rộng thì icon quá bé để bấm. So cạnh dài, để màn hình dựng dọc vẫn đúng.
    /// </summary>
    public static double For(int pixelWidth, int pixelHeight, double scale) =>
        Math.Clamp(Math.Pow(Math.Max(pixelWidth, pixelHeight) / scale / ReferenceWidth, Gentle), 0.8, 1.2) * AtReference;

    /// <summary>Kết hợp cỡ theo màn hình với mức người dùng tự chỉnh.</summary>
    public static double Combine(double size, double chosen) => Math.Clamp(size * chosen, 0.42, 1.8);
}
