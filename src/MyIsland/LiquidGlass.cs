namespace MyIsland;

/// <summary>
/// Mô phỏng một tấm kính dày bo góc: giữa gần như trong suốt, càng sát mép thì hình phía sau càng bị bẻ cong,
/// ba màu lệch nhau rất nhẹ. Tính trên ảnh đã thu nhỏ nên rất nhẹ, và tách khỏi WPF để kiểm tra tự động được.
/// </summary>
public static class LiquidGlass
{
    /// <param name="source">Ảnh BGRA phía sau, rộng hơn tấm kính <paramref name="margin"/> điểm mỗi bên.</param>
    /// <param name="band">Bề dày mép kính có bẻ cong.</param>
    /// <param name="strength">Độ lệch lớn nhất, ngay tại mép. Không lớn hơn <paramref name="margin"/>.</param>
    /// <returns>Ảnh BGRA cỡ <paramref name="width"/> x <paramref name="height"/>.</returns>
    public static byte[] Refract(byte[] source, int margin, int width, int height, double radius, double band, double strength)
    {
        byte[] result = new byte[width * height * 4];
        int sourceWidth = width + margin * 2, sourceHeight = height + margin * 2;
        radius = Math.Min(radius, Math.Min(width, height) / 2.0);
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                var (depth, nx, ny) = Edge(x + 0.5, y + 0.5, width, height, radius);
                double bend = depth >= band ? 0 : strength * Math.Pow(1 - Math.Max(depth, 0) / band, 2);
                int target = (y * width + x) * 4;
                for (int c = 0; c < 3; c++)
                {
                    // Xanh dương bẻ nhiều hơn đỏ một chút, như ánh sáng qua kính thật.
                    double shift = bend * (1.08 - c * 0.08);
                    result[target + c] = Sample(source, sourceWidth, sourceHeight, x + margin + nx * shift, y + margin + ny * shift, c);
                }
                result[target + 3] = 255;
            }
        }
        return result;
    }

    /// <summary>
    /// Phần ảnh nằm ngoài vùng có thật (ngoài màn hình) được lấp bằng điểm có thật gần nhất, để mép kính không bị ám đen.
    /// </summary>
    public static void FillOutside(byte[] pixels, int width, int height, int left, int top, int right, int bottom)
    {
        if (left <= 0 && top <= 0 && right >= width && bottom >= height) return;
        if (left >= right || top >= bottom) return;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int fromX = Math.Clamp(x, left, right - 1), fromY = Math.Clamp(y, top, bottom - 1);
                if (fromX != x || fromY != y)
                    Array.Copy(pixels, (fromY * width + fromX) * 4, pixels, (y * width + x) * 4, 4);
            }
        }
    }

    /// <summary>Khoảng cách tới mép gần nhất của hình chữ nhật bo góc, và hướng đi ra mép đó.</summary>
    private static (double Depth, double X, double Y) Edge(double x, double y, int width, int height, double radius)
    {
        double left = x, right = width - x, top = y, bottom = height - y;
        double cornerX = left < radius ? x - radius : right < radius ? x - (width - radius) : 0;
        double cornerY = top < radius ? y - radius : bottom < radius ? y - (height - radius) : 0;
        if (cornerX != 0 && cornerY != 0)
        {
            double distance = Math.Sqrt(cornerX * cornerX + cornerY * cornerY);
            return (radius - distance, cornerX / distance, cornerY / distance);
        }
        double nearest = Math.Min(Math.Min(left, right), Math.Min(top, bottom));
        if (nearest == top) return (top, 0, -1);
        if (nearest == bottom) return (bottom, 0, 1);
        return nearest == left ? (left, -1, 0) : (right, 1, 0);
    }

    private static byte Sample(byte[] pixels, int width, int height, double x, double y, int channel)
    {
        x = Math.Clamp(x, 0, width - 1);
        y = Math.Clamp(y, 0, height - 1);
        int x0 = (int)x, y0 = (int)y, x1 = Math.Min(x0 + 1, width - 1), y1 = Math.Min(y0 + 1, height - 1);
        double fx = x - x0, fy = y - y0;
        double top = pixels[(y0 * width + x0) * 4 + channel] * (1 - fx) + pixels[(y0 * width + x1) * 4 + channel] * fx;
        double low = pixels[(y1 * width + x0) * 4 + channel] * (1 - fx) + pixels[(y1 * width + x1) * 4 + channel] * fx;
        return (byte)(top * (1 - fy) + low * fy + 0.5);
    }
}
