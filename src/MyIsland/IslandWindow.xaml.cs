using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;

namespace MyIsland;

public partial class IslandWindow : Window
{
    private const double CompactWidth = 120;
    private const double ActivityWidth = 280;
    private const double PopupWidth = 380;
    private const double CompactHeight = 34;
    private const double PopupHeight = 42;
    private const double ExpandedWidth = 660;
    private const double ExpandedHeight = 326;
    private const double MaxCornerRadius = 28;
    private const int SearchHotKey = 1;
    private const int WM_HOTKEY = 0x0312;
    private const int WM_CLIPBOARDUPDATE = 0x031D;
    private static readonly TimeSpan CloseDelay = TimeSpan.FromMilliseconds(400);

    private readonly AppSettings _settings = Storage.Load<AppSettings>("settings");
    private readonly TaskStore _tasks = new();
    private readonly MediaService _media;
    private readonly GlassBackdrop _glass;
    private readonly (RadioButton Tab, FrameworkElement View)[] _tabs;
    private readonly DispatcherTimer _hoverTimer = new() { Interval = TimeSpan.FromMilliseconds(80) };
    private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };

    private IntPtr _hwnd;
    private IntPtr _previousWindow;
    private DateTime _lastInside;
    private DateTime _popupUntil;
    private (float Level, bool Muted)? _volume;
    private string _nowPlaying = "";
    private string _updateVersion = "";
    private bool _wasInside;
    private bool _isExpanded;
    private bool _hiddenByUser;
    private bool _hiddenByFullscreen;

    public IslandWindow()
    {
        InitializeComponent();
        Resources.MergedDictionaries.Add(new TaskRow(_tasks));
        _tabs =
        [
            (MusicTab, Music), (SearchTab, Search), (LaunchTab, Launch), (NotesTab, Notes), (TasksTab, Tasks),
            (CalendarTab, Calendar), (ClipboardTab, Clips), (ControlsTab, Controls), (WidgetsTab, Widgets),
        ];

        _glass = new GlassBackdrop(Glass) { VisibleInCaptures = _settings.VisibleInCaptures };
        _media = new MediaService(Dispatcher);
        _media.Changed += OnMediaChanged;
        Music.Media = _media;
        Music.Settings = Widgets.Settings = _settings;
        Tasks.Store = Calendar.Store = _tasks;
        Search.Opened += Collapse;
        Controls.Opened += Collapse;
        MusicTab.IsChecked = true;

        _hoverTimer.Tick += (_, _) => TrackCursor();
        _statusTimer.Tick += (_, _) => UpdateStatus();
    }

    public bool? UseDock
    {
        get => _settings.UseDock;
        set
        {
            _settings.UseDock = value;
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

    /// <summary>Người dùng bấm nút Cập nhật.</summary>
    public event Action? UpdateRequested;

    public void SaveNotes() => Notes.Save();

    public void ShowUpdate(string version)
    {
        _updateVersion = version;
        UpdateButton.ToolTip = $"Cập nhật lên MyIsland {version}";
        UpdateButton.Visibility = Visibility.Visible;
        ShowMessage($"Có bản MyIsland {version}, trỏ vào đây để cập nhật");
        UpdateActivity();
    }

    private void OnUpdateClick(object sender, RoutedEventArgs e)
    {
        UpdateButton.IsEnabled = false;
        UpdateButton.Content = "Đang cập nhật...";
        Notes.Save();
        UpdateRequested?.Invoke();
    }

    public void ShowMessage(string text)
    {
        if (!_isExpanded) ShowPopup("\uE946", text);
    }

    public void ToggleUserHidden()
    {
        _hiddenByUser = !_hiddenByUser;
        UpdateVisibility();
    }

    protected override async void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(_hwnd)!.AddHook(OnWindowMessage);
        Native.HideFromAltTab(_hwnd);
        Native.SetNoActivate(_hwnd, true);
        Native.AddClipboardFormatListener(_hwnd);
        // Alt+Space; thất bại khi app khác (như PowerToys Run) đã giữ phím này.
        const uint altNoRepeat = 0x4001, space = 0x20;
        bool hotKeyReady = Native.RegisterHotKey(_hwnd, SearchHotKey, altNoRepeat, space);

        PlaceAtTopCenter();
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        // Chưa ẩn/hiện ở đây: cửa sổ còn đang được tạo. Lần kiểm tra đầu là từ bộ đếm giờ.
        _volume = AudioVolume.Get();
        UpdateActivity();
        _glass.Start(_hwnd);
        _statusTimer.Start();
        _hoverTimer.Start();
        ShowPopup("\uE73E", hotKeyReady
            ? $"MyIsland {App.Version} đã sẵn sàng" : $"MyIsland {App.Version}, Alt+Space đang bận", seconds: 5);
        await _media.StartAsync();
    }

    protected override void OnClosed(EventArgs e)
    {
        Native.UnregisterHotKey(_hwnd, SearchHotKey);
        Native.RemoveClipboardFormatListener(_hwnd);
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

    private IntPtr OnWindowMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WM_CLIPBOARDUPDATE) _ = Clips.ReadClipboardAsync();
        if (message == WM_HOTKEY && wParam.ToInt32() == SearchHotKey) ToggleSearch();
        return IntPtr.Zero;
    }

    public void OpenCalendar() => OpenTab(CalendarTab);
    public void OpenControls() => OpenTab(ControlsTab);

    private void OpenTab(RadioButton tab)
    {
        if (!IsVisible) return;
        tab.IsChecked = true;
        Expand();
        _lastInside = DateTime.UtcNow.AddSeconds(3); // Chờ chuột đi từ dock lên đảo.
    }

    private void ToggleSearch()
    {
        if (!IsVisible) return;
        if (_isExpanded && SearchTab.IsChecked == true && HasKeyboard)
        {
            Collapse();
            return;
        }
        OpenSearch();
    }

    public void OpenSearch()
    {
        if (!IsVisible) return;
        SearchTab.IsChecked = true;
        Expand();
        AcceptKeyboard();
        // Ô tìm kiếm chỉ nhận được bàn phím sau khi đã hiện ra.
        Dispatcher.InvokeAsync(Search.FocusQuery, DispatcherPriority.Input);
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) => Dispatcher.InvokeAsync(PlaceAtTopCenter);

    private void PlaceAtTopCenter()
    {
        Left = (SystemParameters.PrimaryScreenWidth - Width) / 2;
        Top = 0;
    }

    private void UpdateStatus()
    {
        _hiddenByFullscreen = Native.IsFullscreenAppOnSameMonitor(_hwnd);
        UpdateVisibility();

        if (Widgets.TickTimer()) Notify("\uE916", "Hết giờ!");
        foreach (TaskItem task in _tasks.TakeDueReminders()) Notify("\uEA8F", task.Text);

        var volume = AudioVolume.Get();
        if (volume != _volume)
        {
            _volume = volume;
            if (volume is { } v && !_isExpanded)
                ShowPopup(ControlsView.VolumeGlyph(volume), v.Muted ? "Tắt tiếng" : $"{Math.Round(v.Level * 100)}%",
                    v.Level * 100, seconds: 1.5);
        }
        if (_isExpanded) Controls.UpdateVolume(volume);

        UpdateActivity();
        if (!_isExpanded && Popup.IsVisible && DateTime.UtcNow > _popupUntil) ShowCompact();
    }

    // Phần thu gọn ưu tiên hẹn giờ, rồi tới bài đang phát, cuối cùng là bản mới đang chờ.
    private void UpdateActivity()
    {
        ClockText.Text = DateTime.Now.ToString("HH:mm");
        string activity = Widgets.Remaining is not null ? "\u23F1 " + Widgets.FormatRemaining()
            : _nowPlaying.Length > 0 ? _nowPlaying
            : _updateVersion.Length > 0 ? $"Có bản mới {_updateVersion}" : "";
        bool widthChanges = activity.Length > 0 != ActivityText.Text.Length > 0;
        ActivityText.Text = activity;
        ActivityText.Visibility = activity.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (widthChanges && Compact.Visibility == Visibility.Visible) ShowCompact();
    }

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
        _nowPlaying = info is { IsPlaying: true, Title.Length: > 0 } ? info.Title : "";
        UpdateActivity();
    }

    private void OnTabChecked(object sender, RoutedEventArgs e)
    {
        foreach (var (tab, view) in _tabs)
            view.Visibility = tab.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnIslandSizeChanged(object sender, SizeChangedEventArgs e) =>
        Glass.CornerRadius = Tint.CornerRadius = new CornerRadius(Math.Min(Island.ActualHeight / 2, MaxCornerRadius));

    // Bấm vào ô gõ thì cửa sổ mới nhận bàn phím; các nút khác không lấy focus của app đang dùng.
    private void OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (FindTextBox(e.OriginalSource as DependencyObject) is not null) AcceptKeyboard();
    }

    private static TextBox? FindTextBox(DependencyObject? element)
    {
        while (element is not null and not TextBox)
            element = element is System.Windows.Media.Visual
                ? System.Windows.Media.VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);
        return element as TextBox;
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
        ShowOnly(Expanded);
        AnimateTo(ExpandedWidth, ExpandedHeight);
        _glass.SetFast(true);
    }

    private void Collapse()
    {
        if (!_isExpanded) return;
        _isExpanded = false;
        Notes.Save();
        ReturnKeyboard();
        ShowCompact();
        _glass.SetFast(false);
    }

    private void ShowCompact()
    {
        ShowOnly(Compact);
        AnimateTo(ActivityText.Text.Length > 0 ? ActivityWidth : CompactWidth, CompactHeight);
    }

    private void Notify(string glyph, string text)
    {
        SystemSounds.Exclamation.Play();
        if (_isExpanded) Collapse();
        ShowPopup(glyph, text, seconds: 8);
    }

    /// <summary>Báo tin ngắn trên đảo khi đang thu gọn.</summary>
    private void ShowPopup(string glyph, string text, double? level = null, double seconds = 4)
    {
        PopupGlyph.Text = glyph;
        PopupText.Text = text;
        PopupLevel.Visibility = level is null ? Visibility.Collapsed : Visibility.Visible;
        PopupLevel.Value = level ?? 0;
        _popupUntil = DateTime.UtcNow.AddSeconds(seconds);
        ShowOnly(Popup);
        AnimateTo(PopupWidth, PopupHeight);
    }

    private void ShowOnly(FrameworkElement shown)
    {
        foreach (FrameworkElement part in (FrameworkElement[])[Compact, Popup, Expanded])
            part.Visibility = part == shown ? Visibility.Visible : Visibility.Collapsed;
        shown.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(260)));
    }

    private void AnimateTo(double width, double height)
    {
        var duration = TimeSpan.FromMilliseconds(320);
        // Nảy nhẹ quá đích rồi dừng, cho cảm giác mềm.
        var easing = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.18 };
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

        // Đang gõ, hoặc đang giữ chuột kéo thanh trượt, thì giữ đảo mở dù chuột đã rời đi.
        bool typing = HasKeyboard && Keyboard.FocusedElement is TextBox;
        if (typing || Mouse.Captured is not null || IsCursorOverIsland())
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

    // Không dùng IsActive: WPF có thể báo đang hoạt động dù bàn phím vẫn thuộc app khác.
    private bool HasKeyboard => Native.GetForegroundWindow() == _hwnd;

    private void AcceptKeyboard()
    {
        if (HasKeyboard) return;
        _previousWindow = Native.GetForegroundWindow();
        Native.SetNoActivate(_hwnd, false);
        Native.TakeForeground(_hwnd);
        Activate();
    }

    private void ReturnKeyboard()
    {
        bool hadKeyboard = HasKeyboard;
        Keyboard.ClearFocus();
        Native.SetNoActivate(_hwnd, true);
        if (hadKeyboard && _previousWindow != IntPtr.Zero) Native.SetForegroundWindow(_previousWindow);
        _previousWindow = IntPtr.Zero;
    }
}
