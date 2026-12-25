using System.Runtime.InteropServices;

namespace MyIsland;

/// <summary>
/// Độ sáng màn hình: laptop qua WMI, màn hình rời qua DDC/CI. Các lệnh này chậm nên chạy ở luồng nền.
/// </summary>
public static class Brightness
{
    /// <summary>Mức 0..100, hoặc null khi màn hình không cho chỉnh.</summary>
    public static Task<int?> GetAsync() => Task.Run(() => GetLaptop() ?? GetExternal());

    public static Task SetAsync(int percent) => Task.Run(() =>
    {
        if (!SetLaptop(percent)) SetExternal(percent);
    });

    private static int? GetLaptop()
    {
        try
        {
            foreach (dynamic monitor in Query("SELECT CurrentBrightness FROM WmiMonitorBrightness"))
                return (int)monitor.CurrentBrightness;
        }
        catch (Exception ex) when (ex is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            // Máy bàn không có lớp WMI này.
        }
        return null;
    }

    private static bool SetLaptop(int percent)
    {
        bool done = false;
        try
        {
            foreach (dynamic monitor in Query("SELECT * FROM WmiMonitorBrightnessMethods"))
            {
                monitor.WmiSetBrightness(0, (byte)percent);
                done = true;
            }
        }
        catch (Exception ex) when (ex is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            // Như trên: chuyển sang DDC/CI.
        }
        return done;
    }

    private static dynamic Query(string query)
    {
        dynamic wmi = Marshal.BindToMoniker(@"winmgmts:\\.\root\wmi");
        return wmi.ExecQuery(query);
    }

    private static int? GetExternal()
    {
        int? result = null;
        ForPrimaryMonitor(monitor =>
        {
            if (GetMonitorBrightness(monitor, out uint min, out uint current, out uint max) && max > min)
                result = (int)Math.Round((current - min) * 100.0 / (max - min));
        });
        return result;
    }

    private static void SetExternal(int percent) => ForPrimaryMonitor(monitor =>
    {
        if (GetMonitorBrightness(monitor, out uint min, out _, out uint max) && max > min)
            SetMonitorBrightness(monitor, min + (uint)Math.Round((max - min) * percent / 100.0));
    });

    private static void ForPrimaryMonitor(Action<IntPtr> action)
    {
        IntPtr handle = MonitorFromWindow(IntPtr.Zero, 1);
        if (!GetNumberOfPhysicalMonitorsFromHMONITOR(handle, out uint count) || count == 0) return;
        var monitors = new PHYSICAL_MONITOR[count];
        if (!GetPhysicalMonitorsFromHMONITOR(handle, count, monitors)) return;
        try
        {
            action(monitors[0].Handle);
        }
        finally
        {
            DestroyPhysicalMonitors(count, monitors);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
    private struct PHYSICAL_MONITOR
    {
        public IntPtr Handle;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
    }

    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("dxva2.dll")] private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr monitor, out uint count);
    [DllImport("dxva2.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr monitor, uint count, [Out] PHYSICAL_MONITOR[] monitors);
    [DllImport("dxva2.dll", CharSet = CharSet.Unicode)]
    private static extern bool DestroyPhysicalMonitors(uint count, [In] PHYSICAL_MONITOR[] monitors);
    [DllImport("dxva2.dll")]
    private static extern bool GetMonitorBrightness(IntPtr monitor, out uint min, out uint current, out uint max);
    [DllImport("dxva2.dll")] private static extern bool SetMonitorBrightness(IntPtr monitor, uint value);
}
