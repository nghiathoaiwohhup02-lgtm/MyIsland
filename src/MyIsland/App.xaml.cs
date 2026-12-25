using System.Windows;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace MyIsland;

public partial class App : Application
{
    private readonly Updater _updater = new();
    private readonly DispatcherTimer _updateTimer = new();
    private Mutex? _singleInstance;
    private Forms.NotifyIcon? _tray;
    private IslandWindow? _island;
    private DockWindow? _dock;
    private Forms.ToolStripMenuItem? _dockMenu;
    private Forms.ToolStripMenuItem? _updateMenu;
    private Version? _announced;

    public static string Version =>
        typeof(App).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "";

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Ghi lại lỗi rồi để app dừng, không nuốt lỗi.
        DispatcherUnhandledException += (_, args) => Storage.Log(args.Exception);

        bool uninstall = e.Args.Contains("--uninstall");
        bool deleteData = false;
        if (uninstall && !e.Args.Contains("--quiet"))
        {
            if (Installer.ConfirmUninstall() is not { } answer)
            {
                Shutdown();
                return;
            }
            deleteData = answer;
        }
        bool install = !uninstall && Installer.ShouldInstall(requested: e.Args.Contains("--install"));

        _singleInstance = new Mutex(false, @"Local\MyIsland.SingleInstance");
        if (!ReplaceRunningInstance(_singleInstance))
        {
            MessageBox.Show("Bản MyIsland đang chạy chưa thoát được. Hãy bấm chuột phải biểu tượng MyIsland ở khay hệ thống, "
                + "chọn Thoát rồi thử lại.", "MyIsland", MessageBoxButton.OK, MessageBoxImage.Warning);
            Shutdown();
            return;
        }

        if (uninstall)
        {
            Installer.Uninstall(deleteData);
            Shutdown();
            return;
        }
        if (install)
        {
            Installer.Install();
            Shutdown();
            return;
        }

        _island = new IslandWindow();
        _island.Show();
        CreateTrayIcon();
        _island.UseDock ??= MessageBox.Show(
            "Dùng dock kính mờ thay taskbar Windows?\n\nTaskbar chỉ được ẩn đi, và hiện lại khi bạn tắt dock hoặc thoát MyIsland. "
            + "Bạn đổi lại lúc nào cũng được ở menu chuột phải của dock.",
            "MyIsland", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
        SetDock(_island.UseDock.Value);
        if (Installer.IsRunningInstalled) StartUpdateChecks();
    }

    private void SetDock(bool enabled)
    {
        if (_island!.UseDock != enabled) _island.UseDock = enabled;
        _dockMenu!.Checked = enabled;
        if (enabled == _dock is not null) return;
        if (enabled)
        {
            _dock = new DockWindow(_island);
            _dock.TurnOffRequested += () => SetDock(false);
            _dock.Show();
        }
        else
        {
            _dock!.Close();
            _dock = null;
        }
    }

    // Mở bản mới thì bản đang chạy tự lưu và thoát, để người dùng không phải tắt tay.
    private static bool ReplaceRunningInstance(Mutex mutex)
    {
        try
        {
            if (mutex.WaitOne(0)) return true;
            Native.CloseOtherIslands();
            return mutex.WaitOne(TimeSpan.FromSeconds(15));
        }
        catch (AbandonedMutexException)
        {
            return true; // Bản cũ đã thoát mà không trả khóa; khóa giờ thuộc về bản này.
        }
    }

    private void StartUpdateChecks()
    {
        bool first = true;
        _updateTimer.Interval = _updater.FirstCheck;
        _updateTimer.Tick += async (_, _) =>
        {
            _updateTimer.Stop();
            UpdateResult result = await _updater.CheckAsync();
            if (result == UpdateResult.Ready) AnnounceUpdate();
            else if (result == UpdateResult.UpToDate && first) Updater.CleanUp();
            first = false;
            _updateTimer.Interval = Updater.Interval;
            _updateTimer.Start();
        };
        _updateTimer.Start();
    }

    // Mỗi bản chỉ báo một lần; nút Cập nhật thì ở lại trên đảo tới khi được bấm.
    private void AnnounceUpdate()
    {
        if (_updater.ReadyVersion is not { } version || version == _announced) return;
        _announced = version;
        _island!.ShowUpdate(version.ToString());
        _updateMenu!.Text = $"Cập nhật lên {version}";
        _tray!.ShowBalloonTip(10_000, $"Có bản MyIsland {version}",
            "Bấm vào đây để cập nhật. Dữ liệu của bạn được giữ nguyên.", Forms.ToolTipIcon.Info);
    }

    private async Task CheckForUpdateNowAsync()
    {
        if (_updater.ReadyVersion is not null)
        {
            _updater.Apply();
            return;
        }
        if (!Installer.IsRunningInstalled)
        {
            _island?.ShowMessage("Cần cài app thì mới tự cập nhật được");
            return;
        }
        _island?.ShowMessage("Đang tìm bản mới...");
        UpdateResult result = await _updater.CheckAsync();
        if (result == UpdateResult.Ready) AnnounceUpdate();
        else _island?.ShowMessage(result switch
        {
            UpdateResult.UpToDate => $"Đang dùng bản mới nhất ({Version})",
            UpdateResult.NoRelease => "Chưa có bản phát hành công khai",
            _ => "Không kiểm tra được, hãy thử lại sau",
        });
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
        captures.CheckedChanged += (_, _) =>
        {
            _island!.VisibleInCaptures = captures.Checked;
            if (_dock is not null) _dock.VisibleInCaptures = captures.Checked;
        };
        menu.Items.Add(captures);
        _dockMenu = new Forms.ToolStripMenuItem("Dùng dock thay taskbar");
        _dockMenu.Click += (_, _) => SetDock(_dock is null);
        menu.Items.Add(_dockMenu);
        _updateMenu = new Forms.ToolStripMenuItem("Kiểm tra bản mới");
        _updateMenu.Click += async (_, _) => await CheckForUpdateNowAsync();
        menu.Items.Add(_updateMenu);
        _island.UpdateRequested += _updater.Apply;
        if (Installer.IsRunningInstalled) menu.Items.Add("Gỡ cài đặt...", null, (_, _) => Uninstall());
        menu.Items.Add("Thoát", null, (_, _) => Shutdown());

        _tray = new Forms.NotifyIcon
        {
            Icon = System.Drawing.SystemIcons.Application,
            Text = $"MyIsland {Version}",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _tray.BalloonTipClicked += (_, _) => _updater.Apply();
        _tray.DoubleClick += (_, _) => _island?.ToggleUserHidden();
    }

    private void Uninstall()
    {
        if (Installer.ConfirmUninstall() is not { } deleteData) return;
        _island!.SaveNotes();
        Installer.Uninstall(deleteData);
        Shutdown();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        _island?.SaveNotes();
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _island?.SaveNotes();
        if (_dock is not null) Taskbar.Show();
        _tray?.Dispose();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}
