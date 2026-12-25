using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;

namespace MyIsland;

/// <summary>Dock kiểu Mac ở mép dưới một màn hình.</summary>
public partial class DockWindow : Window
{
    private const double MaxIconSize = 50;
    private const double MaxScale = 1.6;
    private const double Padding_ = 9;
    private const double BottomGap = 6;
    private const double SlideDistance = 90;
    private const int EdgeTicks = 2;        // Chạm mép dưới bao lâu thì dock hiện (x 50 ms).
    private const int EdgeTicksDragging = 6;
    private const int AwayTicks = 8;        // Rời đi bao lâu thì dock ẩn.
    private const double WindowHeight = 164;
    private const double SettleTime = 0.055; // Giây; nhỏ hơn là icon phóng to nhanh hơn.
    private static readonly TimeSpan LaunchBounce = TimeSpan.FromSeconds(5);

    private readonly App _app = (App)Application.Current;
    private readonly PanelWindow _panel;
    private readonly DockManager _manager;
    private readonly DockItems _dock;
    private readonly GlassBackdrop _glass;
    private readonly Dictionary<DockItem, DockTile> _appTiles = [];
    private readonly Dictionary<DockTile, DateTime> _launching = [];
    private readonly DockTile _start, _search, _calendar, _clock, _notes, _music, _controls, _trash;
    private readonly DispatcherTimer _pointerTimer = new() { Interval = TimeSpan.FromMilliseconds(50) };

    private DockTile? _update;
    private IntPtr _hwnd;
    private DateTime _shownMinute;
    private TimeSpan _lastFrame;
    private Point _dragStart;
    private double? _dragPointer;
    private bool _pointerInside;
    private bool _dragging;
    private bool _rendering;
    private bool _menuOpen;
    private bool _covered;
    private bool _called;
    private bool _tucked;
    private bool _light;
    private bool _bubbleShown;
    private int _edgeTicks;
    private int _awayTicks;

    public DockWindow(DockManager manager, ScreenInfo screen, DockItems items, PanelWindow panel)
    {
        InitializeComponent();
        _manager = manager;
        Screen = screen;
        _dock = items;
        _panel = panel;
        _glass = new GlassBackdrop(Glass, blur: 2) { VisibleInCaptures = panel.VisibleInCaptures };

        _start = Tool("Menu Start", TileArt.Launcher(), _ => Native.PressWindowsKey());
        _search = Tool("Tìm kiếm", TileArt.Glyph("\uE721", "#6CD0FF", "#2A7DF0"), t => _panel.Toggle(PanelTab.Search, AnchorOf(t)));
        _calendar = Tool("Lịch", TileArt.Calendar(DateTime.Now), t => _panel.Toggle(PanelTab.Calendar, AnchorOf(t)));
        _clock = Tool("Đồng hồ", TileArt.Clock(DateTime.Now), t => _panel.Toggle(PanelTab.Widgets, AnchorOf(t)));
        _notes = Tool("Ghi chú", TileArt.Glyph("\uE70B", "#FFE071", "#F2AE00"), t => _panel.Toggle(PanelTab.Notes, AnchorOf(t)));
        _music = Tool("Nhạc", MusicIcon(), t => _panel.Toggle(PanelTab.Music, AnchorOf(t)));
        _controls = Tool("Điều khiển", TileArt.Glyph("\uE9E9", "#B9BEC7", "#6F757F"), t => _panel.Toggle(PanelTab.Controls, AnchorOf(t)));
        _trash = Tool("Thùng rác", TileArt.Trash(onLight: false), _ => Run(new ProcessStartInfo("explorer.exe", "shell:RecycleBinFolder"), "Thùng rác"));
        _trash.DragOver += OnTrashDragOver;
        _trash.Drop += OnTrashDrop;
        foreach (DockTile tool in (DockTile[])[_start, _search, _calendar, _clock, _notes, _music, _controls])
        {
            tool.DragOver += OnToolDragOver;
            tool.Drop += OnToolDrop;
        }

        _glass.LightChanged += UseColorsFor;
        _panel.NowPlayingChanged += UpdateMusic;
        _panel.OpenChanged += StartRendering;
        _dock.Items.CollectionChanged += OnItemsChanged;
        ArrangeTiles();
        UpdateMusic();
        _pointerTimer.Tick += (_, _) => TrackPointer();
    }

