using System.Runtime.InteropServices;

namespace MyIsland;

/// <summary>Báo khi có cửa sổ nào đó mở, đóng, thu nhỏ hoặc được chọn, thay cho việc hỏi liên tục.</summary>
public sealed class WindowWatcher : IDisposable
{
    private readonly WinEventCallback _callback; // Phải giữ lại, nếu không bộ dọn rác sẽ thu hồi khi Windows còn gọi tới.
    private readonly List<IntPtr> _hooks = [];
    private (IntPtr Window, bool Zoomed) _foreground;

    public WindowWatcher(Action changed)
    {
        _callback = (_, _, _, objectId, childId, _, _) =>
        {
            if (objectId == 0 && childId == 0) changed(); // Bỏ qua con trỏ, nút, menu bên trong cửa sổ.
        };
        const uint foreground = 0x0003, minimizeStart = 0x0016, minimizeEnd = 0x0017, destroy = 0x8001, hide = 0x8003;
        foreach (var (from, to) in ((uint, uint)[])[(foreground, foreground), (minimizeStart, minimizeEnd), (destroy, hide)])
        {
            const uint outOfContext = 0, skipOwnProcess = 2;
            IntPtr hook = SetWinEventHook(from, to, IntPtr.Zero, _callback, 0, 0, outOfContext | skipOwnProcess);
            if (hook != IntPtr.Zero) _hooks.Add(hook);
        }
    }

    /// <summary>Cửa sổ đang dùng vừa đổi, hoặc vừa phóng to hay thu về; Windows không báo riêng việc này.</summary>
    public bool ForegroundStateChanged()
    {
        IntPtr window = Native.GetForegroundWindow();
        var now = (window, IsZoomed(window));
        if (now == _foreground) return false;
        _foreground = now;
        return true;
    }

    public void Dispose()
    {
        _hooks.ForEach(h => UnhookWinEvent(h));
        _hooks.Clear();
    }

    private delegate void WinEventCallback(IntPtr hook, uint kind, IntPtr window, int objectId, int childId, uint thread, uint time);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint from, uint to, IntPtr module, WinEventCallback callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
}
