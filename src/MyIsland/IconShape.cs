namespace MyIsland;

/// <summary>Phần có hình của một icon, bỏ lề trong suốt.</summary>
public readonly record struct IconShape(int Left, int Top, int Width, int Height, double Coverage)
{
    public bool IsEmpty => Width == 0;

    /// <summary>Icon gần như lấp đầy một ô vuông (kể cả khi góc đã bo).</summary>
    public bool FillsSquare => Coverage > 0.93 && Math.Abs(Width - Height) <= Math.Max(Width, Height) * 0.05;

    public static IconShape Measure(byte[] bgra, int width, int height)
    {
        int left = width, top = height, right = -1, bottom = -1, solid = 0;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (bgra[(y * width + x) * 4 + 3] < 40) continue;
                solid++;
                left = Math.Min(left, x);
                right = Math.Max(right, x);
                top = Math.Min(top, y);
                bottom = Math.Max(bottom, y);
            }
        }
        if (right < 0) return default;
        int w = right - left + 1, h = bottom - top + 1;
        return new IconShape(left, top, w, h, (double)solid / (w * h));
    }
}