    public bool VisibleInCaptures
    {
        set => _glass.VisibleInCaptures = value;
    }

    public ScreenInfo Screen { get; }
    public bool IsDragging => _dragging;

    // Mép trên của thanh dock khi không icon nào phóng to, theo pixel thật.
    private double BarTop => Screen.Bounds.Bottom - (BottomGap + Strip.IconSize + DockTile.DotSpace + Padding_) * Screen.Scale;

    /// <summary>Bung bảng ở giữa màn hình này.</summary>
    public PanelAnchor CenterAnchor => new(Screen, Screen.Bounds.Left + Screen.Bounds.Width / 2.0, BarTop);

    private PanelAnchor AnchorOf(DockTile tile) => new(Screen, tile.PointToScreen(new Point(tile.ActualWidth / 2, 0)).X, BarTop);

    public void ShowUpdate(string version)
    {
        ImageSource icon = TileArt.WithBadge(TileArt.Glyph("\uE896", "#5CC1FF", "#0B62EA"), "1");
        _update = Tool($"Cập nhật lên MyIsland {version}", icon, _ => _app.ApplyUpdate());
        ArrangeTiles();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        Native.HideFromAltTab(_hwnd);
        Native.SetNoActivate(_hwnd, true);
        Place();
        _glass.Start(_hwnd);
    }

    protected override void OnClosed(EventArgs e)
    {
        _pointerTimer.Stop();
        _glass.Stop();
        _dock.Items.CollectionChanged -= OnItemsChanged;
        foreach (DockTile tile in _appTiles.Values) Detach(tile);
        StopRendering();
        _panel.NowPlayingChanged -= UpdateMusic;
        _panel.OpenChanged -= StartRendering;
        base.OnClosed(e);
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        Native.SetNoActivate(_hwnd, true);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Dispatcher.InvokeAsync(Place); // WPF vừa tự đổi cỡ cửa sổ theo màn hình mới.
    }

    // Cửa sổ chỉ rộng vừa đủ cho dock lúc nở hết cỡ, để mỗi khung hình phải vẽ ít hơn.
    private void Place()
    {
        if (_hwnd == IntPtr.Zero) return;
        double screenWidth = Screen.Bounds.Width / Screen.Scale;
        double width = Math.Min(screenWidth, Math.Ceiling((Strip.RestWidth + 260) / 100) * 100);
        double pixelWidth = width * Screen.Scale, pixelHeight = WindowHeight * Screen.Scale;
        Native.Place(_hwnd, Screen.Bounds.Left + (Screen.Bounds.Width - pixelWidth) / 2, Screen.Bounds.Bottom - pixelHeight,
            pixelWidth, pixelHeight);
    }

    // ---------------- Các icon

    private int IconPixels => (int)Math.Ceiling(MaxIconSize * MaxScale * Screen.Scale);

    private DockTile Tool(string label, ImageSource icon, Action<DockTile> clicked)
    {
        var tile = new DockTile(label, icon, IconPixels);
        tile.Click += (_, _) => clicked(tile);
        return tile;
    }

    private void OnItemsChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => ArrangeTiles();

    private void ArrangeTiles()
    {
        var order = new List<UIElement> { _start };
        foreach (DockItem item in _dock.Items)
        {
            if (!_appTiles.TryGetValue(item, out DockTile? tile)) _appTiles[item] = tile = CreateAppTile(item);
            order.Add(tile);
        }
        foreach (DockItem gone in _appTiles.Keys.Except(_dock.Items).ToList())
        {
            Detach(_appTiles[gone]);
            _appTiles.Remove(gone);
        }
        order.Add(Separator());
        order.AddRange([_search, _calendar, _clock, _notes, _music, _controls]);
        if (_update is not null) order.Add(_update);
        order.AddRange([Separator(), _trash]);

        Strip.Children.Clear();
        foreach (UIElement element in order)
        {
            Colour(element);
            Strip.Children.Add(element);
        }
        FitIcons();
    }

