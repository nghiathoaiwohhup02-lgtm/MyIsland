using System.Drawing;
using System.Runtime.InteropServices;

namespace MyIsland;

/// <summary>Một màn hình: vị trí theo pixel thật và độ phóng (1.0 = 100%).</summary>
public readonly record struct ScreenInfo(string Name, Rectangle Bounds, Rectangle WorkArea, double Scale, bool IsPrimary)
{
    public static List<ScreenInfo> All() => [.. System.Windows.Forms.Screen.AllScreens.Select(From)];

    public static ScreenInfo AtCursor() => From(System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position));

    /// <summary>Tần số quét cao nhất trong các màn hình (60, 144...).</summary>
    public static int MaxRefreshRate()
    {
        int max = 60;
        foreach (var screen in System.Windows.Forms.Screen.AllScreens)
        {
            var mode = new DEVMODE { dmSize = (ushort)Marshal.SizeOf<DEVMODE>() };
            const int current = -1;
            if (EnumDisplaySettings(screen.DeviceName, current, ref mode)) max = Math.Max(max, mode.dmDisplayFrequency);
        }
        return Math.Min(max, 360);
    }

    private static ScreenInfo From(System.Windows.Forms.Screen screen)
    {
        var middle = new POINT { X = screen.Bounds.Left + screen.Bounds.Width / 2, Y = screen.Bounds.Top + screen.Bounds.Height / 2 };
        double scale = GetDpiForMonitor(MonitorFromPoint(middle, 2), 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1;
        return new ScreenInfo(screen.DeviceName, screen.Bounds, screen.WorkingArea, scale, screen.Primary);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public ushort dmSpecVersion; public ushort dmDriverVersion; public ushort dmSize; public ushort dmDriverExtra;
        public uint dmFields; public int dmPositionX; public int dmPositionY; public int dmDisplayOrientation; public int dmDisplayFixedOutput;
        public short dmColor; public short dmDuplex; public short dmYResolution; public short dmTTOption; public short dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public ushort dmLogPixels; public int dmBitsPerPel; public int dmPelsWidth; public int dmPelsHeight; public int dmDisplayFlags;
        public int dmDisplayFrequency; public int dmICMMethod; public int dmICMIntent; public int dmMediaType; public int dmDitherType;
        public int dmReserved1; public int dmReserved2; public int dmPanningWidth; public int dmPanningHeight;
    }

    [DllImport("user32.dll", EntryPoint = "EnumDisplaySettingsW", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettings(string device, int mode, ref DEVMODE settings);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(POINT point, uint flags);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
}

/// <summary>Chỗ để bung bảng ra: giữa <paramref name="CenterX"/>, ngay trên <paramref name="Bottom"/> (pixel thật).</summary>
public readonly record struct PanelAnchor(ScreenInfo Screen, double CenterX, double Bottom);
