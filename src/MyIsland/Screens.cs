using System.Drawing;
using System.Runtime.InteropServices;

namespace MyIsland;

/// <summary>Một màn hình: vị trí theo pixel thật và độ phóng (1.0 = 100%).</summary>
public readonly record struct ScreenInfo(Rectangle Bounds, Rectangle WorkArea, double Scale, bool IsPrimary)
{
    public static List<ScreenInfo> All() => [.. System.Windows.Forms.Screen.AllScreens.Select(From)];

    public static ScreenInfo AtCursor() => From(System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position));

    private static ScreenInfo From(System.Windows.Forms.Screen screen)
    {
        var middle = new POINT { X = screen.Bounds.Left + screen.Bounds.Width / 2, Y = screen.Bounds.Top + screen.Bounds.Height / 2 };
        double scale = GetDpiForMonitor(MonitorFromPoint(middle, 2), 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1;
        return new ScreenInfo(screen.Bounds, screen.WorkingArea, scale, screen.Primary);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X; public int Y; }

    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(POINT point, uint flags);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
}

/// <summary>Chỗ để bung bảng ra: giữa <paramref name="CenterX"/>, ngay trên <paramref name="Bottom"/> (pixel thật).</summary>
public readonly record struct PanelAnchor(ScreenInfo Screen, double CenterX, double Bottom);
