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

    public ToastWindow()
    {
        InitializeComponent();
        _glass = new GlassBackdrop(Glass);
        _timer.Tick += (_, _) => HideNow();
    }

    public Func<double> DockTop { get; set; } = () => SystemParameters.WorkArea.Bottom;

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
        if (IsVisible) return;
        Show();
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        Native.HideFromAltTab(hwnd);
        Native.SetNoActivate(hwnd, true);
        _glass.Start(hwnd);
    }

    private void HideNow()
    {
        _timer.Stop();
        Hide();
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        Left = (SystemParameters.PrimaryScreenWidth - ActualWidth) / 2;
        Top = DockTop() - ActualHeight - 12;
    }

    private void OnClick(object sender, MouseButtonEventArgs e)
    {
        HideNow();
        _clicked?.Invoke();
    }
}
