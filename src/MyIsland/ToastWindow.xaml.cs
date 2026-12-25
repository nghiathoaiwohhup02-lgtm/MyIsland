using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace MyIsland;

/// <summary>Tin ngắn hiện vài giây phía trên dock.</summary>
public partial class ToastWindow : Window
{
    private readonly GlassBackdrop _glass;
    private readonly DispatcherTimer _timer = new();
    private Action? _clicked;
    private IntPtr _hwnd;
    private PanelAnchor _anchor;

    public ToastWindow()
    {
        InitializeComponent();
        _glass = new GlassBackdrop(Glass, blur: 4);
        _timer.Tick += (_, _) => HideNow();
    }

    /// <summary>Chỗ hiện tin: phía trên dock của màn hình đang có chuột.</summary>
    public Func<PanelAnchor> Anchor { get; set; } = null!;

    public bool VisibleInCaptures
    {
        set => _glass.VisibleInCaptures = value;
    }

    public void Show(string glyph, string message, double seconds, Action? clicked = null)
    {
        Glyph.Text = glyph;
        Message.Text = message;
        _clicked = clicked;
        Cursor = clicked is null ? Cursors.Arrow : Cursors.Hand;
        _timer.Stop();
        _timer.Interval = TimeSpan.FromSeconds(seconds);
        _timer.Start();
        _anchor = Anchor();
        if (IsVisible)
        {
            Place();
            return;
        }
        Show();
        Place();
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        IntPtr hwnd = _hwnd = new WindowInteropHelper(this).Handle;
        Native.HideFromAltTab(hwnd);
        Native.SetNoActivate(hwnd, true);
        _glass.Start(hwnd);
    }

    private void HideNow()
    {
        _timer.Stop();
        Hide();
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => Place();

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Dispatcher.InvokeAsync(Place);
    }

    private void Place()
    {
        double scale = _anchor.Screen.Scale;
        if (_hwnd == IntPtr.Zero || scale <= 0) return;
        Native.Place(_hwnd, _anchor.Screen.Bounds.Left + (_anchor.Screen.Bounds.Width - ActualWidth * scale) / 2,
            _anchor.Bottom - (ActualHeight + 12) * scale);
    }

    private void OnClick(object sender, MouseButtonEventArgs e)
    {
        HideNow();
        _clicked?.Invoke();
    }
}
