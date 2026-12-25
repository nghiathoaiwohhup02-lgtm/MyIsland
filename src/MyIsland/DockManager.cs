using System.Drawing;
using System.Windows.Threading;
using Microsoft.Win32;

namespace MyIsland;

/// <summary>Giữ một dock trên mỗi màn hình và lo phần taskbar Windows chung cho tất cả.</summary>
public sealed class DockManager
{
    private readonly PanelWindow _panel;
    private readonly DockItems _items = new();
    private readonly List<DockWindow> _docks = [];
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private readonly DispatcherTimer _rebuild = new() { Interval = TimeSpan.FromMilliseconds(700) };
    private DateTime _peekUntil;
    private bool _peeking;
    private bool _busy;
    private bool _dirty = true;
    private int _ticks;
    private WindowWatcher? _watcher;
    private string? _update;

    public DockManager(PanelWindow panel)
    {
        _panel = panel;
        _timer.Tick += async (_, _) => await UpdateAsync();
        _rebuild.Tick += (_, _) =>
        {
            _rebuild.Stop();
            if (_timer.IsEnabled) CreateDocks();
        };
    }

    public bool VisibleInCaptures
    {
        set => _docks.ForEach(d => d.VisibleInCaptures = value);
    }

    public void Start()
    {
        Taskbar.StartGuard();
        Taskbar.Hide();
        Taskbar.FreeSpace();
        CreateDocks();
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        _watcher = new WindowWatcher(() => _dirty = true);
        _timer.Start();
    }

    public void Stop()
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _watcher?.Dispose();
        _timer.Stop();
        _rebuild.Stop();
        CloseDocks();
        Taskbar.Show();
        Taskbar.ReturnSpace();
    }

    public void ShowUpdate(string version)
    {
        _update = version;
        _docks.ForEach(d => d.ShowUpdate(version));
    }

    public void UpdateStartIcon()
    {
        var icon = TileArt.Start();
        _docks.ForEach(d => d.UpdateStartIcon(icon));
    }

    /// <summary>Chỗ bung bảng khi mở bằng phím tắt: màn hình đang có chuột.</summary>
    public PanelAnchor? AnchorAtCursor()
    {
        Rectangle bounds = ScreenInfo.AtCursor().Bounds;
        return _docks.Find(d => d.Screen.Bounds == bounds)?.CenterAnchor;
    }

    /// <summary>Mở hoặc đóng bảng biểu tượng ẩn của Windows ngay trên dock.</summary>
    public async Task ToggleTrayAsync(PanelAnchor anchor)
    {
        if (_peeking) return; // Đang mở dở.
        if (TrayFlyout.IsOpen)
        {
            TrayFlyout.Close();
            return;
        }
        _panel.ClosePanel();
        _peeking = true;
        _peekUntil = DateTime.UtcNow.AddSeconds(5);
        bool opened = await Task.Run(() => TrayFlyout.Open(anchor));
        _peeking = false;
        _dirty = true;
        if (!opened) ShowTaskbar();
    }

    /// <summary>Cách dự phòng khi Windows không mở được bảng: tạm hiện taskbar chính để dùng khay hệ thống.</summary>
    private void ShowTaskbar()
    {
        _peekUntil = DateTime.UtcNow.AddSeconds(5);
        _peeking = true;
        _panel.ClosePanel();
        _docks.Find(d => d.Screen.IsPrimary)?.Hide();
        Taskbar.Show(mainOnly: true);
    }

    // Windows báo vài lần liên tiếp khi cắm màn hình; chờ yên rồi mới dựng lại.
    private void OnDisplaySettingsChanged(object? sender, EventArgs e) => RebuildSoon();

    public void RebuildSoon() => _rebuild.Dispatcher.InvokeAsync(() =>
    {
        _rebuild.Stop();
        _rebuild.Start();
    });

    private void CreateDocks()
    {
        CloseDocks();
        foreach (ScreenInfo screen in ScreenInfo.All()) _docks.Add(CreateDock(screen));
        _dirty = true;
    }

    private DockWindow CreateDock(ScreenInfo screen)
    {
        var dock = new DockWindow(this, screen, _items, _panel);
        if (_update is not null) dock.ShowUpdate(_update);
        dock.Show();
        return dock;
    }

    private void CloseDocks()
    {
        _docks.ForEach(d => d.Close());
        _docks.Clear();
    }

    private async Task UpdateAsync()
    {
        if (_busy) return;
        if (_peeking)
        {
            if (DateTime.UtcNow < _peekUntil) return;
            if (Taskbar.IsInUse())
            {
                _peekUntil = DateTime.UtcNow.AddSeconds(1); // Còn đang dùng khay hệ thống.
                return;
            }
            _peeking = false;
            _dirty = true;
        }

        TrayFlyout.ReturnFocusWhenClosed();

        // Windows báo khi có cửa sổ mở, đóng, phóng to; không có gì mới thì chỉ xem lại sau vài giây cho chắc.
        if (!_dirty && !_watcher!.ForegroundStateChanged() && ++_ticks % 10 != 0)
        {
            _docks.ForEach(d => d.Tick());
            return;
        }
        _dirty = false;
        _busy = true;
        try
        {
            // Hỏi Windows về mọi cửa sổ ở luồng nền, để chuyển động trên dock không bị khựng.
            Rectangle[] screens = [.. _docks.Select(d => d.Screen.Bounds)];
            var (windows, covers) = await Task.Run(() =>
            {
                // Windows tự hiện lại taskbar trong vài trường hợp (mở Start, Explorer khởi động lại).
                Taskbar.Hide();
                Taskbar.FreeSpace();
                return (AppWindows.GetAll(), screens.Select(AppWindows.CoverOf).ToArray());
            });
            if (_peeking)
            {
                // Người dùng vừa mở khay hệ thống trong lúc luồng nền đang ẩn taskbar: hiện lại cho họ.
                Taskbar.Show(mainOnly: true);
                return;
            }
            if (!_timer.IsEnabled) return;
            if (!_docks.Any(d => d.IsDragging)) _items.Update(windows);
            for (int i = 0; i < covers.Length && i < _docks.Count; i++)
                if (_docks[i].Screen.Bounds == screens[i]) _docks[i].Update(covers[i]);
        }
        finally
        {
            _busy = false;
        }
    }
}
