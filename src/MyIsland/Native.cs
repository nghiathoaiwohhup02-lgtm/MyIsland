using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MyIsland;

/// <summary>Các lời gọi Windows API mà WPF không có sẵn.</summary>
internal static class Native
{
    private const int GWL_STYLE = -16;
    private const int GWL_EXSTYLE = -20;
    private const int WS_CAPTION = 0x00C00000;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const uint SHGFI_ICON = 0x000000100;
    private const uint SHGFI_USEFILEATTRIBUTES = 0x000000010;
    private const uint FILE_ATTRIBUTE_NORMAL = 0x80;
    private const int VK_LBUTTON = 0x01;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWA_BORDER_COLOR = 34;
    private const int WCA_ACCENT_POLICY = 19;
    private const int ACCENT_ENABLE_ACRYLICBLURBEHIND = 4;

    // Màn hình nền và các lớp phủ của Windows cũng chiếm cả màn hình nhưng không phải app toàn màn hình.
    private static readonly HashSet<string> ShellClasses =
    [
        "Progman", "WorkerW", "Shell_TrayWnd", "Windows.UI.Core.CoreWindow",
        "MultitaskingViewFrame", "XamlExplorerHostIslandWindow", "ForegroundStaging",
    ];

    /// <summary>Ẩn khỏi Alt+Tab.</summary>
    public static void HideFromAltTab(IntPtr hwnd) =>
        SetWindowLong(hwnd, GWL_EXSTYLE, GetWindowLong(hwnd, GWL_EXSTYLE) | WS_EX_TOOLWINDOW);

    /// <summary>Bật thì bấm vào đảo không lấy focus của app đang dùng.</summary>
    public static void SetNoActivate(IntPtr hwnd, bool enabled)
    {
        int style = GetWindowLong(hwnd, GWL_EXSTYLE);
        style = enabled ? style | WS_EX_NOACTIVATE : style & ~WS_EX_NOACTIVATE;
        SetWindowLong(hwnd, GWL_EXSTYLE, style);
    }

    public static Point? GetCursorPosition() =>
        GetCursorPos(out POINT p) ? new Point(p.X, p.Y) : null;

    /// <summary>App đang dùng có phủ kín màn hình chứa đảo hay không.</summary>
    public static bool IsFullscreenAppOnSameMonitor(IntPtr island)
    {
        IntPtr window = GetForegroundWindow();
        if (window == IntPtr.Zero || window == island) return false;

        IntPtr monitor = MonitorFromWindow(window, MONITOR_DEFAULTTONEAREST);
        if (monitor != MonitorFromWindow(island, MONITOR_DEFAULTTONEAREST)) return false;

        var className = new StringBuilder(256);
        GetClassName(window, className, className.Capacity);
        if (ShellClasses.Contains(className.ToString())) return false;

        // Khi taskbar tự ẩn, cửa sổ phóng to bình thường cũng phủ kín màn hình.
        bool hasCaption = (GetWindowLong(window, GWL_STYLE) & WS_CAPTION) == WS_CAPTION;
        if (IsZoomed(window) && hasCaption) return false;

        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetWindowRect(window, out RECT r) || !GetMonitorInfo(monitor, ref info)) return false;
        RECT m = info.rcMonitor;
        return r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;
    }

    public static bool IsLeftButtonDown() => (GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0;

    /// <summary>Bật kính mờ (acrylic) sau cửa sổ. Windows tự dùng màu đặc khi tắt hiệu ứng trong suốt.</summary>
    public static void EnableGlass(IntPtr hwnd, Color tint)
    {
        var margins = new MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
        DwmExtendFrameIntoClientArea(hwnd, ref margins);

        // Tự bo góc bằng vùng cửa sổ, nên tắt kiểu bo và viền riêng của Windows 11.
        // Windows 10 không có hai thuộc tính này và chỉ trả về mã lỗi, bỏ qua được.
        int doNotRound = 1;
        DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref doNotRound, sizeof(int));
        int noBorder = unchecked((int)0xFFFFFFFE);
        DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref noBorder, sizeof(int));

        var policy = new ACCENT_POLICY
        {
            State = ACCENT_ENABLE_ACRYLICBLURBEHIND,
            GradientColor = (uint)(tint.A << 24 | tint.B << 16 | tint.G << 8 | tint.R),
        };
        int size = Marshal.SizeOf<ACCENT_POLICY>();
        IntPtr buffer = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(policy, buffer, false);
            var data = new WINDOWCOMPOSITIONATTRIBDATA { Attribute = WCA_ACCENT_POLICY, Data = buffer, Size = size };
            SetWindowCompositionAttribute(hwnd, ref data);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>Chỉ giữ lại phần hình chữ nhật bo góc của cửa sổ (đơn vị pixel thật).</summary>
    public static void SetRoundedRegion(IntPtr hwnd, Rect bounds, double radius)
    {
        int diameter = (int)Math.Round(radius * 2);
        IntPtr region = CreateRoundRectRgn(
            (int)Math.Floor(bounds.Left), (int)Math.Floor(bounds.Top),
            (int)Math.Ceiling(bounds.Right) + 1, (int)Math.Ceiling(bounds.Bottom) + 1, diameter, diameter);
        // Thành công thì Windows giữ vùng này; chỉ tự xóa khi thất bại.
        if (SetWindowRgn(hwnd, region, true) == 0) DeleteObject(region);
    }

    /// <summary>Icon mà Explorer hiện cho file, thư mục hoặc liên kết web.</summary>
    public static ImageSource? GetShellIcon(string path, bool isUrl)
    {
        // Không chạm vào ổ mạng: ổ đang ngắt kết nối sẽ làm treo giao diện.
        bool byTypeOnly = isUrl || path.StartsWith(@"\\", StringComparison.Ordinal);
        uint flags = SHGFI_ICON | (byTypeOnly ? SHGFI_USEFILEATTRIBUTES : 0);
        var info = new SHFILEINFO();
        SHGetFileInfo(isUrl ? "link.url" : path, FILE_ATTRIBUTE_NORMAL, ref info,
            (uint)Marshal.SizeOf<SHFILEINFO>(), flags);
        if (info.hIcon == IntPtr.Zero) return null;
        try
        {
            BitmapSource image = Imaging.CreateBitmapSourceFromHIcon(
                info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        finally
        {
            DestroyIcon(info.hIcon);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left; public int Top; public int Right; public int Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MARGINS { public int Left; public int Right; public int Top; public int Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct ACCENT_POLICY { public int State; public int Flags; public uint GradientColor; public int AnimationId; }

    [StructLayout(LayoutKind.Sequential)]
    private struct WINDOWCOMPOSITIONATTRIBDATA { public int Attribute; public IntPtr Data; public int Size; }

    [DllImport("dwmapi.dll")] private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS margins);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    [DllImport("user32.dll")] private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WINDOWCOMPOSITIONATTRIBDATA data);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(IntPtr hwnd, IntPtr region, bool redraw);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int width, int height);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr handle);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int maxCount);
    [DllImport("shell32.dll", EntryPoint = "SHGetFileInfoW", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string path, uint attributes, ref SHFILEINFO info, uint size, uint flags);
}
