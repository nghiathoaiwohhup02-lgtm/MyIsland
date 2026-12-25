using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace MyIsland;

/// <summary>
/// Bảng biểu tượng ẩn của chính Windows (mũi tên "^" trên taskbar), mở ra ngay phía trên dock. Vì là bảng thật của Windows
/// nên bấm, chuột phải hay thoát app đều như bình thường.
/// </summary>
public static class TrayFlyout
{
    private const string Windows11 = "TopLevelWindowForOverflowXamlIsland";
    private const string Windows10 = "NotifyIconOverflowWindow";

    private static IntPtr _previousWindow;
    private static bool _wasOpened;

    public static bool IsOpen => Visible(Windows11) != IntPtr.Zero || Visible(Windows10) != IntPtr.Zero;

    /// <summary>Mất vài trăm mili giây, gọi ở luồng nền. Trả về false khi Windows không có bảng này.</summary>
    public static bool Open(PanelAnchor anchor)
    {
        _previousWindow = Native.GetForegroundWindow();
        // Mũi tên chỉ bấm được khi taskbar đang hiện, nên cho nó hiện nhưng trong suốt.
        Taskbar.ShowUnseen();
        // Bảng mở ở góc màn hình rồi mới dời về dock; giấu tới khi dời xong. Lần đầu tiên bảng còn chưa được tạo.
        IntPtr known = FindWindowEx(IntPtr.Zero, IntPtr.Zero, Windows11, null);
        if (known != IntPtr.Zero) Native.SetOpacity(known, 0);
        try
        {
            if (!PressArrow()) return false;
            IntPtr flyout = WaitFor(() => Visible(Windows11) is var a && a != IntPtr.Zero ? a : Visible(Windows10), 1000);
            if (flyout == IntPtr.Zero) return false;
            known = flyout;
            Native.SetOpacity(flyout, 0);
            _wasOpened = true;
            // Đặt hai lần: sang màn hình có Scale khác thì Windows đổi cỡ bảng sau lần đầu.
            Place(flyout, anchor);
            Thread.Sleep(60);
            Place(flyout, anchor);
            return true;
        }
        finally
        {
            if (known != IntPtr.Zero) Native.SetOpacity(known, 255);
            Taskbar.Hide();
        }
    }

    /// <summary>Bảng tự đóng khi mất focus, nên chỉ cần trả focus về app đang dùng trước đó.</summary>
    public static void Close()
    {
        if (_previousWindow != IntPtr.Zero) Native.TakeForeground(_previousWindow);
    }

    /// <summary>Gọi đều đặn: bảng vừa đóng thì bàn phím không được kẹt lại ở taskbar đang ẩn.</summary>
    public static void ReturnFocusWhenClosed()
    {
        if (!_wasOpened || IsOpen) return;
        _wasOpened = false;
        if (Native.GetForegroundWindow() == Taskbar.Main && _previousWindow != IntPtr.Zero) Native.TakeForeground(_previousWindow);
    }

    private static bool PressArrow()
    {
        // Windows 10: một nút kiểu cũ trong khay.
        IntPtr tray = FindWindowEx(Taskbar.Main, IntPtr.Zero, "TrayNotifyWnd", null);
        IntPtr oldButton = tray == IntPtr.Zero ? IntPtr.Zero : FindWindowEx(tray, IntPtr.Zero, "Button", null);
        if (oldButton != IntPtr.Zero && IsWindowVisible(oldButton))
        {
            const uint click = 0xF5;
            return PostMessage(oldButton, click, IntPtr.Zero, IntPtr.Zero);
        }

        // Windows 11: mũi tên là nút hệ thống nằm ngoài cùng bên trái của khay.
        var isArrow = new AndCondition(
            new PropertyCondition(AutomationElement.AutomationIdProperty, "SystemTrayIcon"),
            new PropertyCondition(AutomationElement.ClassNameProperty, "SystemTray.NormalButton"));
        for (int attempt = 0; attempt < 30; attempt++)
        {
            try
            {
                AutomationElement? arrow = AutomationElement.FromHandle(Taskbar.Main).FindAll(TreeScope.Descendants, isArrow)
                    .Cast<AutomationElement>().Where(e => !e.Current.BoundingRectangle.IsEmpty)
                    .MinBy(e => e.Current.BoundingRectangle.X);
                if (arrow is not null && arrow.TryGetCurrentPattern(InvokePattern.Pattern, out object pattern))
                {
                    ((InvokePattern)pattern).Invoke();
                    return true;
                }
            }
            catch (Exception ex) when (ex is ElementNotAvailableException or COMException or InvalidOperationException)
            {
                // Taskbar còn đang vẽ lại; thử tiếp.
            }
            Thread.Sleep(40);
        }
        return false;
    }

    private static void Place(IntPtr flyout, PanelAnchor anchor)
    {
        if (!GetWindowRect(flyout, out RECT r)) return;
        double margin = 10 * anchor.Screen.Scale;
        int width = r.Right - r.Left, height = r.Bottom - r.Top;
        double left = Math.Clamp(anchor.CenterX - width / 2.0, anchor.Screen.Bounds.Left + margin,
            Math.Max(anchor.Screen.Bounds.Left + margin, anchor.Screen.Bounds.Right - width - margin));
        Native.Place(flyout, left, anchor.Bottom - height - margin);
    }

    private static IntPtr WaitFor(Func<IntPtr> find, int milliseconds)
    {
        for (int waited = 0; waited < milliseconds; waited += 5)
        {
            if (find() is var window && window != IntPtr.Zero) return window;
            Thread.Sleep(5);
        }
        return IntPtr.Zero;
    }

    private static IntPtr Visible(string className)
    {
        IntPtr window = FindWindowEx(IntPtr.Zero, IntPtr.Zero, className, null);
        return window != IntPtr.Zero && IsWindowVisible(window) ? window : IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left; public int Top; public int Right; public int Bottom; }

    [DllImport("user32.dll", EntryPoint = "FindWindowExW", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string? title);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("user32.dll", EntryPoint = "PostMessageW")]
    private static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
}
