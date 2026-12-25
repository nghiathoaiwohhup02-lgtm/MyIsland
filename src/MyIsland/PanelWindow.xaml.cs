using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace MyIsland;

public enum PanelTab { Music, Search, Launch, Notes, Tasks, Calendar, Clipboard, Controls, Widgets }

/// <summary>Bảng kính mờ bung lên phía trên dock. Bấm ra ngoài hoặc nhấn Esc là đóng.</summary>
public partial class PanelWindow : Window
{
    private const double GapAboveDock = 10;
    private const double PanelWidth = 660;
    private const double PanelHeight = 330;
    private const int SearchHotKey = 1;
    private const int WM_HOTKEY = 0x0312;
    private const int WM_CLIPBOARDUPDATE = 0x031D;

    private readonly AppSettings _settings = Storage.Load<AppSettings>("settings");
    private readonly TaskStore _tasks = new();
    private readonly MediaService _media;
    private readonly GlassBackdrop _glass;
    private readonly (RadioButton Tab, FrameworkElement View)[] _tabs;
    private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };

    private IntPtr _hwnd;
    private IntPtr _previousWindow;
    private DateTime _lastInUse;
    private bool _openedByDrag;
    private bool _isOpen;
    private int _statusTicks;
    private PanelAnchor _anchor;

    public PanelWindow()
    {
        InitializeComponent();
        Resources.MergedDictionaries.Add(new TaskRow(_tasks));
        // Thứ tự phải khớp với PanelTab.
        _tabs =
        [
            (MusicTab, Music), (SearchTab, Search), (LaunchTab, Launch), (NotesTab, Notes), (TasksTab, Tasks),
            (CalendarTab, Calendar), (ClipboardTab, Clips), (ControlsTab, Controls), (WidgetsTab, Widgets),
        ];

        _glass = new GlassBackdrop(Glass, blur: 5) { VisibleInCaptures = _settings.VisibleInCaptures };
        // Nền sáng thì phủ tối thêm để chữ trắng vẫn đọc rõ.
        _glass.LightChanged += light => Shade.BeginAnimation(OpacityProperty,
            new DoubleAnimation(light ? 1 : 0, TimeSpan.FromMilliseconds(200)));
        _media = new MediaService(Dispatcher);
        _media.Changed += Music.Update;
        Music.Media = _media;
        Music.Settings = Widgets.Settings = _settings;
        Tasks.Store = Calendar.Store = _tasks;
        Search.Opened += ClosePanel;
        Controls.Opened += ClosePanel;
        Controls.TrayRequested += () => TrayRequested?.Invoke();
        MusicTab.IsChecked = true;
        _statusTimer.Tick += (_, _) => UpdateStatus();
    }

    public event Action? UpdateRequested;
    public event Action? TrayRequested;
    /// <summary>Bảng vừa mở hoặc vừa đóng.</summary>
    public event Action? OpenChanged;
    /// <summary>Tin cần báo cho người dùng: icon và nội dung.</summary>
    public event Action<string, string>? Notified;

    /// <summary>Chỗ bung ra khi mở bằng phím tắt.</summary>
    public Func<PanelAnchor> DefaultAnchor { get; set; } = null!;

    public bool? UseDock
    {
        get => _settings.UseDock;
        set
        {
            _settings.UseDock = value;
            Storage.TrySave("settings", _settings);
        }
    }

    public double GetDockSize(string screen) => _settings.DockSizes.GetValueOrDefault(screen, 1);

    public void SetDockSize(string screen, double size)
    {
        _settings.DockSizes[screen] = size;
        Storage.TrySave("settings", _settings);
    }

    public bool AutoHide
    {
        get => _settings.AutoHide;
        set
        {
            _settings.AutoHide = value;
            Storage.TrySave("settings", _settings);
        }
    }

    public bool VisibleInCaptures
    {
        get => _glass.VisibleInCaptures;
        set
        {
            _glass.VisibleInCaptures = _settings.VisibleInCaptures = value;
            Storage.TrySave("settings", _settings);
        }
    }

    /// <summary>Tạo cửa sổ (vẫn ẩn) và bắt đầu theo dõi phím tắt, clipboard, nhạc, giờ nhắc.</summary>
    /// <returns>false khi Alt+Space đã bị app khác (như PowerToys Run) giữ.</returns>
    public bool Start()
    {
        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        HwndSource.FromHwnd(_hwnd)!.AddHook(OnWindowMessage);
        Native.HideFromAltTab(_hwnd);
        Native.AddClipboardFormatListener(_hwnd);
        const uint altNoRepeat = 0x4001, space = 0x20;
        bool hotKeyReady = Native.RegisterHotKey(_hwnd, SearchHotKey, altNoRepeat, space);
        _glass.Start(_hwnd);
        _statusTimer.Start();
        _ = _media.StartAsync();
        return hotKeyReady;
    }

    public void SaveNotes() => Notes.Save();

    public void ShowUpdate(string version)
    {
        UpdateButton.ToolTip = $"Cập nhật lên MyIsland {version}";
        UpdateButton.Visibility = Visibility.Visible;
    }

    public bool IsOpenOn(ScreenInfo screen) => _isOpen && _anchor.Screen.Bounds == screen.Bounds;

    /// <summary>Mở một tab phía trên <paramref name="anchor"/>; đang mở đúng tab đó thì đóng lại.</summary>
    public void Toggle(PanelTab tab, PanelAnchor? anchor = null)
    {
        bool sameScreen = anchor is null || IsOpenOn(anchor.Value.Screen);
        if (_isOpen && sameScreen && _tabs[(int)tab].Tab.IsChecked == true) ClosePanel();
        else Open(tab, anchor);
    }

    public void Open(PanelTab tab, PanelAnchor? anchor = null, bool takeKeyboard = true)
    {
        _tabs[(int)tab].Tab.IsChecked = true;
        _lastInUse = DateTime.UtcNow;
        _openedByDrag = !takeKeyboard;
        PanelAnchor target = anchor ?? DefaultAnchor();
        bool glide = _isOpen && target.Screen.Bounds == _anchor.Screen.Bounds;
        _anchor = target;
        double left = TargetLeft();
        if (glide)
        {
            // Đang mở thì trượt sang chỗ icon vừa bấm thay vì nhảy tới.
            BeginAnimation(PixelLeftProperty, new DoubleAnimation(left, TimeSpan.FromMilliseconds(260))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
            });
        }
        else
        {
            BeginAnimation(PixelLeftProperty, null);
            PixelLeft = left;
            Place();
        }

        if (!_isOpen)
        {
            _isOpen = true;
            if (!IsVisible) _previousWindow = Native.GetForegroundWindow();
            Show();
            Place();
            _glass.SetFast(true);
            Animate(opening: true);
        }
        if (!takeKeyboard) return;
        Native.TakeForeground(_hwnd);
        Activate();
        // Ô tìm kiếm chỉ nhận được bàn phím sau khi đã hiện ra.
        if (tab == PanelTab.Search) Dispatcher.InvokeAsync(Search.FocusQuery, DispatcherPriority.Input);
    }

    public void ClosePanel()
    {
        if (!_isOpen) return;
        _isOpen = false;
        Notes.Save();
        bool hadKeyboard = HasKeyboard;
        Keyboard.ClearFocus();
        _glass.SetFast(false);
        Animate(opening: false);
        // Trả bàn phím về app đang dùng trước đó, trừ khi người dùng vừa chọn app khác.
        if (hadKeyboard && _previousWindow != IntPtr.Zero) Native.SetForegroundWindow(_previousWindow);
        _previousWindow = IntPtr.Zero;
        OpenChanged?.Invoke();
    }

    private void Animate(bool opening)
    {
        var duration = TimeSpan.FromMilliseconds(opening ? 240 : 140);
        IEasingFunction easing = new CubicEase { EasingMode = opening ? EasingMode.EaseOut : EasingMode.EaseIn };
        var fade = new DoubleAnimation(opening ? 1 : 0, TimeSpan.FromMilliseconds(opening ? 160 : 130));
        fade.Completed += (_, _) =>
        {
            if (!_isOpen) Hide(); // Có thể vừa được mở lại trong lúc đang mờ dần.
        };
        Root.BeginAnimation(OpacityProperty, fade);
        Slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(opening ? 0 : 14, duration) { EasingFunction = easing });
        Grow.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(opening ? 1 : 0.96, duration) { EasingFunction = easing });
        Grow.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(opening ? 1 : 0.96, duration) { EasingFunction = easing });
        if (opening) OpenChanged?.Invoke();
    }

    // Vị trí theo pixel thật, để đặt đúng trên màn hình có độ phóng khác.
    private static readonly DependencyProperty PixelLeftProperty = DependencyProperty.Register(
        nameof(PixelLeft), typeof(double), typeof(PanelWindow), new PropertyMetadata(0.0, (d, _) => ((PanelWindow)d).Place()));

    private double PixelLeft
    {
        get => (double)GetValue(PixelLeftProperty);
        set => SetValue(PixelLeftProperty, value);
    }

    private double TargetLeft()
    {
        double width = PanelWidth * _anchor.Screen.Scale, margin = 8 * _anchor.Screen.Scale;
        double min = _anchor.Screen.Bounds.Left + margin, max = _anchor.Screen.Bounds.Right - width - margin;
        return Math.Clamp(_anchor.CenterX - width / 2, min, Math.Max(min, max));
    }

    private void Place()
    {
        double scale = _anchor.Screen.Scale;
        if (_hwnd == IntPtr.Zero || scale <= 0) return;
        Native.Place(_hwnd, PixelLeft, _anchor.Bottom - (GapAboveDock + PanelHeight) * scale, PanelWidth * scale, PanelHeight * scale);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Dispatcher.InvokeAsync(Place); // WPF vừa tự đổi cỡ cửa sổ theo màn hình mới.
    }

    protected override void OnClosed(EventArgs e)
    {
        Native.UnregisterHotKey(_hwnd, SearchHotKey);
        Native.RemoveClipboardFormatListener(_hwnd);
        base.OnClosed(e);
        Application.Current.Shutdown();
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        // Chờ một nhịp: bấm vào dock không được tính là bấm ra ngoài.
        Dispatcher.InvokeAsync(() =>
        {
            if (!HasKeyboard) ClosePanel();
        }, DispatcherPriority.Background);
    }

    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        _openedByDrag = false;
        base.OnPreviewMouseDown(e);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        bool altF4 = e.Key == Key.System && e.SystemKey == Key.F4;
        if (e.Key == Key.Escape || altF4)
        {
            e.Handled = true;
            ClosePanel();
            return;
        }
        base.OnPreviewKeyDown(e);
    }

    // Không dùng IsActive: WPF có thể báo đang hoạt động dù bàn phím vẫn thuộc app khác.
    private bool HasKeyboard => Native.GetForegroundWindow() == _hwnd;

    private IntPtr OnWindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WM_CLIPBOARDUPDATE) _ = Clips.ReadClipboardAsync();
        if (message == WM_HOTKEY && wParam.ToInt32() == SearchHotKey) Toggle(PanelTab.Search);
        return IntPtr.Zero;
    }

    private void UpdateStatus()
    {
        if (Widgets.TickTimer()) Notify("\uE916", "Hết giờ!");
        foreach (TaskItem task in _tasks.TakeDueReminders()) Notify("\uEA8F", task.Text);
        if (++_statusTicks % 8 == 0) _media.Recheck(); // Mỗi 2 giây.
        if (!_isOpen) return;

        Controls.UpdateVolume(AudioVolume.Get());
        // Bảng mở lúc đang kéo file thì tự đóng khi chuột rời đi, trừ khi người dùng đã bấm vào nó.
        // Có bàn phím chưa đủ: thả file xong Windows có thể tự chuyển bàn phím sang bảng này.
        if ((HasKeyboard && !_openedByDrag) || IsMouseNear()) _lastInUse = DateTime.UtcNow;
        else if (DateTime.UtcNow - _lastInUse > TimeSpan.FromSeconds(1.5)) ClosePanel();
    }

    private bool IsMouseNear()
    {
        if (Native.GetCursorPosition() is not { } cursor) return false;
        Point p = Root.PointFromScreen(cursor);
        return p.X >= 0 && p.X <= Width && p.Y >= 0; // Tính cả đường xuống dock.
    }

    private void Notify(string glyph, string text)
    {
        SystemSounds.Exclamation.Play();
        Notified?.Invoke(glyph, text);
    }

    private void OnTabChecked(object sender, RoutedEventArgs e)
    {
        foreach (var (tab, view) in _tabs)
        {
            bool show = tab.IsChecked == true;
            if (show && view.Visibility != Visibility.Visible)
            {
                var move = new TranslateTransform();
                view.RenderTransform = move;
                view.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
                move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(220))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                });
            }
            view.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void OnUpdateClick(object sender, RoutedEventArgs e)
    {
        UpdateButton.IsEnabled = false;
        UpdateButton.Content = "Đang cập nhật...";
        UpdateRequested?.Invoke();
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        _lastInUse = DateTime.UtcNow;
        e.Effects = DropEffect(e);
        if (e.Effects != DragDropEffects.None) LaunchTab.IsChecked = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        AddToLaunch(e.Data);
    }

    public void AddToLaunch(IDataObject data)
    {
        if (LaunchView.CanAccept(data)) Launch.AddFrom(data);
    }

    public static DragDropEffects DropEffect(DragEventArgs e) =>
        !LaunchView.CanAccept(e.Data) ? DragDropEffects.None
        : e.AllowedEffects.HasFlag(DragDropEffects.Link) ? DragDropEffects.Link : DragDropEffects.Copy;
}
