using System.Drawing;

namespace MyIsland.Tests;

public class WorkAreaTests
{
    private static readonly Rectangle Screen = new(0, 0, 1920, 1080);
    private static readonly Rectangle Bar = new(0, 1032, 1920, 48);
    private static readonly Rectangle Reserved = new(0, 0, 1920, 1032);

    [Fact]
    public void FreesAndReturnsTheTaskbarStrip()
    {
        Assert.Equal(Screen, WorkArea.Without(Screen, Reserved, Bar));
        Assert.Equal(Reserved, WorkArea.With(Screen, Screen, Bar));
    }

    [Fact]
    public void HandlesASideTaskbar()
    {
        var left = new Rectangle(0, 0, 60, 1080);
        Assert.Equal(Screen, WorkArea.Without(Screen, new Rectangle(60, 0, 1860, 1080), left));
    }

    [Fact]
    public void LeavesSpaceHeldByOthersAlone()
    {
        var alsoHeld = new Rectangle(0, 0, 1920, 1000);
        Assert.Equal(alsoHeld, WorkArea.Without(Screen, alsoHeld, Bar));
        Assert.Equal(alsoHeld, WorkArea.With(Screen, alsoHeld, Bar));
        Assert.Equal(Screen, WorkArea.With(Screen, Screen, new Rectangle(0, 1078, 1920, 48)));
    }

    [Fact]
    public void LimiterStopsAFightAndRecovers()
    {
        var limiter = new RateLimiter(2, 1000);
        Assert.Equal([true, true, false, true], new long[] { 0, 10, 20, 1500 }.Select(limiter.TryPass));
    }
}

public class MagnifierTests
{
    [Fact]
    public void GrowsTowardsThePointer()
    {
        Assert.Equal(1.6, Magnifier.Scale(100, 100, 130, 1.6), 3);
        Assert.InRange(Magnifier.Scale(150, 100, 130, 1.6), 1.1, 1.59);
        Assert.Equal(1, Magnifier.Scale(400, 100, 130, 1.6));
        Assert.Equal(1, Magnifier.Scale(100, null, 130, 1.6));
    }
}

public class IconShapeTests
{
    private static IconShape Measure(Func<int, int, bool> solid)
    {
        byte[] pixels = new byte[20 * 20 * 4];
        for (int y = 0; y < 20; y++)
            for (int x = 0; x < 20; x++)
                if (solid(x, y)) pixels[(y * 20 + x) * 4 + 3] = 255;
        return IconShape.Measure(pixels, 20, 20);
    }

    [Fact]
    public void TellsSquareIconsFromOthers()
    {
        IconShape square = Measure((x, y) => x is >= 2 and < 18 && y is >= 2 and < 18);
        Assert.True(square.FillsSquare);
        Assert.Equal((2, 2, 16, 16), (square.Left, square.Top, square.Width, square.Height));
        Assert.False(Measure((x, y) => (x - 9.5) * (x - 9.5) + (y - 9.5) * (y - 9.5) < 81).FillsSquare);
        Assert.False(Measure((x, y) => y is > 5 and < 12).FillsSquare);
        Assert.True(Measure((_, _) => false).IsEmpty);
    }
}

public class LiquidGlassTests
{
    private const int Margin = 6, Width = 40, Height = 20;

    // Dải sáng dọc: giá trị tăng dần theo chiều ngang.
    private static byte[] Ramp()
    {
        int w = Width + Margin * 2, h = Height + Margin * 2;
        byte[] pixels = new byte[w * h * 4];
        for (int i = 0; i < w * h; i++)
            for (int c = 0; c < 4; c++) pixels[i * 4 + c] = (byte)(i % w * 4);
        return pixels;
    }

    private static int Red(byte[] image, int x, int y) => image[(y * Width + x) * 4 + 2];

    [Fact]
    public void TheMiddleIsClearAndTheEdgeBends()
    {
        byte[] glass = LiquidGlass.Refract(Ramp(), Margin, Width, Height, radius: 6, band: 6, strength: 5);
        Assert.Equal(Width * Height * 4, glass.Length);
        Assert.Equal((20 + Margin) * 4, Red(glass, 20, 10));          // Giữa kính: đúng điểm phía sau.
        Assert.True(Red(glass, 0, 10) < Margin * 4 - 8);              // Mép trái: lấy hình từ ngoài mép.
        Assert.True(Red(glass, Width - 1, 10) > (Width - 1 + Margin) * 4 + 8);
    }

    [Fact]
    public void FillsWhatLiesOutsideTheScreen()
    {
        byte[] pixels = new byte[4 * 4 * 4];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = (byte)(i / 16 < 3 ? 80 : 0); // Hàng cuối nằm ngoài màn hình.
        LiquidGlass.FillOutside(pixels, 4, 4, 0, 0, 4, 3);
        Assert.All(pixels, p => Assert.Equal(80, p));
    }

    [Fact]
    public void AFlatBackgroundStaysFlat()
    {
        byte[] flat = Enumerable.Repeat((byte)90, (Width + Margin * 2) * (Height + Margin * 2) * 4).ToArray();
        byte[] glass = LiquidGlass.Refract(flat, Margin, Width, Height, 6, 6, 5);
        Assert.All(glass.Where((_, i) => i % 4 != 3), p => Assert.Equal(90, p));
    }
}

