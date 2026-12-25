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
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const uint SHGFI_ICON = 0x000000100;
    private const uint SHGFI_USEFILEATTRIBUTES = 0x000000010;
    private const uint FILE_ATTRIBUTE_NORMAL = 0x80;
    private const int VK_LBUTTON = 0x01;
    private const uint WM_CLOSE = 0x0010;
    private const uint WDA_NONE = 0;
    private const uint WDA_EXCLUDEFROMCAPTURE = 0x11;
    private const int HALFTONE = 4;
    private const uint SRCCOPY = 0x00CC0020;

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

    /// <summary>Độ đục của một cửa sổ, kể cả của app khác: 0 là trong suốt hoàn toàn, 255 là bình thường.</summary>
    public static void SetOpacity(IntPtr hwnd, byte opacity)
    {
        const int layered = 0x80000;
        const uint byAlpha = 2;
        int style = GetWindowLong(hwnd, GWL_EXSTYLE);
        if ((style & layered) == 0)
        {
            if (opacity == 255) return; // Chưa từng làm trong suốt.
            SetWindowLong(hwnd, GWL_EXSTYLE, style | layered);
        }
        SetLayeredWindowAttributes(hwnd, 0, opacity, byAlpha);
    }

    /// <summary>Đặt vị trí (và cỡ, nếu có) theo pixel thật, không đổi thứ tự hay focus.</summary>
    public static void Place(IntPtr hwnd, double x, double y, double? width = null, double? height = null)
    {
        const uint noSize = 1, noZOrder = 4, noActivate = 0x10;
        SetWindowPos(hwnd, IntPtr.Zero, (int)Math.Round(x), (int)Math.Round(y),
            (int)Math.Round(width ?? 0), (int)Math.Round(height ?? 0), noZOrder | noActivate | (width is null ? noSize : 0));
    }

    public static Point? GetCursorPosition() =>
        GetCursorPos(out POINT p) ? new Point(p.X, p.Y) : null;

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

    /// <summary>Icon mà Explorer hiện cho file hoặc thư mục.</summary>
    public static ImageSource? GetShellIcon(string path)
    {
        // Không chạm vào ổ mạng: ổ đang ngắt kết nối sẽ làm treo giao diện.
        bool byTypeOnly = path.StartsWith(@"\\", StringComparison.Ordinal);
        uint flags = SHGFI_ICON | (byTypeOnly ? SHGFI_USEFILEATTRIBUTES : 0);
        var info = new SHFILEINFO();
        SHGetFileInfo(path, FILE_ATTRIBUTE_NORMAL, ref info,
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

    /// <summary>Icon cỡ lớn của file hoặc ứng dụng.</summary>
    public static ImageSource? GetLargeIcon(string path) => GetIcon(path, 256, IconOnly);

    /// <summary>Ảnh thu nhỏ do Explorer tạo; null khi Explorer cũng không đọc được file.</summary>
    public static ImageSource? GetThumbnail(string path, int size) => GetIcon(path, size, ThumbnailOnly);

    private const int IconOnly = 4;
    private const int ThumbnailOnly = 8;

    private static BitmapSource? GetIcon(string path, int size, int kind)
    {
        Guid id = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref id, out IShellItemImageFactory? item) != 0
            || item is null) return null;
        try
        {
            if (item.GetImage(new SIZE { Width = size, Height = size }, kind, out IntPtr bitmap) != 0) return null;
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

    /// <summary>Icon cỡ lớn nằm trong file .exe, không qua Explorer.</summary>
    public static ImageSource? ExtractIcon(string path)
    {
        var icons = new IntPtr[1];
        if (PrivateExtractIcons(path, 0, 256, 256, icons, IntPtr.Zero, 1, 0) is 0 or uint.MaxValue || icons[0] == IntPtr.Zero) return null;
        try
        {
            BitmapSource image = Imaging.CreateBitmapSourceFromHIcon(icons[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        finally
        {
            DestroyIcon(icons[0]);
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
        if (IsBlank(pixels, out bool hasColor))
        {
            if (!hasColor) return null; // Hình rỗng: coi như chưa lấy được.
            for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255; // Icon kiểu cũ không có độ trong suốt.
        }
        BitmapSource image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, width * 4);
        image.Freeze();
        return image;
    }

    private static bool IsBlank(byte[] pixels, out bool hasColor)
    {
        hasColor = false;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i + 3] != 0) return false;
            hasColor |= (pixels[i] | pixels[i + 1] | pixels[i + 2]) != 0;
        }
        return true;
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
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint colorKey, byte alpha, uint flags);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll", EntryPoint = "PrivateExtractIconsW", CharSet = CharSet.Unicode)]
    private static extern uint PrivateExtractIcons(string file, int index, int width, int height, [Out] IntPtr[] icons, IntPtr ids,
        uint count, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int maxCount);
    [DllImport("shell32.dll", EntryPoint = "SHGetFileInfoW", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string path, uint attributes, ref SHFILEINFO info, uint size, uint flags);
}
