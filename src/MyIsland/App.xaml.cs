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

        _singleInstance = new Mutex(true, @"Local\MyIsland.SingleInstance", out bool isFirst);
        if (!isFirst)
        {
            Shutdown();
            return;
        }

        // Ghi lại lỗi rồi để app dừng, không nuốt lỗi.
        DispatcherUnhandledException += (_, args) => Storage.Log(args.Exception);

        _island = new IslandWindow();
        _island.Show();
        CreateTrayIcon();
    }

    private void CreateTrayIcon()
    {
        var menu = new Forms.ContextMenuStrip();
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
            Text = "MyIsland",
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
