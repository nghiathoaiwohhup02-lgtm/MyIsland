using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace MyIsland;

/// <summary>Dock kính mờ nằm đúng chỗ taskbar Windows.</summary>
public partial class DockWindow : Window
{
    private static readonly TimeSpan TaskbarPeek = TimeSpan.FromSeconds(12);

    private readonly IslandWindow _island;
    private readonly DockItems _dock = new();
    private readonly GlassBackdrop _glass;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private IntPtr _hwnd;
    private DateTime _showTaskbarUntil;
    private Point _dragStart;
    private bool _dragging;

    public DockWindow(IslandWindow island)
    {
        InitializeComponent();
        _island = island;
        _glass = new GlassBackdrop(Glass) { VisibleInCaptures = island.VisibleInCaptures };
        Apps.ItemsSource = _dock.Items;
        _timer.Tick += (_, _) => UpdateDock();
    }

    /// <summary>Người dùng chọn tắt dock từ menu chuột phải.</summary>
    public event Action? TurnOffRequested;

    public bool VisibleInCaptures
    {
        set => _glass.VisibleInCaptures = value;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;
        Native.HideFromAltTab(_hwnd);
        Native.SetNoActivate(_hwnd, true);
        _glass.Start(_hwnd);
        Taskbar.StartGuard();
        Taskbar.Hide();
        UpdateClock();
        _timer.Start();
    }

    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        Taskbar.Show();
        base.OnClosed(e);
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        Native.SetNoActivate(_hwnd, true);
    }

    private void UpdateDock()
    {
        // Windows tự hiện lại taskbar trong vài trường hợp (mở Start, Explorer khởi động lại).
        bool peeking = DateTime.UtcNow < _showTaskbarUntil;
        if (!peeking) Taskbar.Hide();

        bool shouldShow = !peeking && !Native.IsFullscreenAppOnSameMonitor(_hwnd);
        if (shouldShow != IsVisible)
        {
            if (shouldShow) Show();
            else Hide();
        }
        if (!shouldShow) return;
        if (!_dragging) _dock.Refresh(Native.GetForegroundWindow());
        UpdateClock();
        Place();
    }

    private void UpdateClock()
    {
        TimeText.Text = DateTime.Now.ToString("HH:mm");
        DateText.Text = DateTime.Now.ToString("dd/MM/yyyy");
        VolumeButton.Content = ControlsView.VolumeGlyph(AudioVolume.Get());
        var power = System.Windows.Forms.SystemInformation.PowerStatus;
        bool hasBattery = power.BatteryChargeStatus is not (System.Windows.Forms.BatteryChargeStatus.NoSystemBattery
            or System.Windows.Forms.BatteryChargeStatus.Unknown);
        BatteryText.Visibility = hasBattery ? Visibility.Visible : Visibility.Collapsed;
        if (hasBattery) BatteryText.Text = $"{Math.Round(power.BatteryLifePercent * 100)}%";
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => Place();

    private void Place()
    {
        if (PresentationSource.FromVisual(this)?.CompositionTarget is not { } target) return;
        double height = 48, bottom = SystemParameters.PrimaryScreenHeight;
        // Taskbar ở mép dưới thì nằm gọn trong chỗ của nó; ở mép khác thì dock vẫn ở mép dưới.
        if (Taskbar.Bounds() is { } bar && bar.Width > bar.Height)
        {
            Point end = target.TransformFromDevice.Transform(new Point(bar.X, bar.Y + bar.Height));
            if (Math.Abs(end.Y - bottom) < 2) height = bar.Height * target.TransformFromDevice.M22;
        }
        double left = Math.Max(0, (SystemParameters.PrimaryScreenWidth - ActualWidth) / 2);
        double top = bottom - height + Math.Max(0, (height - ActualHeight) / 2);
        if (Math.Abs(Left - left) > 0.5 || double.IsNaN(Left)) Left = left;
        if (Math.Abs(Top - top) > 0.5 || double.IsNaN(Top)) Top = top;
    }

    private static DockItem? ItemOf(object sender) => (sender as FrameworkElement)?.DataContext as DockItem;

    private void OnAppClick(object sender, RoutedEventArgs e)
    {
        if (ItemOf(sender) is not { } item) return;
        if (!item.IsRunning || Keyboard.Modifiers == ModifierKeys.Shift)
        {
            Launch(item);
        }
        else if (item.Windows is [var window])
        {
            if (window.Handle == Native.GetForegroundWindow()) AppWindows.Minimize(window.Handle);
            else AppWindows.Activate(window.Handle);
        }
        else
        {
            var menu = new ContextMenu();
            foreach (AppWindow w in item.Windows) AddCommand(menu, w.Title, () => AppWindows.Activate(w.Handle));
            Open(menu, sender);
        }
    }

    private void OnAppMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Middle && ItemOf(sender) is { } item) Launch(item);
    }

    private void Launch(DockItem item, string? arguments = null)
    {
        try
        {
            item.App.Launch(arguments ?? item.Arguments);
        }
        catch (Exception ex) when (ex is Win32Exception or FileNotFoundException)
        {
            Storage.Log(ex);
            _island.ShowMessage($"Không mở được {item.Name}");
        }
    }

    private void OnAppRightClick(object sender, MouseButtonEventArgs e)
    {
        if (ItemOf(sender) is not { } item) return;
        e.Handled = true;
        var menu = new ContextMenu();
        AddCommand(menu, item.IsRunning ? "Mở cửa sổ mới" : "Mở", () => Launch(item));
        AddCommand(menu, item.IsPinned ? "Bỏ ghim khỏi dock" : "Ghim vào dock", () => _dock.SetPinned(item, !item.IsPinned));
        if (item.IsRunning)
        {
            AddCommand(menu, item.Windows.Count > 1 ? $"Đóng {item.Windows.Count} cửa sổ" : "Đóng cửa sổ", () =>
            {
                foreach (AppWindow window in item.Windows) AppWindows.Close(window.Handle);
            });
        }
        AddDockCommands(menu);
        Open(menu, sender);
    }

    private void OnDockRightClick(object sender, MouseButtonEventArgs e)
    {
        var menu = new ContextMenu();
        AddCommand(menu, "Task Manager", () => Process.Start(new ProcessStartInfo("taskmgr.exe") { UseShellExecute = true })?.Dispose());
        AddDockCommands(menu);
        Open(menu, Bar);
    }

    private void AddDockCommands(ContextMenu menu)
    {
        menu.Items.Add(new Separator());
        AddCommand(menu, "Tắt dock, dùng lại taskbar Windows", () => TurnOffRequested?.Invoke());
        AddCommand(menu, "Thoát MyIsland", () => Application.Current.Shutdown());
    }

    private static void AddCommand(ContextMenu menu, string text, Action action)
    {
        var item = new MenuItem { Header = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis } };
        item.Click += (_, _) => action();
        menu.Items.Add(item);
    }

    private void Open(ContextMenu menu, object target)
    {
        // Menu chỉ tự đóng khi bấm ra ngoài nếu cửa sổ này đang được chọn.
        Native.SetNoActivate(_hwnd, false);
        Native.TakeForeground(_hwnd);
        menu.PlacementTarget = (UIElement)target;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Top;
        menu.VerticalOffset = -8;
        menu.IsOpen = true;
    }

    private void OnAppMouseDown(object sender, MouseButtonEventArgs e) => _dragStart = e.GetPosition(this);

    private void OnAppMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragging || ItemOf(sender) is not { } item) return;
        Vector moved = e.GetPosition(this) - _dragStart;
        if (Math.Abs(moved.X) < 8 && Math.Abs(moved.Y) < 8) return;
        _dragging = true;
        try
        {
            DragDrop.DoDragDrop((DependencyObject)sender, new DataObject(typeof(DockItem), item), DragDropEffects.Move);
        }
        finally
        {
            _dragging = false;
        }
    }

    private void OnAppDragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        e.Effects = e.Data.GetDataPresent(typeof(DockItem)) ? DragDropEffects.Move
            : CanOpenFiles(sender, e.Data) ? e.AllowedEffects & (DragDropEffects.Link | DragDropEffects.Copy)
            : DragDropEffects.None;
    }

    private void OnAppDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (ItemOf(sender) is not { } target) return;
        if (e.Data.GetData(typeof(DockItem)) is DockItem moved)
            _dock.Move(moved, target);
        else if (CanOpenFiles(sender, e.Data) && e.Data.GetData(DataFormats.FileDrop) is string[] files)
            Launch(target, string.Join(' ', files.Select(f => $"\"{f}\"")));
    }

    // Thả file lên một app để mở bằng app đó; app dạng gói không nhận được tham số theo cách này.
    private static bool CanOpenFiles(object sender, IDataObject data) =>
        ItemOf(sender) is { App.IsPackaged: false } && data.GetDataPresent(DataFormats.FileDrop);

    private void OnStart(object sender, RoutedEventArgs e) => Native.PressWindowsKey();
    private void OnSearch(object sender, RoutedEventArgs e) => _island.OpenSearch();
    private void OnControls(object sender, RoutedEventArgs e) => _island.OpenControls();
    private void OnCalendar(object sender, RoutedEventArgs e) => _island.OpenCalendar();

    // Windows 11 mở thông báo bằng Win+N, Windows 10 bằng Win+A.
    private void OnNotifications(object sender, RoutedEventArgs e) =>
        Native.PressWindowsKey(Environment.OSVersion.Version.Build >= 22000 ? 'N' : 'A');

    private void OnShowTaskbar(object sender, RoutedEventArgs e)
    {
        _showTaskbarUntil = DateTime.UtcNow + TaskbarPeek;
        Hide();
        Taskbar.Show();
    }
}
