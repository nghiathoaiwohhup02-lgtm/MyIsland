namespace MyIsland;

/// <summary>
/// Đổi cỡ ảnh BGRA (màu đã nhân độ trong suốt) bằng bộ lọc Lanczos. Mọi điểm ảnh gốc đều được tính vào kết quả, nên thu nhỏ
/// mạnh cũng không bị răng cưa; bộ đổi cỡ của WPF bỏ qua bớt điểm ảnh khi thu nhỏ nhiều lần.
/// </summary>
public static class Resampler
{
    private const double Lobes = 2;

    public static byte[] Resize(byte[] source, int width, int height, int newWidth, int newHeight)
    {
        var (columnStart, columnWeights) = Weights(width, newWidth);
        var (rowStart, rowWeights) = Weights(height, newHeight);

        // Lượt một: theo chiều ngang.
        var middle = new float[newWidth * height * 4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < newWidth; x++)
            {
                float b = 0, g = 0, r = 0, a = 0;
                float[] weights = columnWeights[x];
                int from = (y * width + columnStart[x]) * 4;
                foreach (float weight in weights)
                {
                    b += source[from] * weight;
                    g += source[from + 1] * weight;
                    r += source[from + 2] * weight;
                    a += source[from + 3] * weight;
                    from += 4;
                }
                int to = (y * newWidth + x) * 4;
                (middle[to], middle[to + 1], middle[to + 2], middle[to + 3]) = (b, g, r, a);
            }
        }

        // Lượt hai: theo chiều dọc.
        var result = new byte[newWidth * newHeight * 4];
        for (int y = 0; y < newHeight; y++)
        {
            float[] weights = rowWeights[y];
            for (int x = 0; x < newWidth; x++)
            {
                float b = 0, g = 0, r = 0, a = 0;
                int from = (rowStart[y] * newWidth + x) * 4;
                foreach (float weight in weights)
                {
                    b += middle[from] * weight;
                    g += middle[from + 1] * weight;
                    r += middle[from + 2] * weight;
                    a += middle[from + 3] * weight;
                    from += newWidth * 4;
                }
                int to = (y * newWidth + x) * 4;
                byte alpha = ToByte(a, 255);
                result[to] = ToByte(b, alpha); // Màu đã nhân độ trong suốt thì không được lớn hơn độ trong suốt.
                result[to + 1] = ToByte(g, alpha);
                result[to + 2] = ToByte(r, alpha);
                result[to + 3] = alpha;
            }
        }
        return result;
    }

    /// <summary>Nhân màu với độ trong suốt, sửa thẳng trên mảng.</summary>
    public static void Premultiply(byte[] pixels)
    {
        for (int i = 0; i < pixels.Length; i += 4)
        {
            int alpha = pixels[i + 3];
            if (alpha == 255) continue;
            for (int c = 0; c < 3; c++) pixels[i + c] = (byte)((pixels[i + c] * alpha + 127) / 255);
        }
    }

    // Mỗi điểm đích lấy từ một dải điểm nguồn liền nhau, trọng số cộng lại bằng 1.
    private static (int[] Start, float[][] Weights) Weights(int size, int newSize)
    {
        double ratio = (double)size / newSize, stretch = Math.Max(1, ratio), reach = Lobes * stretch;
        var start = new int[newSize];
        var weights = new float[newSize][];
        for (int i = 0; i < newSize; i++)
        {
            double center = (i + 0.5) * ratio;
            int first = Math.Max(0, (int)Math.Floor(center - reach)), last = Math.Min(size - 1, (int)Math.Ceiling(center + reach) - 1);
            var row = new double[last - first + 1];
            for (int k = first; k <= last; k++) row[k - first] = Lanczos((k + 0.5 - center) / stretch);
            double sum = row.Sum();
            start[i] = first;
            weights[i] = [.. row.Select(w => (float)(w / sum))];
        }
        return (start, weights);
    }

    private static double Lanczos(double x)
    {
        if (Math.Abs(x) < 1e-9) return 1;
        if (Math.Abs(x) >= Lobes) return 0;
        double p = Math.PI * x;
        return Lobes * Math.Sin(p) * Math.Sin(p / Lobes) / (p * p);
    }

    private static byte ToByte(float value, byte max) => (byte)Math.Clamp(value + 0.5f, 0, max);
}