public class AppPathTests
{
    [Theory]
    [InlineData(@"C:\Users\a\Zalo\Zalo.exe", @"C:\Users\a\Zalo\Zalo-25.1.1\Zalo.exe", false, true)]
    [InlineData(@"C:\Users\a\Zalo\Zalo-24.9\Zalo.exe", @"C:\Users\a\Zalo\Zalo-25.1\Zalo.exe", true, true)]
    [InlineData(@"C:\Autodesk\Revit 2024\Revit.exe", @"C:\Autodesk\Revit 2025\Revit.exe", false, false)]
    [InlineData(@"C:\Autodesk\Revit 2024\Revit.exe", @"c:\autodesk\revit 2024\revit.exe", false, true)]
    [InlineData(@"C:\Tools\One\app.exe", @"C:\Tools\Two\app.exe", true, false)]
    [InlineData(@"C:\Zalo\Zalo.exe", @"C:\Zalo\Update.exe", true, false)]
    public void RecognisesTheSameApp(string pinned, string running, bool pinnedIsGone, bool same) =>
        Assert.Equal(same, AppPath.IsSameApp(pinned, running, () => pinnedIsGone));
}

public class DockSizeTests
{
    [Theory]
    [InlineData(1920, 1080, 1.0, 0.86)]
    [InlineData(2560, 1600, 2.0, 0.793)]  // Laptop 2560 x 1600 ở Scale 200%: icon khoảng 79 điểm ảnh.
    [InlineData(1080, 1920, 1.0, 0.86)]   // Dựng dọc.
    [InlineData(1024, 768, 1.0, 0.758)]
    [InlineData(3840, 2160, 1.0, 0.988)]
    public void FollowsTheScreen(int width, int height, double scale, double size) =>
        Assert.Equal(size, DockSize.For(width, height, scale), 3);
}

public class TileGridTests
{
    [Fact]
    public void EverythingIsCenteredOnWholePixelsAtEverySize()
    {
        for (int pixels = 20; pixels <= 200; pixels++)
        {
            var (start, tile) = TileGrid.TileOf(pixels);
            Assert.Equal(pixels, start * 2 + tile);

            var (cell, gap, inset) = TileGrid.LauncherOf(tile);
            Assert.Equal(tile, inset * 2 + cell * 3 + gap * 2);

            var (x, y, width, height) = TileGrid.ContentOf(tile, 256, 200);
            Assert.Equal((tile, tile), (x * 2 + width, y * 2 + height));
            Assert.InRange(width / (double)tile, 0.65, 0.79);
        }
    }
}

public class ImageKindTests
{
    [Theory]
    [InlineData("89504E470D0A1A0A0000000D", "PNG")]
    [InlineData("FFD8FFE000104A4649460001", "JPEG")]
    [InlineData("524946462400000057454250", "WebP")]
    [InlineData("000000186674797068656963", "HEIC")]
    [InlineData("000000206674797061766966", "AVIF")]
    [InlineData("3C68746D6C3E3C626F64793E", null)]
    [InlineData("", null)]
    public void LooksAtTheContent(string start, string? kind) => Assert.Equal(kind, ImageKind.Detect(Convert.FromHexString(start)));
}

public class ResamplerTests
{
    private static byte[] Paint(int width, int height, Func<int, int, byte> value)
    {
        var pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                for (int c = 0; c < 4; c++) pixels[(y * width + x) * 4 + c] = c == 3 ? (byte)255 : value(x, y);
        return pixels;
    }

    [Fact]
    public void AFlatPictureStaysFlat() =>
        Assert.All(Resampler.Resize(Paint(256, 200, (_, _) => 90), 256, 200, 26, 20).Where((_, i) => i % 4 != 3), p => Assert.Equal(90, p));

    [Fact]
    public void FineDetailIsAveragedInsteadOfSkipped()
    {
        // Sọc đen trắng rộng một điểm: thu nhỏ đúng thì ra màu xám đều, bỏ bớt điểm thì ra đen hoặc trắng.
        byte[] small = Resampler.Resize(Paint(256, 256, (x, _) => (byte)(x % 2 * 255)), 256, 256, 26, 26);
        Assert.All(small.Where((_, i) => i % 4 != 3), p => Assert.InRange(p, 115, 140));
    }

    [Fact]
    public void ColorNeverExceedsAlpha()
    {
        byte[] pixels = Paint(64, 64, (x, y) => (byte)((x / 8 + y / 8) % 2 * 255));
        for (int i = 3; i < pixels.Length; i += 4) pixels[i] = (byte)(i / 4 % 64 < 32 ? 0 : 255);
        Resampler.Premultiply(pixels);
        byte[] small = Resampler.Resize(pixels, 64, 64, 15, 15);
        for (int i = 0; i < small.Length; i += 4) Assert.True(Math.Max(small[i], Math.Max(small[i + 1], small[i + 2])) <= small[i + 3]);
    }
}
