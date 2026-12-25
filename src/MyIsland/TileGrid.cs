namespace MyIsland;

/// <summary>Chia ô icon theo điểm ảnh nguyên. Tách khỏi WPF để kiểm tra tự động được.</summary>
public static class TileGrid
{
    /// <summary>Ô bo góc trong một icon rộng <paramref name="pixels"/>: lề và cạnh, đều là số nguyên.</summary>
    public static (int Start, int Size) TileOf(int pixels)
    {
        int margin = (int)Math.Round(pixels * 0.075);
        return (margin, pixels - margin * 2);
    }

    /// <summary>Lưới 3 x 3 của nút Start: cạnh ô con, khoảng cách và lề đều là số nguyên.</summary>
    public static (int Cell, int Gap, int Start) LauncherOf(int tile)
    {
        int gap = Math.Max(1, (int)Math.Round(tile * 0.075));
        int cell = Math.Max(2, (int)Math.Round(tile * 0.2));
        if ((tile - cell * 3 - gap * 2) % 2 != 0) cell++; // Để hai bên lề bằng nhau.
        return (cell, gap, (tile - cell * 3 - gap * 2) / 2);
    }

    /// <summary>Hình của app đặt giữa ô, chiếm 72%, giữ tỉ lệ và nằm trọn trên điểm ảnh.</summary>
    public static (int X, int Y, int Width, int Height) ContentOf(int tile, int width, int height)
    {
        double scale = tile * 0.72 / Math.Max(width, height);
        int w = SameParity(width * scale, tile), h = SameParity(height * scale, tile);
        return ((tile - w) / 2, (tile - h) / 2, w, h);
    }

    // Cùng chẵn hoặc cùng lẻ với ô thì mới canh giữa được mà không lệch nửa điểm.
    private static int SameParity(double size, int tile)
    {
        int rounded = (int)Math.Round(size);
        if ((tile - rounded) % 2 != 0) rounded += size > rounded ? 1 : -1;
        return Math.Max(1, rounded);
    }
}
