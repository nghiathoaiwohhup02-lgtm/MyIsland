using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace MyIsland;

/// <summary>Cài và gỡ app cho riêng người dùng hiện tại, không cần quyền quản trị.</summary>
public static class Installer
{
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\MyIsland";

    private const string StartupKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private static readonly string LocalData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static readonly string InstallFolder = Path.Combine(LocalData, "Programs", "MyIsland");
    private static readonly string InstalledExe = Path.Combine(InstallFolder, "MyIsland.exe");
    private static readonly string Shortcut = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Programs), "MyIsland.lnk");

    public static string UpdateFolder { get; } = Path.Combine(LocalData, "MyIsland", "updates");

    public static bool IsRunningInstalled =>
        string.Equals(Environment.ProcessPath, InstalledExe, StringComparison.OrdinalIgnoreCase);

    /// <summary>Tự mở khi đăng nhập Windows. Chỉ dùng cho bản đã cài.</summary>
    public static bool StartsWithWindows
    {
        get
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(StartupKey);
            return key?.GetValue("MyIsland") is not null;
        }
        set
        {
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(StartupKey);
            if (value) key.SetValue("MyIsland", $"\"{InstalledExe}\"");
            else key.DeleteValue("MyIsland", throwOnMissingValue: false);
        }
    }

    // Chạy bằng "dotnet run" thì có file .dll nằm cạnh; khi đó không cài đặt gì.
    private static bool IsDevelopmentBuild => File.Exists(Path.Combine(AppContext.BaseDirectory, "MyIsland.dll"));

    /// <summary>Có nên cài bản đang chạy không; hỏi người dùng nếu máy chưa cài bản nào.</summary>
    public static bool ShouldInstall(bool requested)
    {
        if (IsRunningInstalled || IsDevelopmentBuild) return false;
        if (requested) return true;
        if (!File.Exists(InstalledExe))
        {
            return MessageBox.Show(
                "Cài MyIsland vào máy?\n\nCó: app có trong menu Start, tự cập nhật, và gỡ được trong Cài đặt Windows.\n"
                + "Không: chỉ chạy lần này, không cài gì.",
                "MyIsland", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
        }
        if (InstalledVersion() <= CurrentVersion) return true;
        return MessageBox.Show(
            $"Máy đang có bản {InstalledVersion()} mới hơn bản {App.Version} này. Vẫn thay bằng bản cũ hơn?",
            "MyIsland", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
    }

    /// <summary>Chép app vào máy rồi mở bản đã cài. Gọi khi không còn bản nào khác đang chạy.</summary>
    public static void Install()
    {
        Directory.CreateDirectory(InstallFolder);
        string temp = InstalledExe + ".new";
        // Chỉ chép nội dung, như mọi trình cài đặt, để bản đã cài không bị hỏi lại mỗi lần mở.
        using (FileStream source = File.OpenRead(Environment.ProcessPath!))
        using (FileStream target = File.Create(temp))
            source.CopyTo(target);
        // Bản cũ có thể cần thêm chút thời gian để nhả file.
        Retry(() => File.Move(temp, InstalledExe, overwrite: true));

        CreateShortcut();
        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(UninstallKey))
        {
            key.SetValue("DisplayName", "MyIsland");
            key.SetValue("DisplayVersion", App.Version);
            key.SetValue("DisplayIcon", InstalledExe);
            key.SetValue("InstallLocation", InstallFolder);
            key.SetValue("UninstallString", $"\"{InstalledExe}\" --uninstall");
            key.SetValue("QuietUninstallString", $"\"{InstalledExe}\" --uninstall --quiet");
            key.SetValue("EstimatedSize", (int)(new FileInfo(InstalledExe).Length / 1024));
            key.SetValue("NoModify", 1);
            key.SetValue("NoRepair", 1);
        }
        Process.Start(new ProcessStartInfo(InstalledExe) { WorkingDirectory = InstallFolder })?.Dispose();
    }

    /// <summary>Hỏi xác nhận gỡ; null là người dùng đổi ý, true là xóa cả dữ liệu.</summary>
    public static bool? ConfirmUninstall()
    {
        if (MessageBox.Show("Gỡ MyIsland khỏi máy?", "MyIsland", MessageBoxButton.OKCancel, MessageBoxImage.Question)
            != MessageBoxResult.OK) return null;
        return MessageBox.Show(
            "Giữ lại dữ liệu đã lưu (việc cần làm, ghi chú cũ, thiết lập) cho lần cài sau?\n\nChọn Không để xóa hết, không lấy lại được.",
            "MyIsland", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes) == MessageBoxResult.No;
    }

    public static void Uninstall(bool deleteData)
    {
        File.Delete(Shortcut);
        StartsWithWindows = false;
        Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);
        DeleteFolder(Path.Combine(LocalData, "MyIsland"));
        if (deleteData) DeleteFolder(Storage.Folder);

        // App không tự xóa được file đang chạy của mình, nên nhờ cmd xóa sau khi app thoát.
        string cache = Path.Combine(Path.GetTempPath(), ".net", "MyIsland");
        string command = $"for /l %i in (1,1,20) do @(if exist \"{InstalledExe}\" del /f /q \"{InstalledExe}\" "
            + $"& rd /s /q \"{cache}\" & rd \"{InstallFolder}\" & if not exist \"{InstallFolder}\" exit "
            + "& ping -n 2 127.0.0.1) >nul 2>nul";
        Process.Start(new ProcessStartInfo("cmd.exe", $"/d /c \"{command}\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            WorkingDirectory = Path.GetTempPath(),
        })?.Dispose();
    }

    private static Version CurrentVersion => typeof(App).Assembly.GetName().Version!;

    private static Version InstalledVersion() =>
        System.Version.TryParse(FileVersionInfo.GetVersionInfo(InstalledExe).FileVersion, out Version? version)
            ? version : new Version(0, 0);

    private static void CreateShortcut()
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", throwOnError: true)!)!;
        dynamic link = shell.CreateShortcut(Shortcut);
        link.TargetPath = InstalledExe;
        link.WorkingDirectory = InstallFolder;
        link.Save();
    }

    private static void DeleteFolder(string path)
    {
        if (Directory.Exists(path)) Retry(() => Directory.Delete(path, recursive: true));
    }

    private static void Retry(Action action)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                action();
                return;
            }
            catch (Exception ex) when (attempt < 40 && (ex is IOException or UnauthorizedAccessException))
            {
                Thread.Sleep(250);
            }
        }
    }
}
