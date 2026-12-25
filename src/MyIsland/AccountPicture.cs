using System.IO;
using System.Security.Principal;
using Microsoft.Win32;

namespace MyIsland;

/// <summary>Ảnh đại diện của tài khoản Windows đang đăng nhập.</summary>
public static class AccountPicture
{
    /// <summary>Đường dẫn tới ảnh lớn nhất, hoặc null khi người dùng chưa đặt ảnh.</summary>
    public static string? Find()
    {
        string? user = WindowsIdentity.GetCurrent().User?.Value;
        if (user is null) return null;
        using RegistryKey? key = Registry.LocalMachine.OpenSubKey(
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\AccountPicture\Users\" + user);
        if (key is null) return null;
        return key.GetValueNames()
            .Where(name => name.StartsWith("Image", StringComparison.OrdinalIgnoreCase) && int.TryParse(name[5..], out _))
            .OrderByDescending(name => int.Parse(name[5..]))
            .Select(name => key.GetValue(name) as string)
            .FirstOrDefault(File.Exists);
    }
}
