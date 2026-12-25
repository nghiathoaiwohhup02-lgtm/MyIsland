using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media;

namespace MyIsland;

/// <summary>Một ứng dụng: file .exe, hoặc mã ứng dụng nếu là app dạng gói (từ Store).</summary>
public sealed record AppIdentity(string Target, bool IsPackaged)
{
    public ImageSource? LoadIcon() => IsPackaged ? Native.GetAppIcon(Target) : Native.GetShellIcon(Target, isUrl: false);

    public string LoadName()
    {
        if (IsPackaged) return Native.GetAppName(Target) ?? Target;
        try
        {
            string? description = FileVersionInfo.GetVersionInfo(Target).FileDescription;
            if (!string.IsNullOrWhiteSpace(description)) return description;
        }
        catch (FileNotFoundException)
        {
            // Ứng dụng đã bị gỡ: dùng tên file.
        }
        return Path.GetFileNameWithoutExtension(Target);
    }

    public void Launch(string arguments = "")
    {
        ProcessStartInfo info = IsPackaged
            ? new ProcessStartInfo("explorer.exe", $"\"shell:AppsFolder\\{Target}\"")
            : new ProcessStartInfo(Target, arguments) { UseShellExecute = true };
        Process.Start(info)?.Dispose();
    }

    public bool Equals(AppIdentity? other) =>
        other is not null && IsPackaged == other.IsPackaged && Target.Equals(other.Target, StringComparison.OrdinalIgnoreCase);

    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(Target);
}

public sealed record AppWindow(IntPtr Handle, string Title, AppIdentity App);

/// <summary>Các cửa sổ sẽ xuất hiện trên taskbar.</summary>
public static class AppWindows
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOOLWINDOW = 0x80;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const int WS_EX_APPWINDOW = 0x40000;
    private const uint GW_OWNER = 4;
    private const int DWMWA_CLOAKED = 14;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const uint WM_CLOSE = 0x10;
    private const int SW_MINIMIZE = 6;
    private const int SW_RESTORE = 9;

    // Mã ứng dụng của một cửa sổ không đổi, nên chỉ cần hỏi Windows một lần.
    private static readonly Dictionary<(IntPtr, uint), AppIdentity?> Known = [];

    public static List<AppWindow> GetAll()
    {
        var windows = new List<AppWindow>();
        var seen = new HashSet<(IntPtr, uint)>();
        EnumWindows((hwnd, _) =>
        {
            if (!BelongsOnTaskbar(hwnd)) return true;
            GetWindowThreadProcessId(hwnd, out uint processId);
            if (processId == Environment.ProcessId) return true;
            var key = (hwnd, processId);
            seen.Add(key);
            if (!Known.TryGetValue(key, out AppIdentity? app)) Known[key] = app = Identify(hwnd, processId);
            if (app is not null) windows.Add(new AppWindow(hwnd, GetTitle(hwnd), app));
            return true;
        }, IntPtr.Zero);
        foreach (var key in Known.Keys.Where(k => !seen.Contains(k)).ToList()) Known.Remove(key);
        return windows;
    }

    public static void Activate(IntPtr hwnd)
    {
        if (IsIconic(hwnd)) ShowWindowAsync(hwnd, SW_RESTORE);
        Native.TakeForeground(hwnd);
    }

    public static void Minimize(IntPtr hwnd) => ShowWindowAsync(hwnd, SW_MINIMIZE);
    public static void Close(IntPtr hwnd) => PostMessage(hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);

    private static bool BelongsOnTaskbar(IntPtr hwnd)
    {
        if (!IsWindowVisible(hwnd) || GetWindowTextLength(hwnd) == 0) return false;
        int style = GetWindowLong(hwnd, GWL_EXSTYLE);
        if ((style & WS_EX_APPWINDOW) == 0
            && ((style & (WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE)) != 0 || GetWindow(hwnd, GW_OWNER) != IntPtr.Zero)) return false;
        // Cửa sổ ở màn hình ảo khác, hoặc app Store đang ngủ.
        return DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) != 0 || cloaked == 0;
    }

    private static AppIdentity? Identify(IntPtr hwnd, uint processId)
    {
        IntPtr process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, processId);
        if (process == IntPtr.Zero) return null;
        try
        {
            var text = new StringBuilder(1024);
            int length = text.Capacity;
            if (GetApplicationUserModelId(process, ref length, text) == 0) return new AppIdentity(text.ToString(), true);

            text.Clear();
            length = text.Capacity;
            if (!QueryFullProcessImageName(process, 0, text, ref length)) return null;
            string path = text.ToString();
            // App Store kiểu cũ nằm trong một khung chung; mã thật ghi trên cửa sổ.
            if (Path.GetFileName(path).Equals("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
                return GetWindowAppId(hwnd) is { Length: > 0 } id ? new AppIdentity(id, true) : null;
            return new AppIdentity(path, false);
        }
        finally
        {
            CloseHandle(process);
        }
    }

    private static string? GetWindowAppId(IntPtr hwnd)
    {
        Guid id = typeof(IPropertyStore).GUID;
        if (SHGetPropertyStoreForWindow(hwnd, ref id, out IPropertyStore? store) != 0 || store is null) return null;
        try
        {
            var key = new PROPERTYKEY { Format = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = 5 };
            if (store.GetValue(ref key, out PROPVARIANT value) != 0) return null;
            const ushort unicodeString = 31;
            string? result = value.Type == unicodeString ? Marshal.PtrToStringUni(value.Pointer) : null;
            PropVariantClear(ref value);
            return result;
        }
        finally
        {
            Marshal.ReleaseComObject(store);
        }
    }

    private static string GetTitle(IntPtr hwnd)
    {
        var title = new StringBuilder(GetWindowTextLength(hwnd) + 1);
        GetWindowText(hwnd, title, title.Capacity);
        return title.ToString();
    }

    private delegate bool EnumWindowsCallback(IntPtr hwnd, IntPtr parameter);

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct PROPERTYKEY { public Guid Format; public uint Id; }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROPVARIANT
    {
        public ushort Type; public ushort Reserved1; public ushort Reserved2; public ushort Reserved3;
        public IntPtr Pointer; public IntPtr Extra;
    }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PROPERTYKEY key);
        [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT value);
    }

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsCallback callback, IntPtr parameter);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr hwnd, int command);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "GetWindowTextLengthW")] private static extern int GetWindowTextLength(IntPtr hwnd);
    [DllImport("user32.dll", EntryPoint = "GetWindowTextW", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int maxCount);
    [DllImport("user32.dll", EntryPoint = "PostMessageW")]
    private static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetApplicationUserModelId(IntPtr process, ref int length, StringBuilder id);
    [DllImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder path, ref int length);
    [DllImport("shell32.dll")]
    private static extern int SHGetPropertyStoreForWindow(IntPtr hwnd, ref Guid id, out IPropertyStore? store);
    [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PROPVARIANT value);
}