    private static Border Separator() => new() { Width = 1, Margin = new Thickness(7, 6, 7, 12) };

    // Nền phía sau sáng thì dùng nét tối, để thanh dock, chấm và thùng rác vẫn nổi rõ.
    private void UseColorsFor(bool light)
    {
        _light = light;
        Shade.Background = new SolidColorBrush(light ? Color.FromArgb(0x24, 0x40, 0x40, 0x4C) : Color.FromArgb(0x12, 0, 0, 0));
        Edge.BorderBrush = light ? new SolidColorBrush(Color.FromArgb(0x33, 0, 0, 0)) : (Brush)FindResource("GlassEdge");
        _trash.Icon = TileArt.Trash(light);
        foreach (UIElement child in Strip.Children) Colour(child);
    }

    private void Colour(UIElement child)
    {
        if (child is DockTile tile) tile.DotColor = _light ? new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x40)) : Brushes.White;
        if (child is Border line) line.Background = new SolidColorBrush(_light ? Color.FromArgb(0x40, 0, 0, 0) : Color.FromArgb(0x59, 255, 255, 255));
    }

    // Nhiều app quá thì thu nhỏ icon cho vừa màn hình.
    private void FitIcons()
    {
        int tiles = Strip.Children.OfType<DockTile>().Count();
        if (tiles == 0) return;
        double room = Screen.Bounds.Width / Screen.Scale - 60 - (Strip.Children.Count - tiles) * DockStrip.SeparatorWidth - MaxIconSize * 2;
        Strip.IconSize = Math.Clamp(Math.Floor(room / tiles), 24, MaxIconSize);
        Bar.Height = Strip.IconSize + DockTile.DotSpace + Padding_;
        Strip.InvalidateMeasure();
        Place();
        StartRendering();
    }

    private DockTile CreateAppTile(DockItem item)
    {
        var tile = new DockTile(item.Name, item.Icon, IconPixels) { Item = item, IsRunning = item.IsRunning };
        tile.ItemChanged = (_, e) =>
        {
            if (e.PropertyName == nameof(DockItem.IsRunning)) tile.IsRunning = item.IsRunning;
            if (e.PropertyName == nameof(DockItem.Icon)) tile.Icon = item.Icon;
        };
        item.PropertyChanged += tile.ItemChanged;
        tile.Click += (_, _) => OnAppClick(tile);
        tile.MouseRightButtonUp += OnAppRightClick;
        tile.MouseUp += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.Middle) Launch(tile);
        };
        tile.PreviewMouseLeftButtonDown += (_, e) => _dragStart = e.GetPosition(this);
        tile.PreviewMouseMove += OnAppMouseMove;
        tile.DragOver += OnAppDragOver;
        tile.Drop += OnAppDrop;
        return tile;
    }

    // Danh sách app dùng chung cho mọi dock, nên dock đóng đi phải thôi theo dõi.
    private static void Detach(DockTile tile) => tile.Item!.PropertyChanged -= tile.ItemChanged;

    private ImageSource MusicIcon() => _panel.NowPlaying is { Cover: { } cover }
        ? TileArt.Cover(cover) : TileArt.Glyph("\uE8D6", "#FF6B81", "#F2264B");

    private void UpdateMusic()
    {
        _music.Icon = MusicIcon();
        _music.Label = _panel.NowPlaying is { IsPlaying: true, Title.Length: > 0 } song ? song.Title : "Nhạc";
    }

    private void UpdateClock()
    {
        DateTime now = DateTime.Now;
        _clock.Label = _panel.Countdown is { } left ? $"Còn {left}" : now.ToString("HH:mm");
        var minute = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0);
        if (minute == _shownMinute) return;
        _clock.Icon = TileArt.Clock(now);
        if (minute.Date != _shownMinute.Date)
        {
            _calendar.Icon = TileArt.Calendar(now);
            _calendar.Label = $"Lịch, {now:dd/MM/yyyy}";
        }
        _shownMinute = minute;
    }

    // ---------------- Theo dõi cửa sổ

    /// <summary>Gọi vài lần mỗi giây với thứ đang che màn hình này.</summary>
    public void Update(ScreenCover cover)
    {
        bool shouldShow = cover != ScreenCover.Fullscreen;
        if (shouldShow != IsVisible)
        {
            if (shouldShow) Show();
            else Hide();
        }
        if (!shouldShow) return;

        _covered = cover == ScreenCover.Window;
        UpdateTucked();
        Tick();
    }

    /// <summary>Việc nhỏ cần làm đều đặn: đồng hồ, icon đang nảy, canh chuột ở mép dưới.</summary>
    public void Tick()
    {
        foreach (var (tile, since) in _launching.ToList())
        {
            if (tile.Item is not { IsRunning: true } && DateTime.UtcNow - since < LaunchBounce) continue;
            _launching.Remove(tile);
            tile.StopBounce();
        }
        UpdateClock();
        // Chỉ cần canh chuột ở mép dưới khi có cửa sổ đang che dock.
        _pointerTimer.IsEnabled = _covered || _called;
    }

    // ---------------- Tự ẩn khi có cửa sổ phóng to

    private void TrackPointer()
    {
        if (!IsVisible || Native.GetCursorPosition() is not { } cursor) return;
        Point p = PointFromScreen(cursor);
        bool dragging = Native.IsLeftButtonDown();

        bool atEdge = cursor.X >= Screen.Bounds.Left && cursor.X < Screen.Bounds.Right
            && cursor.Y >= Screen.Bounds.Bottom - 2 && cursor.Y < Screen.Bounds.Bottom;
        _edgeTicks = atEdge ? _edgeTicks + 1 : 0;
        if (_edgeTicks >= (dragging ? EdgeTicksDragging : EdgeTicks)) _called = true;

        double half = Bar.ActualWidth / 2 + 12;
        bool onDock = !_tucked && Math.Abs(p.X - ActualWidth / 2) < half && p.Y > ActualHeight - Strip.ActualHeight - 20;
        bool inUse = atEdge || onDock || _menuOpen || _dragging || _panel.IsOpenOn(Screen) || _launching.Count > 0;
        _awayTicks = inUse ? 0 : _awayTicks + 1;
        if (_awayTicks >= AwayTicks) _called = false;
        UpdateTucked();
    }

    private void UpdateTucked()
    {
        bool tuck = _covered && !_called;
        if (tuck == _tucked) return;
        _tucked = tuck;
        if (!tuck) Stage.Visibility = Visibility.Visible;
        var slide = new DoubleAnimation(tuck ? SlideDistance : 0, TimeSpan.FromMilliseconds(tuck ? 260 : 280))
        {
            EasingFunction = new CubicEase { EasingMode = tuck ? EasingMode.EaseInOut : EasingMode.EaseOut },
        };
        // Ẩn hẳn khi đã trượt xong, để khỏi chụp và làm mờ nền vô ích.
        slide.Completed += (_, _) =>
        {
            if (_tucked) Stage.Visibility = Visibility.Hidden;
        };
        Slide.BeginAnimation(TranslateTransform.YProperty, slide);
    }

    // ---------------- Phóng to theo chuột

    private void OnPointerEnter(object sender, MouseEventArgs e)
    {
        _pointerInside = true;
        _glass.SetFast(true);
        StartRendering();
    }

    private void OnPointerMove(object sender, MouseEventArgs e) => StartRendering();

    private void OnPointerLeave(object sender, MouseEventArgs e)
    {
        _pointerInside = false;
        _glass.SetFast(false);
        StartRendering();
    }

    private void StartRendering()
    {
        if (_rendering) return;
        _rendering = true;
        _lastFrame = TimeSpan.Zero;
        CompositionTarget.Rendering += OnRendering;
    }

    private void StopRendering()
    {
        if (!_rendering) return;
        _rendering = false;
        CompositionTarget.Rendering -= OnRendering;
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        // Tính theo thời gian thật giữa hai khung hình, để màn hình 60 Hz hay 144 Hz đều nhanh như nhau.
        TimeSpan now = ((RenderingEventArgs)e).RenderingTime;
        if (now == _lastFrame) return;
        double elapsed = _lastFrame == TimeSpan.Zero ? 1 / 60.0 : Math.Min(0.05, (now - _lastFrame).TotalSeconds);
        _lastFrame = now;
        double step = 1 - Math.Exp(-elapsed / SettleTime);

        double width = Strip.ActualWidth, rest = Strip.RestWidth;
        double? raw = _dragPointer ?? (_pointerInside && !_menuOpen && !_panel.IsOpenOn(Screen) ? Mouse.GetPosition(Strip).X : null);
        // Quy vị trí chuột về lúc chưa phóng to, để icon dưới chuột không trôi đi khi dock nở ra.
        double? pointer = raw is { } x && width > 0 ? x / width * rest : null;

        bool moving = false;
        double at = 0;
        foreach (UIElement child in Strip.Children)
        {
            if (child is not DockTile tile)
            {
                at += DockStrip.SeparatorWidth;
                continue;
            }
            double target = Magnifier.Scale(at + Strip.IconSize / 2, pointer, Strip.IconSize * 2.6, MaxScale);
            at += Strip.IconSize;
            double difference = target - tile.Scale;
            if (Math.Abs(difference) < 0.002)
            {
                tile.Scale = target;
                continue;
            }
            tile.Scale += difference * step;
            moving = true;
        }
        if (moving) Strip.InvalidateMeasure();
        Bar.Width = Strip.CurrentWidth + Padding_ * 2;
        UpdateBubble();
        // Đứng yên thì ngừng vẽ hẳn; chuột di chuyển sẽ bật lại.
        if (!moving) StopRendering();
    }

    private void UpdateBubble()
    {
        DockTile? hovered = _menuOpen || _dragging || _panel.IsOpenOn(Screen) ? null : Strip.Children.OfType<DockTile>().FirstOrDefault(t => t.IsMouseOver);
        bool show = hovered is not null;
        if (show != _bubbleShown)
        {
            _bubbleShown = show;
            Bubble.BeginAnimation(OpacityProperty, new DoubleAnimation(show ? 1 : 0, TimeSpan.FromMilliseconds(120)));
        }
        if (hovered is null) return;
        BubbleText.Text = hovered.Label;
        Bubble.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Point top = hovered.TranslatePoint(new Point(hovered.ActualWidth / 2, 0), Stage);
        Canvas.SetLeft(Bubble, Math.Clamp(top.X - Bubble.DesiredSize.Width / 2, 4, Math.Max(4, ActualWidth - Bubble.DesiredSize.Width - 4)));
        Canvas.SetTop(Bubble, top.Y - Bubble.DesiredSize.Height - 8);
    }

    // ---------------- Bấm vào app

    private void OnAppClick(DockTile tile)
    {
        DockItem item = tile.Item!;
        if (!item.IsRunning || Keyboard.Modifiers == ModifierKeys.Shift)
        {
            Launch(tile);
            return;
        }
        // Danh sách theo thứ tự trên màn hình, cửa sổ vừa dùng đứng đầu.
        IntPtr window = item.Windows[0].Handle;
        if (window == Native.GetForegroundWindow()) AppWindows.Minimize(window);
        else AppWindows.Activate(window);
    }

    private void Launch(DockTile tile, string? arguments = null)
    {
        DockItem item = tile.Item!;
        try
        {
            item.App.Launch(arguments ?? item.Arguments);
            if (item.IsRunning) return;
            _launching[tile] = DateTime.UtcNow;
            tile.Bounce();
        }
        catch (Exception ex) when (ex is Win32Exception or FileNotFoundException)
        {
            Storage.Log(ex);
            _app.ShowToast("\uE783", $"Không mở được {item.Name}");
        }
    }

    private void Run(ProcessStartInfo info, string name)
    {
        try
        {
            Process.Start(info)?.Dispose();
        }
        catch (Win32Exception ex)
        {
            Storage.Log(ex);
            _app.ShowToast("\uE783", $"Không mở được {name}");
        }
    }

    // ---------------- Menu chuột phải

    private void OnAppRightClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        var tile = (DockTile)sender;
        DockItem item = tile.Item!;
        var menu = new ContextMenu();
        foreach (AppWindow window in item.Windows) AddCommand(menu, window.Title, () => AppWindows.Activate(window.Handle));
        if (item.IsRunning) menu.Items.Add(new Separator());
        AddCommand(menu, item.IsRunning ? "Mở cửa sổ mới" : "Mở", () => Launch(tile));
        AddCommand(menu, item.IsPinned ? "Bỏ khỏi dock" : "Giữ trong dock", () => _dock.SetPinned(item, !item.IsPinned));
        AddCommand(menu, "Đổi icon...", () => ChooseIcon(tile));
        if (TileArt.HasCustom(item.App)) AddCommand(menu, "Dùng lại icon mặc định", () => SetIcon(tile, null));
        if (item.IsRunning)
        {
            menu.Items.Add(new Separator());
            AddCommand(menu, "Thoát", () =>
            {
                foreach (AppWindow window in item.Windows) AppWindows.Close(window.Handle);
            });
        }
        Open(menu, tile);
    }

    private void ChooseIcon(DockTile tile)
    {
        var dialog = new OpenFileDialog { Title = $"Chọn icon cho {tile.Label}", Filter = "Ảnh (*.png;*.ico;*.jpg)|*.png;*.ico;*.jpg;*.jpeg" };
        if (dialog.ShowDialog() == true) SetIcon(tile, dialog.FileName);
    }

    private void SetIcon(DockTile tile, string? path)
    {
        try
        {
            TileArt.SetCustom(tile.Item!.App, path);
            _ = tile.Item.LoadIconAsync();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException)
        {
            Storage.Log(ex);
            _app.ShowToast("\uE783", "Không dùng được ảnh này làm icon");
        }
    }

    private void OnDockRightClick(object sender, MouseButtonEventArgs e)
    {
        var menu = new ContextMenu();
        AddCommand(menu, "Hiện khay hệ thống (OneDrive, Zalo...)", _manager.ShowTaskbar);
        AddCommand(menu, "Task Manager", () => Run(new ProcessStartInfo("taskmgr.exe") { UseShellExecute = true }, "Task Manager"));
        menu.Items.Add(new Separator());
        AddCommand(menu, _panel.VisibleInCaptures ? "Ẩn dock khỏi ảnh chụp màn hình" : "Hiện dock trong ảnh chụp màn hình",
            () => _app.SetVisibleInCaptures(!_panel.VisibleInCaptures));
        if (Installer.IsRunningInstalled)
        {
            AddCommand(menu, Installer.StartsWithWindows ? "Không khởi động cùng Windows" : "Khởi động cùng Windows",
                () => Installer.StartsWithWindows = !Installer.StartsWithWindows);
        }
        AddCommand(menu, "Kiểm tra bản mới", () => _ = _app.CheckForUpdateNowAsync());
        AddCommand(menu, "Tắt dock, dùng lại taskbar Windows", () => _app.SetDock(false));
        if (Installer.IsRunningInstalled) AddCommand(menu, "Gỡ cài đặt...", _app.Uninstall);
        AddCommand(menu, "Thoát MyIsland", _app.Shutdown);
        Open(menu, Bar);
    }

    private static void AddCommand(ContextMenu menu, string text, Action action)
    {
        var item = new MenuItem { Header = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis } };
        item.Click += (_, _) => action();
        menu.Items.Add(item);
    }

    private void Open(ContextMenu menu, UIElement target)
    {
        _panel.ClosePanel();
        // Menu chỉ tự đóng khi bấm ra ngoài nếu cửa sổ này đang được chọn.
        Native.SetNoActivate(_hwnd, false);
        Native.TakeForeground(_hwnd);
        _menuOpen = true;
        menu.Closed += (_, _) =>
        {
            _menuOpen = false;
            StartRendering();
        };
        StartRendering();
        menu.PlacementTarget = target;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Top;
        menu.VerticalOffset = -10;
        menu.IsOpen = true;
    }

    // ---------------- Kéo thả

    private void OnAppMouseMove(object sender, MouseEventArgs e)
    {
        var tile = (DockTile)sender;
        if (e.LeftButton != MouseButtonState.Pressed || _dragging) return;
        Vector moved = e.GetPosition(this) - _dragStart;
        if (Math.Abs(moved.X) < 8 && Math.Abs(moved.Y) < 8) return;

        _dragging = true;
        tile.Opacity = 0.4;
        try
        {
            DragDrop.DoDragDrop(tile, new DataObject(typeof(DockItem), tile.Item!), DragDropEffects.Move);
        }
        finally
        {
            _dragging = false;
            _dragPointer = null;
            tile.Opacity = 1;
        }
        // Kéo hẳn ra khỏi dock là bỏ ghim, như trên Mac.
        bool farAway = Native.GetCursorPosition() is { } cursor && PointFromScreen(cursor).Y < ActualHeight - 160;
        if (farAway && tile.Item!.IsPinned) _dock.SetPinned(tile.Item, false);
        else _dock.Save();
    }

    private void OnAppDragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        var tile = (DockTile)sender;
        if (e.Data.GetData(typeof(DockItem)) is DockItem moved)
        {
            e.Effects = DragDropEffects.Move;
            _dock.Move(moved, tile.Item!);
            return;
        }
        e.Effects = CanOpenFiles(tile, e.Data) ? e.AllowedEffects & (DragDropEffects.Link | DragDropEffects.Copy) : DragDropEffects.None;
        FollowDrag(e);
    }

    private void OnAppDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        EndDrag();
        var tile = (DockTile)sender;
        if (CanOpenFiles(tile, e.Data) && e.Data.GetData(DataFormats.FileDrop) is string[] files)
            Launch(tile, string.Join(' ', files.Select(f => $"\"{f}\"")));
    }

    // Thả file lên một app để mở bằng app đó; app dạng gói không nhận được tham số theo cách này.
    private static bool CanOpenFiles(DockTile tile, IDataObject data) =>
        tile.Item is { App.IsPackaged: false } && data.GetDataPresent(DataFormats.FileDrop);

    // Kéo file tới các icon của MyIsland thì mở sẵn tab Mở nhanh để thả vào.
    private void OnToolDragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        e.Effects = PanelWindow.DropEffect(e);
        FollowDrag(e);
        if (e.Effects != DragDropEffects.None && !_panel.IsVisible)
            _panel.Open(PanelTab.Launch, AnchorOf((DockTile)sender), takeKeyboard: false);
    }

    private void OnToolDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        EndDrag();
        _panel.AddToLaunch(e.Data);
    }

    private void OnTrashDragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) && e.AllowedEffects.HasFlag(DragDropEffects.Move)
            ? DragDropEffects.Move : DragDropEffects.None;
        FollowDrag(e);
    }

    private void OnTrashDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        EndDrag();
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
        // App đã tự chuyển file, nên báo lại là không còn gì để nơi kéo xóa thêm.
        e.Effects = DragDropEffects.None;
        try
        {
            foreach (string file in files)
            {
                if (Directory.Exists(file))
                    FileSystem.DeleteDirectory(file, UIOption.AllDialogs, RecycleOption.SendToRecycleBin, UICancelOption.DoNothing);
                else
                    FileSystem.DeleteFile(file, UIOption.AllDialogs, RecycleOption.SendToRecycleBin, UICancelOption.DoNothing);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Storage.Log(ex);
            _app.ShowToast("\uE783", "Không chuyển được vào Thùng rác");
        }
    }

    private void FollowDrag(DragEventArgs e)
    {
        _dragPointer = e.GetPosition(Strip).X;
        StartRendering();
    }

    protected override void OnDragLeave(DragEventArgs e)
    {
        base.OnDragLeave(e);
        EndDrag();
    }

    private void EndDrag()
    {
        _dragPointer = null;
        StartRendering();
    }
}
