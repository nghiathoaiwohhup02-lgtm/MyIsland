using System.Drawing;

namespace MyIsland;

/// <summary>Tính vùng dành cho cửa sổ phóng to khi có và không có taskbar.</summary>
public static class WorkArea
{
    /// <summary>Trả lại dải màn hình mà taskbar ở <paramref name="bar"/> giữ, nếu đúng là nó đang giữ.</summary>
    public static Rectangle Without(Rectangle screen, Rectangle work, Rectangle bar) => SideOf(screen, bar) switch
    {
        Side.Bottom when work.Bottom == bar.Top => Rectangle.FromLTRB(work.Left, work.Top, work.Right, screen.Bottom),
        Side.Top when work.Top == bar.Bottom => Rectangle.FromLTRB(work.Left, screen.Top, work.Right, work.Bottom),
        Side.Left when work.Left == bar.Right => Rectangle.FromLTRB(screen.Left, work.Top, work.Right, work.Bottom),
        Side.Right when work.Right == bar.Left => Rectangle.FromLTRB(work.Left, work.Top, screen.Right, work.Bottom),
        _ => work,
    };

    /// <summary>Chừa chỗ cho taskbar ở <paramref name="bar"/>.</summary>
    public static Rectangle With(Rectangle screen, Rectangle work, Rectangle bar) => SideOf(screen, bar) switch
    {
        Side.Bottom => Rectangle.FromLTRB(work.Left, work.Top, work.Right, Math.Min(work.Bottom, bar.Top)),
        Side.Top => Rectangle.FromLTRB(work.Left, Math.Max(work.Top, bar.Bottom), work.Right, work.Bottom),
        Side.Left => Rectangle.FromLTRB(Math.Max(work.Left, bar.Right), work.Top, work.Right, work.Bottom),
        Side.Right => Rectangle.FromLTRB(work.Left, work.Top, Math.Min(work.Right, bar.Left), work.Bottom),
        _ => work,
    };

    private enum Side { None, Bottom, Top, Left, Right }

    // Taskbar tự ẩn nằm ngoài màn hình thì không giữ chỗ ở cạnh nào.
    private static Side SideOf(Rectangle screen, Rectangle bar)
    {
        if (bar.IsEmpty || !screen.Contains(bar)) return Side.None;
        bool wide = bar.Width >= bar.Height;
        if (wide && bar.Bottom == screen.Bottom) return Side.Bottom;
        if (wide && bar.Top == screen.Top) return Side.Top;
        if (!wide && bar.Left == screen.Left) return Side.Left;
        return !wide && bar.Right == screen.Right ? Side.Right : Side.None;
    }
}

/// <summary>Chặn việc sửa đi sửa lại liên tục khi Explorer cũng đang sửa cùng giá trị.</summary>
public sealed class RateLimiter(int max, long windowMs)
{
    private long _since = long.MinValue / 2;
    private int _count;

    public bool TryPass(long now)
    {
        if (now - _since >= windowMs) (_since, _count) = (now, 0);
        return ++_count <= max;
    }
}
