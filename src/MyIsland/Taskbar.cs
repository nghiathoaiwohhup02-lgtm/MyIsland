using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace MyIsland;

/// <summary>
/// Ẩn và hiện taskbar Windows. Không đổi thiết lập nào được Windows lưu lại,
/// nên khởi động lại Explorer hay máy là taskbar trở về như cũ.
/// </summary>
public static class Taskbar
{
    public const string GuardArgument = "--taskbar-guard";
    private const int SW_HIDE = 0;
    private const int SW_SHOWNA = 8;
    private const uint SPI_SETWORKAREA = 0x2F;
    private const uint ABM_GETSTATE = 4;
    private const long ABS_AUTOHIDE = 1;
    private static readonly RateLimiter _limiter = new(max: 12, windowMs: 10_000);

    public static IntPtr Main => FindWindow("Shell_TrayWnd", null);

    // Taskbar chính và taskbar ở các màn hình phụ.
    private static List<IntPtr> All()
    {
        var bars = new List<IntPtr>();
        if (Main is var main && main != IntPtr.Zero) bars.Add(main);
        IntPtr next = IntPtr.Zero;
        while ((next = FindWindowEx(IntPtr.Zero, next, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero) bars.Add(next);
        return bars;
    }

    public static void Hide()
    {
        foreach (IntPtr bar in All())
        {
            // Windows đôi khi tự hiện lại taskbar (mở Start, mở biểu tượng ẩn); trong suốt sẵn thì không ai thấy nó nháy lên.
            Native.SetOpacity(bar, 0);
            if (IsWindowVisible(bar)) ShowWindow(bar, SW_HIDE);
        }
    }

    /// <summary>Cho taskbar chính "hiện" với Windows để bấm được các nút của nó, nhưng vẫn trong suốt.</summary>
    public static void ShowUnseen()
    {
        Native.SetOpacity(Main, 0);
        ShowWindow(Main, SW_SHOWNA);
    }

    public static void Show(bool mainOnly = false)
    {
        foreach (IntPtr bar in mainOnly ? [Main] : All())
        {
            if (bar == IntPtr.Zero) continue;
            Native.SetOpacity(bar, 255);
            if (!IsWindowVisible(bar)) ShowWindow(bar, SW_SHOWNA);
        }
    }

    /// <summary>
    /// Cho cửa sổ phóng to dùng cả phần màn hình mà taskbar đang ẩn giữ chỗ.
    /// Windows không lưu thay đổi này: đăng xuất là hết.
    /// </summary>
    public static void FreeSpace()
    {
        foreach (IntPtr taskbar in All())
        {
            if (!TryGetScreen(taskbar, out Rectangle screen, out Rectangle work, out Rectangle bar)) continue;
            Rectangle wider = WorkArea.Without(screen, work, bar);
            if (wider != work && _limiter.TryPass(Environment.TickCount64)) SetWorkArea(work, wider);
        }
    }

    /// <summary>Chừa lại chỗ cho taskbar khi nó hiện ra.</summary>
    public static void ReturnSpace()
    {
        var data = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>() };
        bool autoHides = (SHAppBarMessage(ABM_GETSTATE, ref data).ToInt64() & ABS_AUTOHIDE) != 0;
        if (autoHides) return;
        foreach (IntPtr taskbar in All())
        {
            if (!TryGetScreen(taskbar, out Rectangle screen, out Rectangle work, out Rectangle bar)) continue;
            Rectangle smaller = WorkArea.With(screen, work, bar);
            if (smaller != work) SetWorkArea(work, smaller);
        }
    }

    /// <summary>Chuột đang ở trên taskbar, hoặc đang mở một menu hay khay của nó.</summary>
    public static bool IsInUse()
    {
        if (GetWindowRect(Main, out RECT r) && Native.GetCursorPosition() is { } p
            && p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom) return true;
        var name = new StringBuilder(128);
        GetClassName(GetForegroundWindow(), name, name.Capacity);
        return name.ToString() is "NotifyIconOverflowWindow" or "TopLevelWindowForOverflowXamlIsland" or "#32768";
    }

    private static void SetWorkArea(Rectangle old, Rectangle now)
    {
        var rect = new RECT { Left = now.Left, Top = now.Top, Right = now.Right, Bottom = now.Bottom };
        // Không thông báo cho các app: Explorer nghe thấy sẽ đặt lại giá trị cũ ngay.
        if (SystemParametersInfo(SPI_SETWORKAREA, 0, ref rect, 0)) AppWindows.FollowWorkArea(old, now);
    }

    private static bool TryGetScreen(IntPtr taskbar, out Rectangle screen, out Rectangle work, out Rectangle bar)
    {
        screen = work = bar = default;
        if (!GetWindowRect(taskbar, out RECT r)) return false;
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(MonitorFromWindow(taskbar, 2), ref info)) return false;
        bar = r.ToRectangle();
        screen = info.rcMonitor.ToRectangle();
        work = info.rcWork.ToRectangle();
        return true;
    }

    /// <summary>Mở tiến trình canh: app bị tắt đột ngột thì nó hiện lại taskbar.</summary>
    public static void StartGuard()
    {
        if (Environment.ProcessPath is not { } exe) return;
        Process.Start(new ProcessStartInfo(exe, [GuardArgument, Environment.ProcessId.ToString()])
        {
            UseShellExecute = false,
        })?.Dispose();
    }

    public static void RestoreWhenExited(int processId)
    {
        try
        {
            using Process app = Process.GetProcessById(processId);
            app.WaitForExit();
        }
        catch (ArgumentException)
        {
            // App đã thoát trước khi kịp canh.
        }
        Show();
        ReturnSpace();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left; public int Top; public int Right; public int Bottom;
        public readonly Rectangle ToRectangle() => Rectangle.FromLTRB(Left, Top, Right, Bottom);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags; }

    [StructLayout(LayoutKind.Sequential)]
    private struct APPBARDATA
    {
        public int cbSize; public IntPtr hWnd; public uint uCallbackMessage; public uint uEdge; public RECT rc; public IntPtr lParam;
    }

    [DllImport("shell32.dll")] private static extern IntPtr SHAppBarMessage(uint message, ref APPBARDATA data);
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    private static extern bool SystemParametersInfo(uint action, uint parameter, ref RECT rect, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int maxCount);

    [DllImport("user32.dll", EntryPoint = "FindWindowW", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string className, string? title);
    [DllImport("user32.dll", EntryPoint = "FindWindowExW", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string? title);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
}
