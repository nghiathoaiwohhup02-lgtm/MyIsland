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
    private const int Shrink = 8;
    private static readonly Brush Fallback = new SolidColorBrush(Color.FromRgb(0x2A, 0x2A, 0x32));

    private readonly Border _surface;
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Render);
    private readonly ImageBrush _brush = new() { Stretch = Stretch.Fill };
    private IntPtr _hwnd;
    private byte[] _lastRaw = [];
    private bool _supported;
    private bool _busy;
    private bool _visibleInCaptures;
    private bool _fast;
    private bool _isLight;

    public GlassBackdrop(Border surface)
    {
        _surface = surface;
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

    /// <summary>Đảo đang mở thì cập nhật nhanh hơn.</summary>
    public void SetFast(bool fast)
    {
        _fast = fast;
        UpdateInterval();
        if (_supported) _ = RefreshAsync();
    }

    private void UpdateInterval() =>
        _timer.Interval = TimeSpan.FromMilliseconds(_visibleInCaptures ? 1000 : _fast ? 66 : 200);

    private async Task RefreshAsync()
    {
        if (_busy || !_surface.IsVisible) return;
        _busy = true;
        try
        {
            if (_visibleInCaptures)
            {
                Native.SetExcludedFromCapture(_hwnd, true);
                await Task.Delay(50); // Chờ Windows vẽ lại màn hình không có đảo.
            }
            Capture();
            if (_visibleInCaptures) Native.SetExcludedFromCapture(_hwnd, false);
        }
        finally
        {
            _busy = false;
        }
    }

    private void Capture()
    {
        if (PresentationSource.FromVisual(_surface) is not HwndSource) return;
        Point topLeft = _surface.PointToScreen(new Point(0, 0));
        Point bottomRight = _surface.PointToScreen(new Point(_surface.ActualWidth, _surface.ActualHeight));
        var area = new Int32Rect((int)topLeft.X, (int)topLeft.Y,
            (int)(bottomRight.X - topLeft.X), (int)(bottomRight.Y - topLeft.Y));
        if (area.Width <= 0 || area.Height <= 0) return;

        int width = Math.Max(4, area.Width / Shrink), height = Math.Max(4, area.Height / Shrink);
        byte[] pixels = new byte[width * height * 4];
        if (!Native.CaptureScreen(area, width, height, pixels)) return;

        // Màn hình phía sau không đổi thì khỏi vẽ lại.
        if (pixels.AsSpan().SequenceEqual(_lastRaw) && _surface.Background == _brush) return;
        _lastRaw = (byte[])pixels.Clone();

        Blur.Apply(pixels, width, height, 2);
        Blur.Saturate(pixels, 1.35);
        // Hai ngưỡng khác nhau để không đổi qua đổi lại khi độ sáng ở lưng chừng.
        double brightness = Blur.Brightness(pixels);
        bool light = _isLight ? brightness > 0.6 : brightness > 0.72;
        if (light != _isLight)
        {
            _isLight = light;
            LightChanged?.Invoke(light);
        }
        BitmapSource image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, width * 4);
        image.Freeze();
        _brush.ImageSource = image;
        _surface.Background = _brush;
    }
}
