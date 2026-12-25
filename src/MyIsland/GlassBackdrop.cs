using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MyIsland;

/// <summary>
/// Nền kính mờ: chụp phần màn hình phía sau đảo, thu nhỏ, làm mờ rồi vẽ lại.
/// Ảnh chỉ nằm trong bộ nhớ, không ghi ra đĩa.
/// </summary>
public sealed class GlassBackdrop
{
    private const int Shrink = 3;       // Ảnh nhỏ hơn 3 lần mỗi chiều; đủ nét vì đằng nào cũng làm mờ.
    private const double EdgeBand = 20; // Bề dày mép kính có bẻ cong, và độ lệch lớn nhất (đơn vị WPF).
    private const double EdgeBend = 15;
    private static readonly Brush Fallback = new SolidColorBrush(Color.FromRgb(0x2A, 0x2A, 0x32));

    private readonly Border _surface;
    private readonly int _blur;
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Render);
    private readonly ImageBrush _brush = new() { Stretch = Stretch.Fill };
    private IntPtr _hwnd;
    private byte[] _lastRaw = [];
    private bool _supported;
    private bool _busy;
    private bool _visibleInCaptures;
    private bool _fast;
    private bool _isLight;

    /// <param name="blur">1-2 là kính trong thấy rõ phía sau; 4-5 là kính mờ cho chỗ có nhiều chữ.</param>
    public GlassBackdrop(Border surface, int blur)
    {
        _surface = surface;
        _blur = blur;
        _surface.Background = Fallback;
        RenderOptions.SetBitmapScalingMode(_brush, BitmapScalingMode.HighQuality);
        _timer.Tick += async (_, _) => await RefreshAsync();
    }

    /// <summary>
    /// Mặc định đảo không xuất hiện trong ảnh chụp màn hình. Bật lên thì đảo hiện trong ảnh chụp,
    /// đổi lại nền chỉ cập nhật mỗi giây.
    /// </summary>
    public bool VisibleInCaptures
    {
        get => _visibleInCaptures;
        set
        {
            _visibleInCaptures = value;
            if (_supported) Native.SetExcludedFromCapture(_hwnd, !value);
            UpdateInterval();
        }
    }

    /// <summary>Nền phía sau vừa chuyển sang sáng (true) hoặc tối (false).</summary>
    public event Action<bool>? LightChanged;

    public void Start(IntPtr hwnd)
    {
        _hwnd = hwnd;
        _supported = Native.SetExcludedFromCapture(hwnd, true);
        if (!_supported) return; // Windows cũ: giữ nền màu đặc.
        if (_visibleInCaptures) Native.SetExcludedFromCapture(hwnd, false);
        UpdateInterval();
        _timer.Start();
    }

    public void Stop() => _timer.Stop();

    /// <summary>Đang được dùng thì cập nhật nhanh hơn.</summary>
    public void SetFast(bool fast)
    {
        _fast = fast;
        UpdateInterval();
        if (_supported) _ = RefreshAsync();
    }

    private const double FastInterval = 66;
    private const double SlowInterval = 250;
    private const double IdleInterval = 1000;

    private void UpdateInterval() =>
        _timer.Interval = TimeSpan.FromMilliseconds(_visibleInCaptures ? IdleInterval : _fast ? FastInterval : SlowInterval);

    // Phía sau không đổi thì thưa dần tới một lần mỗi giây; vừa đổi là nhanh trở lại.
    private void Adapt(bool changed)
    {
        if (_visibleInCaptures || _fast) return;
        double next = changed ? SlowInterval : Math.Min(IdleInterval, _timer.Interval.TotalMilliseconds * 1.4);
        if (Math.Abs(next - _timer.Interval.TotalMilliseconds) > 1) _timer.Interval = TimeSpan.FromMilliseconds(next);
    }

    private async Task RefreshAsync()
    {
        if (_busy || !_surface.IsVisible || !TryGetArea(out Int32Rect area, out double scale)) return;
        _busy = true;
        try
        {
            if (_visibleInCaptures)
            {
                Native.SetExcludedFromCapture(_hwnd, true);
                await Task.Delay(50); // Chờ Windows vẽ lại màn hình không có dock.
            }
            // Đọc màn hình mất vài mili giây; làm ở luồng nền để chuyển động không bị khựng.
            byte[] last = _lastRaw;
            double radius = _surface.CornerRadius.TopLeft;
            Frame? frame = await Task.Run(() => Capture(area, scale, radius, _blur, last));
            if (_visibleInCaptures) Native.SetExcludedFromCapture(_hwnd, false);
            Adapt(changed: frame is not null);
            if (frame is null) return;

            _lastRaw = frame.Raw;
            _brush.ImageSource = frame.Image;
            if (_surface.Background != _brush) _surface.Background = _brush;
            // Hai ngưỡng khác nhau để không đổi qua đổi lại khi độ sáng ở lưng chừng.
            bool light = _isLight ? frame.Brightness > 0.6 : frame.Brightness > 0.72;
            if (light == _isLight) return;
            _isLight = light;
            LightChanged?.Invoke(light);
        }
        finally
        {
            _busy = false;
        }
    }

    private bool TryGetArea(out Int32Rect area, out double scale)
    {
        area = default;
        scale = 1;
        if (PresentationSource.FromVisual(_surface) is not HwndSource) return false;
        Point topLeft = _surface.PointToScreen(new Point(0, 0));
        Point bottomRight = _surface.PointToScreen(new Point(_surface.ActualWidth, _surface.ActualHeight));
        int width = (int)(bottomRight.X - topLeft.X), height = (int)(bottomRight.Y - topLeft.Y);
        if (width <= 0 || height <= 0) return false;
        scale = VisualTreeHelper.GetDpi(_surface).DpiScaleX;
        area = new Int32Rect((int)topLeft.X, (int)topLeft.Y, width, height);
        return true;
    }

    private sealed record Frame(byte[] Raw, BitmapSource Image, double Brightness);

    // Trả về null khi màn hình phía sau không đổi, khỏi phải vẽ lại.
    private static Frame? Capture(Int32Rect area, double scale, double radius, int blur, byte[] last)
    {
        // Độ phóng càng cao thì thu nhỏ càng nhiều, để việc tính toán không tăng theo.
        double shrink = Shrink * scale;
        int width = Math.Max(4, (int)(area.Width / shrink)), height = Math.Max(4, (int)(area.Height / shrink));
        int margin = (int)Math.Ceiling(EdgeBend / Shrink) + 1, border = (int)Math.Round(margin * shrink);
        int fullWidth = width + margin * 2, fullHeight = height + margin * 2;
        var wider = new Int32Rect(area.X - border, area.Y - border, area.Width + border * 2, area.Height + border * 2);
        byte[] raw = new byte[fullWidth * fullHeight * 4];
        if (!Native.CaptureScreen(wider, fullWidth, fullHeight, raw) || raw.AsSpan().SequenceEqual(last)) return null;

        byte[] pixels = (byte[])raw.Clone();
        var screen = System.Windows.Forms.Screen.FromRectangle(new System.Drawing.Rectangle(area.X, area.Y, area.Width, area.Height)).Bounds;
        LiquidGlass.FillOutside(pixels, fullWidth, fullHeight,
            Math.Max(0, (int)Math.Ceiling((screen.Left - wider.X) / shrink)), Math.Max(0, (int)Math.Ceiling((screen.Top - wider.Y) / shrink)),
            Math.Min(fullWidth, (int)((screen.Right - wider.X) / shrink)), Math.Min(fullHeight, (int)((screen.Bottom - wider.Y) / shrink)));
        Blur.Apply(pixels, fullWidth, fullHeight, blur);
        Blur.Saturate(pixels, 1.4);
        byte[] glass = LiquidGlass.Refract(pixels, margin, width, height, radius / Shrink, EdgeBand / Shrink, EdgeBend / Shrink);
        BitmapSource image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, glass, width * 4);
        image.Freeze();
        return new Frame(raw, image, Blur.Brightness(glass));
    }
}
