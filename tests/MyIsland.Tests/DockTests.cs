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
