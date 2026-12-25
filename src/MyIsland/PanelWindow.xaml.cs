using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace MyIsland;

public enum PanelTab { Tasks, Calendar, Controls, Widgets }

/// <summary>Bảng kính mờ bung lên phía trên dock. Bấm ra ngoài hoặc nhấn Esc là đóng.</summary>
public partial class PanelWindow : Window
{
    private const double GapAboveDock = 10;
    private const double PanelWidth = 660;
    private const double PanelHeight = 330;

    private readonly AppSettings _settings = Storage.Load<AppSettings>("settings");
    private readonly TaskStore _tasks = new();
    private readonly GlassBackdrop _glass;
    private readonly (RadioButton Tab, FrameworkElement View)[] _tabs;
    private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };

    private IntPtr _hwnd;
    private IntPtr _previousWindow;
    private DateTime _lastInUse;
    private bool _isOpen;
    private PanelAnchor _anchor;

    public PanelWindow()
    {
        InitializeComponent();
        Resources.MergedDictionaries.Add(new TaskRow(_tasks));
        // Thứ tự phải khớp với PanelTab.
        _tabs =
        [
            (TasksTab, Tasks), (CalendarTab, Calendar), (ControlsTab, Controls), (WidgetsTab, Widgets),
        ];

        _glass = new GlassBackdrop(Glass, blur: 5) { VisibleInCaptures = _settings.VisibleInCaptures };
        // Nền sáng thì phủ tối thêm để chữ trắng vẫn đọc rõ.
        _glass.LightChanged += light => Shade.BeginAnimation(OpacityProperty,
            new DoubleAnimation(light ? 1 : 0, TimeSpan.FromMilliseconds(200)));
        Widgets.Settings = _settings;
        Tasks.Store = Calendar.Store = _tasks;
        Controls.Opened += ClosePanel;
        Controls.TrayRequested += () => TrayRequested?.Invoke();
        ControlsTab.IsChecked = true;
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

    /// <summary>Tạo cửa sổ (vẫn ẩn) và bắt đầu theo dõi giờ nhắc.</summary>
    public void Start()
    {
        _hwnd = new WindowInteropHelper(this).EnsureHandle();
        Native.HideFromAltTab(_hwnd);
        _glass.Start(_hwnd);
        _statusTimer.Start();
    }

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

    public void Open(PanelTab tab, PanelAnchor? anchor = null)
    {
        _tabs[(int)tab].Tab.IsChecked = true;
        _lastInUse = DateTime.UtcNow;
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
        Native.TakeForeground(_hwnd);
        Activate();
    }

    public void ClosePanel()
    {
        if (!_isOpen) return;
        _isOpen = false;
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

    private void UpdateStatus()
    {
        if (Widgets.TickTimer()) Notify("\uE916", "Hết giờ!");
        foreach (TaskItem task in _tasks.TakeDueReminders()) Notify("\uEA8F", task.Text);
        if (!_isOpen) return;

        Controls.UpdateVolume(AudioVolume.Get());
        // Windows không cho bảng nhận bàn phím thì sẽ không có tín hiệu bấm ra ngoài; tự đóng khi chuột rời đi.
        if (HasKeyboard || IsMouseNear()) _lastInUse = DateTime.UtcNow;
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
}
