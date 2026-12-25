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
    private const uint WM_CLOSE = 0x0010;
    private const uint WDA_NONE = 0;
    private const uint WDA_EXCLUDEFROMCAPTURE = 0x11;
    private const int HALFTONE = 4;
    private const uint SRCCOPY = 0x00CC0020;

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

    /// <summary>Đưa cửa sổ lên nhận bàn phím, kể cả khi Windows chặn vì app khác đang được dùng.</summary>
    public static void TakeForeground(IntPtr hwnd)
    {
        if (SetForegroundWindow(hwnd) && GetForegroundWindow() == hwnd) return;
        uint current = GetCurrentThreadId();
        uint foreground = GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero);
        if (foreground == 0 || foreground == current || !AttachThreadInput(current, foreground, true)) return;
        try
        {
            SetForegroundWindow(hwnd);
        }
        finally
        {
            AttachThreadInput(current, foreground, false);
        }
    }

    /// <summary>Nhấn phím Windows, có thể kèm một phím khác.</summary>
    public static void PressWindowsKey(char? with = null)
    {
        const byte leftWindows = 0x5B;
        const uint keyUp = 2;
        keybd_event(leftWindows, 0, 0, UIntPtr.Zero);
        if (with is { } key)
        {
            keybd_event((byte)key, 0, 0, UIntPtr.Zero);
            keybd_event((byte)key, 0, keyUp, UIntPtr.Zero);
        }
        keybd_event(leftWindows, 0, keyUp, UIntPtr.Zero);
    }

    /// <summary>Yêu cầu các bản MyIsland khác đang chạy tự đóng.</summary>
    public static void CloseOtherIslands()
    {
        IntPtr window = IntPtr.Zero;
        while ((window = FindWindowEx(IntPtr.Zero, window, null, "MyIsland")) != IntPtr.Zero)
        {
            // Cửa sổ Explorer của thư mục "MyIsland" cũng có tiêu đề này, nên phải xét cả tên lớp.
            var className = new StringBuilder(256);
            GetClassName(window, className, className.Capacity);
            if (className.ToString().StartsWith("HwndWrapper[MyIsland", StringComparison.Ordinal))
                PostMessage(window, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
        }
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

    /// <summary>
    /// Loại cửa sổ khỏi mọi ảnh chụp màn hình, để đảo chụp được thứ nằm phía sau nó.
    /// Trả về false trên Windows 10 trước bản 2004.
    /// </summary>
    public static bool SetExcludedFromCapture(IntPtr hwnd, bool excluded) =>
        SetWindowDisplayAffinity(hwnd, excluded ? WDA_EXCLUDEFROMCAPTURE : WDA_NONE);

    /// <summary>Chụp một vùng màn hình và thu nhỏ vào mảng BGRA.</summary>
    public static bool CaptureScreen(Int32Rect area, int width, int height, byte[] pixels)
    {
        IntPtr screen = GetDC(IntPtr.Zero);
        if (screen == IntPtr.Zero) return false;
        IntPtr memory = CreateCompatibleDC(screen);
        IntPtr bitmap = CreateCompatibleBitmap(screen, width, height);
        IntPtr previous = SelectObject(memory, bitmap);
        try
        {
            SetStretchBltMode(memory, HALFTONE);
            if (!StretchBlt(memory, 0, 0, width, height, screen, area.X, area.Y, area.Width, area.Height, SRCCOPY))
                return false;
            SelectObject(memory, previous);
            var header = new BITMAPINFOHEADER
            {
                biSize = Marshal.SizeOf<BITMAPINFOHEADER>(),
                biWidth = width,
                biHeight = -height,
                biPlanes = 1,
                biBitCount = 32,
            };
            return GetDIBits(memory, bitmap, 0, (uint)height, pixels, ref header, 0) == height;
        }
        finally
        {
            SelectObject(memory, previous);
            DeleteObject(bitmap);
            DeleteDC(memory);
            ReleaseDC(IntPtr.Zero, screen);
        }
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

    /// <summary>Tên hiển thị của ứng dụng trong thư mục ảo AppsFolder.</summary>
    public static string? GetAppName(string appId)
    {
        Guid id = typeof(IShellItem).GUID;
        if (SHCreateShellItem(@"shell:AppsFolder\" + appId, IntPtr.Zero, ref id, out IShellItem? item) != 0 || item is null) return null;
        try
        {
            if (item.GetDisplayName(0, out IntPtr name) != 0) return null;
            string? text = Marshal.PtrToStringUni(name);
            Marshal.FreeCoTaskMem(name);
            return text;
        }
        finally
        {
            Marshal.ReleaseComObject(item);
        }
    }

    /// <summary>Icon của ứng dụng trong thư mục ảo AppsFolder (kể cả app từ Store).</summary>
    public static ImageSource? GetAppIcon(string appId) => GetIcon(@"shell:AppsFolder\" + appId, 32);

    /// <summary>Icon cỡ lớn của file hoặc ứng dụng.</summary>
    public static ImageSource? GetLargeIcon(string path) => GetIcon(path, 256);

    private static BitmapSource? GetIcon(string path, int size)
    {
        Guid id = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref id, out IShellItemImageFactory? item) != 0
            || item is null) return null;
        try
        {
            const int iconOnly = 4;
            if (item.GetImage(new SIZE { Width = size, Height = size }, iconOnly, out IntPtr bitmap) != 0) return null;
            try
            {
                return ToImageWithAlpha(bitmap);
            }
            finally
            {
                DeleteObject(bitmap);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(item);
        }
    }

    // CreateBitmapSourceFromHBitmap bỏ mất độ trong suốt nên phải đọc thẳng điểm ảnh.
    private static BitmapSource? ToImageWithAlpha(IntPtr bitmap)
    {
        if (GetObject(bitmap, Marshal.SizeOf<BITMAP>(), out BITMAP info) == 0) return null;
        int width = info.bmWidth, height = Math.Abs(info.bmHeight);
        byte[] pixels = new byte[width * height * 4];
        var header = new BITMAPINFOHEADER
        {
            biSize = Marshal.SizeOf<BITMAPINFOHEADER>(), biWidth = width, biHeight = -height, biPlanes = 1, biBitCount = 32,
        };
        IntPtr screen = GetDC(IntPtr.Zero);
        int lines = GetDIBits(screen, bitmap, 0, (uint)height, pixels, ref header, 0);
        ReleaseDC(IntPtr.Zero, screen);
        if (lines != height) return null;
        BitmapSource image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, width * 4);
        image.Freeze();
        return image;
    }

    /// <summary>Các đối tượng COM của Explorer cần luồng STA riêng.</summary>
    public static Task<T> RunOnStaThread<T>(Func<T> work)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                done.SetResult(work());
            }
            catch (Exception ex)
            {
                done.SetException(ex);
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SIZE { public int Width; public int Height; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAP
    {
        public int bmType; public int bmWidth; public int bmHeight; public int bmWidthBytes;
        public ushort bmPlanes; public ushort bmBitsPixel; public IntPtr bmBits;
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr bitmap);
    }

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        [PreserveSig] int BindToHandler(IntPtr context, ref Guid handler, ref Guid id, out IntPtr result);
        [PreserveSig] int GetParent(out IntPtr parent);
        [PreserveSig] int GetDisplayName(uint kind, out IntPtr name);
    }

    [DllImport("shell32.dll", EntryPoint = "SHCreateItemFromParsingName", CharSet = CharSet.Unicode)]
    private static extern int SHCreateShellItem(string path, IntPtr context, ref Guid id, out IShellItem? item);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(string path, IntPtr context, ref Guid id, out IShellItemImageFactory? item);
    [DllImport("gdi32.dll", EntryPoint = "GetObjectW")]
    private static extern int GetObject(IntPtr handle, int size, out BITMAP info);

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
    private struct BITMAPINFOHEADER
    {
        public int biSize; public int biWidth; public int biHeight; public short biPlanes; public short biBitCount;
        public int biCompression; public int biSizeImage; public int biXPelsPerMeter; public int biYPelsPerMeter;
        public int biClrUsed; public int biClrImportant;
    }

    [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr handle);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")]
    private static extern bool StretchBlt(IntPtr target, int x, int y, int width, int height,
        IntPtr source, int sourceX, int sourceY, int sourceWidth, int sourceHeight, uint operation);
    [DllImport("gdi32.dll")]
    private static extern int GetDIBits(IntPtr dc, IntPtr bitmap, uint start, uint lines, byte[] bits,
        ref BITMAPINFOHEADER info, uint usage);
    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hwnd, int id);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool AddClipboardFormatListener(IntPtr hwnd);
    [DllImport("user32.dll")] public static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr handle);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll", EntryPoint = "FindWindowExW", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? className, string title);
    [DllImport("user32.dll", EntryPoint = "PostMessageW")]
    private static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, IntPtr processId);
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint from, uint to, bool attach);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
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
