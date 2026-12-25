using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;

namespace MyIsland;

/// <summary>
/// Ẩn và hiện taskbar Windows. Chỉ ẩn cửa sổ chứ không đổi thiết lập nào,
/// nên khởi động lại Explorer hay máy là taskbar trở về như cũ.
/// </summary>
public static class Taskbar
{
    public const string GuardArgument = "--taskbar-guard";
    private const int SW_HIDE = 0;
    private const int SW_SHOWNA = 8;

    private static IntPtr Handle => FindWindow("Shell_TrayWnd", null);

    public static void Hide()
    {
        IntPtr taskbar = Handle;
        if (taskbar != IntPtr.Zero && IsWindowVisible(taskbar)) ShowWindow(taskbar, SW_HIDE);
    }

    public static void Show()
    {
        IntPtr taskbar = Handle;
        if (taskbar != IntPtr.Zero && !IsWindowVisible(taskbar)) ShowWindow(taskbar, SW_SHOWNA);
    }

    /// <summary>Vị trí taskbar theo pixel thật, kể cả khi đang ẩn.</summary>
    public static Int32Rect? Bounds() =>
        GetWindowRect(Handle, out RECT r) && r.Right > r.Left && r.Bottom > r.Top
            ? new Int32Rect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top) : null;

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
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left; public int Top; public int Right; public int Bottom; }

    [DllImport("user32.dll", EntryPoint = "FindWindowW", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string className, string? title);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
}
