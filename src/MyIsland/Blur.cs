namespace MyIsland;

/// <summary>Làm mờ ảnh BGRA nhỏ. Tách riêng khỏi WPF để kiểm tra tự động được.</summary>
public static class Blur
{
    /// <summary>Ba lượt trung bình theo hàng và cột cho kết quả gần giống Gaussian.</summary>
    public static void Apply(byte[] pixels, int width, int height, int radius)
    {
        byte[] other = new byte[pixels.Length];
        for (int pass = 0; pass < 3; pass++)
        {
            BlurLines(pixels, other, width, height, 4, width * 4, radius);
            BlurLines(other, pixels, height, width, width * 4, 4, radius);
        }
    }

    /// <summary>Tăng độ rực màu, vì làm mờ khiến màu bị xỉn.</summary>
    public static void Saturate(byte[] pixels, double amount)
    {
        for (int i = 0; i < pixels.Length; i += 4)
        {
            double gray = pixels[i] * 0.114 + pixels[i + 1] * 0.587 + pixels[i + 2] * 0.299;
            for (int c = 0; c < 3; c++)
                pixels[i + c] = (byte)Math.Clamp(gray + (pixels[i + c] - gray) * amount, 0, 255);
            pixels[i + 3] = 255;
        }
    }

    /// <summary>Độ sáng trung bình, 0 (đen) tới 1 (trắng).</summary>
    public static double Brightness(byte[] pixels)
    {
        double sum = 0;
        for (int i = 0; i < pixels.Length; i += 4) sum += pixels[i] * 0.114 + pixels[i + 1] * 0.587 + pixels[i + 2] * 0.299;
        return sum / (pixels.Length / 4) / 255;
    }

    private static void BlurLines(byte[] source, byte[] target, int length, int lines, int step, int lineStep, int radius)
    {
        int window = radius * 2 + 1;
        for (int line = 0; line < lines; line++)
        {
            int start = line * lineStep;
            for (int c = 0; c < 4; c++)
            {
                int sum = 0;
                for (int k = -radius; k <= radius; k++) sum += source[start + Math.Clamp(k, 0, length - 1) * step + c];
                for (int i = 0; i < length; i++)
                {
                    target[start + i * step + c] = (byte)(sum / window);
                    sum += source[start + Math.Min(i + radius + 1, length - 1) * step + c]
                         - source[start + Math.Max(i - radius, 0) * step + c];
                }
            }
        }
    }
}
