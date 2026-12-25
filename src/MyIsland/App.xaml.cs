using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace MyIsland;

public partial class App : Application
{
    private readonly Updater _updater = new();
    private readonly DispatcherTimer _updateTimer = new();
    private Mutex? _singleInstance;
    private Forms.NotifyIcon? _tray;
    private PanelWindow? _panel;
    private DockManager? _dock;
    private ToastWindow? _toast;
    private Forms.ToolStripMenuItem? _capturesMenu;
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

        // WPF mặc định chỉ nhắm 60 khung hình mỗi giây; cho mọi chuyển động theo kịp màn hình 120/144 Hz.
        Timeline.DesiredFrameRateProperty.OverrideMetadata(typeof(Timeline),
            new FrameworkPropertyMetadata(ScreenInfo.MaxRefreshRate()));
        _panel = new PanelWindow { DefaultAnchor = AnchorAtCursor };
        _toast = new ToastWindow { Anchor = AnchorAtCursor, VisibleInCaptures = _panel.VisibleInCaptures };
        _panel.Notified += (glyph, text) => ShowToast(glyph, text, seconds: 10);
        _panel.UpdateRequested += ApplyUpdate;
        _panel.TrayRequested += () => _ = _dock?.ToggleTrayAsync(AnchorAtCursor());
        _panel.Start();
        CreateTrayIcon();
        _panel.UseDock ??= MessageBox.Show(
            "Dùng dock kiểu Mac thay taskbar Windows?\n\nTaskbar chỉ được ẩn đi, và hiện lại khi bạn tắt dock hoặc thoát MyIsland. "
            + "Bạn đổi lại lúc nào cũng được ở menu chuột phải của dock.",
            "MyIsland", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
        SetDock(_panel.UseDock.Value);
        ShowToast("\uE73E", _dock is null
            ? $"MyIsland {Version} đã sẵn sàng" : $"MyIsland {Version} đã sẵn sàng, chạm chuột vào mép dưới để mở dock", seconds: 5);
        if (Installer.IsRunningInstalled) StartUpdateChecks();
    }

    private PanelAnchor AnchorAtCursor()
    {
        if (_dock?.AnchorAtCursor() is { } anchor) return anchor;
        ScreenInfo screen = ScreenInfo.AtCursor();
        return new PanelAnchor(screen, screen.Bounds.Left + screen.Bounds.Width / 2.0, screen.WorkArea.Bottom);
    }

    public void ShowToast(string glyph, string text, double seconds = 4, Action? clicked = null) =>
        _toast?.Show(glyph, text, seconds, clicked);

    public void SetVisibleInCaptures(bool visible)
    {
        _panel!.VisibleInCaptures = _toast!.VisibleInCaptures = _capturesMenu!.Checked = visible;
        if (_dock is not null) _dock.VisibleInCaptures = visible;
    }

    public void ApplyUpdate()
    {
        ShowToast("\uE896", "Đang cập nhật MyIsland...", seconds: 20);
        _updater.Apply();
    }

    public void SetDock(bool enabled)
    {
        if (_panel!.UseDock != enabled) _panel.UseDock = enabled;
        _dockMenu!.Checked = enabled;
        if (enabled == _dock is not null) return;
        if (enabled)
        {
            _dock = new DockManager(_panel);
            _dock.Start();
            if (_updater.ReadyVersion is { } version) _dock.ShowUpdate(version.ToString());
        }
        else
        {
            DockManager closing = _dock!;
            _dock = null;
            closing.Stop();
            ShowToast("\uE946", "Đã trả lại taskbar. Mở MyIsland bằng biểu tượng ở khay hệ thống", seconds: 8);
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
        _panel!.ShowUpdate(version.ToString());
        _dock?.ShowUpdate(version.ToString());
        ShowToast("\uE896", $"Có bản MyIsland {version}. Bấm vào đây để cập nhật", seconds: 15, ApplyUpdate);
        _updateMenu!.Text = $"Cập nhật lên {version}";
        _tray!.ShowBalloonTip(10_000, $"Có bản MyIsland {version}",
            "Bấm vào đây để cập nhật. Dữ liệu của bạn được giữ nguyên.", Forms.ToolTipIcon.Info);
    }

    public async Task CheckForUpdateNowAsync()
    {
        if (_updater.ReadyVersion is not null)
        {
            ApplyUpdate();
            return;
        }
        if (!Installer.IsRunningInstalled)
        {
            ShowToast("\uE946", "Cần cài app thì mới tự cập nhật được");
            return;
        }
        ShowToast("\uE946", "Đang tìm bản mới...");
        void Report(Version version) => ShowToast("\uE896", $"Đang tải MyIsland {version}, xong sẽ báo...", seconds: 120);
        _updater.Downloading += Report;
        UpdateResult result = await _updater.CheckAsync();
        _updater.Downloading -= Report;
        if (result == UpdateResult.Ready) AnnounceUpdate();
        else ShowToast("\uE946", result switch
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
        menu.Items.Add("Mở MyIsland", null, (_, _) => _panel?.Open(PanelTab.Controls));
        _capturesMenu = new Forms.ToolStripMenuItem("Hiện dock trong ảnh chụp màn hình") { Checked = _panel!.VisibleInCaptures };
        _capturesMenu.Click += (_, _) => SetVisibleInCaptures(!_panel!.VisibleInCaptures);
        menu.Items.Add(_capturesMenu);
        _dockMenu = new Forms.ToolStripMenuItem("Dùng dock thay taskbar");
        _dockMenu.Click += (_, _) => SetDock(_dock is null);
        menu.Items.Add(_dockMenu);
        _updateMenu = new Forms.ToolStripMenuItem("Kiểm tra bản mới");
        _updateMenu.Click += async (_, _) => await CheckForUpdateNowAsync();
        menu.Items.Add(_updateMenu);
        if (Installer.IsRunningInstalled) menu.Items.Add("Gỡ cài đặt...", null, (_, _) => Uninstall());
        menu.Items.Add("Thoát", null, (_, _) => Shutdown());

        _tray = new Forms.NotifyIcon
        {
            Icon = LoadIcon(),
            Text = $"MyIsland {Version}",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _tray.BalloonTipClicked += (_, _) => ApplyUpdate();
        _tray.DoubleClick += (_, _) => _panel?.Open(PanelTab.Controls);
    }

    private static System.Drawing.Icon LoadIcon()
    {
        using System.IO.Stream file = GetResourceStream(new Uri("pack://application:,,,/app.ico")).Stream;
        return new System.Drawing.Icon(file, Forms.SystemInformation.SmallIconSize);
    }

    public void Uninstall()
    {
        if (Installer.ConfirmUninstall() is not { } deleteData) return;
        Installer.Uninstall(deleteData);
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_dock is not null)
        {
            Taskbar.Show();
            Taskbar.ReturnSpace();
        }
        _tray?.Dispose();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}
