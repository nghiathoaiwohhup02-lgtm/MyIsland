using System.Runtime.InteropServices;

namespace MyIsland;

/// <summary>Âm lượng của loa đang dùng, qua Windows Core Audio.</summary>
public static class AudioVolume
{
    /// <summary>Mức 0..1 và trạng thái tắt tiếng; null khi máy không có loa.</summary>
    public static (float Level, bool Muted)? Get() => Use(volume =>
    {
        Marshal.ThrowExceptionForHR(volume.GetMasterVolumeLevelScalar(out float level));
        Marshal.ThrowExceptionForHR(volume.GetMute(out bool muted));
        return ((float, bool)?)(level, muted);
    });

    public static void SetLevel(float level) => Use(volume =>
    {
        volume.SetMasterVolumeLevelScalar(Math.Clamp(level, 0, 1), IntPtr.Zero);
        return true;
    });

    public static void SetMuted(bool muted) => Use(volume =>
    {
        volume.SetMute(muted, IntPtr.Zero);
        return true;
    });

    // Lấy lại thiết bị mỗi lần, vì người dùng có thể đổi loa hay cắm tai nghe bất cứ lúc nào.
    private static T? Use<T>(Func<IAudioEndpointVolume, T> action)
    {
        object? enumerator = null, endpoint = null;
        IMMDevice? device = null;
        try
        {
            enumerator = new MMDeviceEnumerator();
            if (((IMMDeviceEnumerator)enumerator).GetDefaultAudioEndpoint(0, 1, out device) != 0 || device is null)
                return default;
            Guid id = typeof(IAudioEndpointVolume).GUID;
            if (device.Activate(ref id, 1, IntPtr.Zero, out endpoint) != 0 || endpoint is null) return default;
            return action((IAudioEndpointVolume)endpoint);
        }
        catch (COMException)
        {
            // Thiết bị vừa bị rút ra.
            return default;
        }
        finally
        {
            if (endpoint is not null) Marshal.ReleaseComObject(endpoint);
            if (device is not null) Marshal.ReleaseComObject(device);
            if (enumerator is not null) Marshal.ReleaseComObject(enumerator);
        }
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int state, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice? device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig]
        int Activate(ref Guid id, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object? instance);
    }

    // Thứ tự các hàm phải khớp với Windows, kể cả những hàm không dùng tới.
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out int count);
        [PreserveSig] int SetMasterVolumeLevel(float level, IntPtr context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, IntPtr context);
        [PreserveSig] int GetMasterVolumeLevel(out float level);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float level, IntPtr context);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, IntPtr context);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float level);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, IntPtr context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
    }
}
