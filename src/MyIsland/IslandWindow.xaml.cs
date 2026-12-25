using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;

namespace MyIsland;

public partial class IslandWindow : Window
{
    private const double CompactWidth = 190;
    private const double CompactHeight = 34;
    private const double ExpandedWidth = 480;
    private const double ExpandedHeight = 210;
    private const double MaxCornerRadius = 24;
    private static readonly TimeSpan CloseDelay = TimeSpan.FromMilliseconds(400);

    private readonly MediaService _media;
    private readonly DispatcherTimer _hoverTimer = new() { Interval = TimeSpan.FromMilliseconds(80) };
    private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };

    private IntPtr _hwnd;
    private IntPtr _previousWindow;
    private DateTime _lastInside;
    private bool _wasInside;
    private bool _isExpanded;
    private bool _hiddenByUser;
    private bool _hiddenByFullscreen;

    public IslandWindow()
    {
        InitializeComponent();

        _media = new MediaService(Dispatcher);
        _media.Changed += OnMediaChanged;
        Music.Media = _media;
        Notes.TypingRequested += AcceptKeyboard;
        MusicTab.IsChecked = true;

        _hoverTimer.Tick += (_, _) => TrackCursor();
        _statusTimer.Tick += (_, _) => UpdateStatus();
    }

    public void SaveNotes() => Notes.Save();

    public void ToggleUserHidden()
    {
        _hiddenByUser = !_hiddenByUser;
        UpdateVisibility();
    }

    protected override async void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        Native.HideFromAltTab(_hwnd);
        Native.SetNoActivate(_hwnd, true);
        // Nền WPF trong suốt để thấy lớp kính mờ do Windows vẽ bên dưới.
        HwndSource.FromHwnd(_hwnd)!.CompositionTarget.BackgroundColor = Colors.Transparent;
        Native.EnableGlass(_hwnd, Color.FromArgb(0x8C, 0x12, 0x12, 0x18));

        PlaceAtTopCenter();
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        // Chưa ẩn/hiện ở đây: cửa sổ còn đang được tạo. Lần kiểm tra đầu là sau nửa giây.
        UpdateClock();
        _statusTimer.Start();
        _hoverTimer.Start();
        await _media.StartAsync();
    }

    protected override void OnClosed(EventArgs e)
    {
        // SystemEvents giữ tham chiếu tĩnh nên phải gỡ ra.
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        base.OnClosed(e);
        Application.Current.Shutdown();
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        Notes.Save();
        Native.SetNoActivate(_hwnd, true);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && _isExpanded)
        {
            e.Handled = true;
            Collapse();
            return;
        }
        base.OnPreviewKeyDown(e);
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) =>
        Dispatcher.InvokeAsync(PlaceAtTopCenter);

    private void PlaceAtTopCenter()
    {
        Left = (SystemParameters.PrimaryScreenWidth - Width) / 2;
        Top = 0;
    }

    private void UpdateStatus()
    {
        UpdateClock();
        _hiddenByFullscreen = Native.IsFullscreenAppOnSameMonitor(_hwnd);
        UpdateVisibility();
    }

    private void UpdateClock() => ClockText.Text = DateTime.Now.ToString("HH:mm");

    private void UpdateVisibility()
    {
        bool shouldShow = !_hiddenByUser && !_hiddenByFullscreen;
        if (shouldShow == IsVisible) return;
        if (shouldShow)
        {
            Show();
        }
        else
        {
            Collapse();
            Hide();
        }
    }

    private void OnMediaChanged(MediaInfo? info)
    {
        Music.Update(info);
        bool playing = info is { IsPlaying: true, Title.Length: > 0 };
        NowPlayingText.Text = playing ? info!.Title : "";
        NowPlayingText.Visibility = playing ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnTabChecked(object sender, RoutedEventArgs e)
    {
        Music.Visibility = VisibleWhen(MusicTab.IsChecked);
        Launch.Visibility = VisibleWhen(LaunchTab.IsChecked);
        Notes.Visibility = VisibleWhen(NotesTab.IsChecked);
    }

    private static Visibility VisibleWhen(bool? value) =>
        value == true ? Visibility.Visible : Visibility.Collapsed;

    // Cửa sổ có kích thước cố định; chỉ phần hiện ra (và nhận chuột) co giãn theo đảo.
    private void OnIslandSizeChanged(object sender, SizeChangedEventArgs e)
    {
        double radius = Math.Min(Island.ActualHeight / 2, MaxCornerRadius);
        Island.CornerRadius = new CornerRadius(radius);
        if (_hwnd == IntPtr.Zero) return;

        Matrix toDevice = PresentationSource.FromVisual(this)!.CompositionTarget.TransformToDevice;
        Point topLeft = Island.TranslatePoint(new Point(0, 0), this);
        Rect bounds = new(topLeft, new Size(Island.ActualWidth, Island.ActualHeight));
        bounds.Transform(toDevice);
        Native.SetRoundedRegion(_hwnd, bounds, radius * toDevice.M11);
    }

    // Đang kéo file thì TrackCursor không mở đảo, nên mở từ sự kiện kéo.
    private void OnIslandDragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (!LaunchView.CanAccept(e.Data))
        {
            e.Effects = DragDropEffects.None;
            return;
        }
        e.Effects = e.AllowedEffects.HasFlag(DragDropEffects.Link) ? DragDropEffects.Link : DragDropEffects.Copy;
        LaunchTab.IsChecked = true;
        Expand();
    }

    private void OnIslandDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (LaunchView.CanAccept(e.Data)) Launch.AddFrom(e.Data);
    }

    private void Expand()
    {
        if (_isExpanded) return;
        _isExpanded = true;
        _lastInside = DateTime.UtcNow;
        Compact.Visibility = Visibility.Collapsed;
        Expanded.Visibility = Visibility.Visible;
        AnimateTo(ExpandedWidth, ExpandedHeight);
    }

    private void Collapse()
    {
        if (!_isExpanded) return;
        _isExpanded = false;
        Notes.Save();
        ReturnKeyboard();
        Expanded.Visibility = Visibility.Collapsed;
        Compact.Visibility = Visibility.Visible;
        AnimateTo(CompactWidth, CompactHeight);
    }

    private void AnimateTo(double width, double height)
    {
        var duration = TimeSpan.FromMilliseconds(220);
        var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
        Island.BeginAnimation(WidthProperty, new DoubleAnimation(width, duration) { EasingFunction = easing });
        Island.BeginAnimation(HeightProperty, new DoubleAnimation(height, duration) { EasingFunction = easing });
    }

    private void TrackCursor()
    {
        if (!_isExpanded)
        {
            // Phải ở trong đảo hai nhịp liền, để lướt chuột ngang qua không làm đảo bung ra.
            bool inside = IsCursorOverIsland() && !Native.IsLeftButtonDown();
            if (inside && _wasInside) Expand();
            _wasInside = inside;
            return;
        }
        _wasInside = false;

        // Đang gõ ghi chú thì giữ đảo mở dù chuột đã rời đi.
        bool typing = IsActive && Notes.IsTyping;
        if (typing || IsCursorOverIsland())
        {
            _lastInside = DateTime.UtcNow;
            return;
        }
        if (DateTime.UtcNow - _lastInside >= CloseDelay) Collapse();
    }

    private bool IsCursorOverIsland()
    {
        if (!IsVisible || Native.GetCursorPosition() is not { } cursor) return false;
        Point p = Island.PointFromScreen(cursor);
        // Tính cả khe hở phía trên, để đẩy chuột chạm mép màn hình vẫn mở được đảo.
        return p.X >= 0 && p.Y >= -Island.Margin.Top - 1 && p.X <= Island.ActualWidth && p.Y <= Island.ActualHeight;
    }

    private void AcceptKeyboard()
    {
        if (IsActive) return;
        _previousWindow = Native.GetForegroundWindow();
        Native.SetNoActivate(_hwnd, false);
        Activate();
    }

    private void ReturnKeyboard()
    {
        if (!IsActive) return;
        Keyboard.ClearFocus();
        Native.SetNoActivate(_hwnd, true);
        if (_previousWindow != IntPtr.Zero) Native.SetForegroundWindow(_previousWindow);
        _previousWindow = IntPtr.Zero;
    }
}
