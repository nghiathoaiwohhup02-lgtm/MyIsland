using System.Windows;
using Forms = System.Windows.Forms;

namespace MyIsland;

public partial class App : Application
{
    private Mutex? _singleInstance;
    private Forms.NotifyIcon? _tray;
    private IslandWindow? _island;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstance = new Mutex(false, @"Local\MyIsland.SingleInstance");
        if (!ReplaceRunningInstance(_singleInstance))
        {
            MessageBox.Show("Bản MyIsland đang chạy chưa thoát được. Hãy bấm chuột phải biểu tượng MyIsland ở khay hệ thống, "
                + "chọn Thoát rồi mở lại.", "MyIsland", MessageBoxButton.OK, MessageBoxImage.Warning);
            Shutdown();
            return;
        }

        // Ghi lại lỗi rồi để app dừng, không nuốt lỗi.
        DispatcherUnhandledException += (_, args) => Storage.Log(args.Exception);

        _island = new IslandWindow();
        _island.Show();
        CreateTrayIcon();
    }

    public static string Version =>
        typeof(App).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "";

    // Mở bản mới thì bản đang chạy tự lưu và thoát, để người dùng không phải tắt tay.
    private static bool ReplaceRunningInstance(Mutex mutex)
    {
        try
        {
            if (mutex.WaitOne(0)) return true;
            Native.CloseOtherIslands();
            return mutex.WaitOne(TimeSpan.FromSeconds(10));
        }
        catch (AbandonedMutexException)
        {
            return true; // Bản cũ đã thoát mà không trả khóa; khóa giờ thuộc về bản này.
        }
    }

    private void CreateTrayIcon()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(new Forms.ToolStripMenuItem($"MyIsland {Version}") { Enabled = false });
        menu.Items.Add("Ẩn/hiện đảo", null, (_, _) => _island?.ToggleUserHidden());
        var captures = new Forms.ToolStripMenuItem("Hiện đảo trong ảnh chụp màn hình")
        {
            CheckOnClick = true,
            Checked = _island!.VisibleInCaptures,
        };
        captures.CheckedChanged += (_, _) => _island!.VisibleInCaptures = captures.Checked;
        menu.Items.Add(captures);
        menu.Items.Add("Thoát", null, (_, _) => Shutdown());

        _tray = new Forms.NotifyIcon
        {
            Icon = System.Drawing.SystemIcons.Application,
            Text = $"MyIsland {Version}",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _tray.DoubleClick += (_, _) => _island?.ToggleUserHidden();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        _island?.SaveNotes();
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _island?.SaveNotes();
        _tray?.Dispose();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}
