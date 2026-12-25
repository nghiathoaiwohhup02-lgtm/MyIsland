using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace MyIsland;

/// <summary>Một icon trên dock, có chấm báo đang chạy và biết nảy lên khi mở app.</summary>
public sealed class DockTile : Button
{
    public const double DotSpace = 7;
    private readonly Image _image = new() { Stretch = Stretch.Uniform };
    private readonly Ellipse _dot = new()
    {
        Width = 4, Height = 4, Fill = Brushes.White, Opacity = 0.9, Visibility = Visibility.Hidden,
        VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 1),
    };
    private readonly TranslateTransform _bounce = new();
    private readonly ScaleTransform _press = new();
    // Icon vẽ sẵn ở vài cỡ. Mỗi lúc dùng cỡ sát nhất, nên không bao giờ phải thu nhỏ nhiều và không bị răng cưa.
    private static readonly double[] Levels = [1, 1.15, 1.35, 1.6];
    private readonly ImageSource?[] _levels = new ImageSource?[Levels.Length];
    private ImageSource? _icon;
    private int _pixels;
    private int _level = -1;
    private double _scale = 0.05;
    private bool _pressed;

    public DockTile(string label, ImageSource? icon)
    {
        Focusable = false;
        AllowDrop = true;
        Template = PlainTemplate;
        Icon = icon;
        _image.Margin = new Thickness(0, 0, 0, DotSpace);
        _image.RenderTransformOrigin = new Point(0.5, 0.5);
        _image.RenderTransform = new TransformGroup { Children = { _press, _bounce } };
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.Linear);
        Content = new Grid { Background = Brushes.Transparent, Children = { _image, _dot } };
        Label = label;
    }

    /// <summary>Độ phóng to hiện tại; icon mới bắt đầu từ gần 0 rồi lớn dần.</summary>
    public double Scale
    {
        get => _scale;
        set
        {
            _scale = value;
            UseLevel();
        }
    }

    /// <summary>Cạnh của icon khi không phóng to, theo điểm ảnh thật.</summary>
    public int Pixels
    {
        set
        {
            if (_pixels == value) return;
            _pixels = value;
            DrawLevels();
        }
    }

    private void DrawLevels()
    {
        for (int i = 0; i < Levels.Length; i++)
            _levels[i] = _icon is null || _pixels == 0 ? null : TileArt.Fit(_icon, (int)Math.Round(_pixels * Levels[i]));
        _level = -1;
        UseLevel();
    }

    private void UseLevel()
    {
        int level = Array.FindIndex(Levels, l => l >= _scale - 0.005);
        if (level < 0) level = Levels.Length - 1;
        if (level == _level) return;
        _level = level;
        _image.Source = _levels[level];
    }

    public DockItem? Item { get; init; }
    public System.ComponentModel.PropertyChangedEventHandler? ItemChanged { get; set; }

    public string Label
    {
        get => AutomationProperties.GetName(this);
        set => AutomationProperties.SetName(this, value);
    }

    public ImageSource? Icon
    {
        set
        {
            _icon = value;
            DrawLevels();
        }
    }

    public bool IsRunning
    {
        set => _dot.Visibility = value ? Visibility.Visible : Visibility.Hidden;
    }

    public Brush DotColor
    {
        set => _dot.Fill = value;
    }

    protected override void OnPreviewMouseLeftButtonDown(System.Windows.Input.MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonDown(e);
        Press(0.86, 0.72, TimeSpan.FromMilliseconds(90), new CubicEase { EasingMode = EasingMode.EaseOut });
    }

    protected override void OnPreviewMouseLeftButtonUp(System.Windows.Input.MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonUp(e);
        Release();
    }

    protected override void OnMouseLeave(System.Windows.Input.MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (_pressed) Release();
    }

    private void Release() =>
        Press(1, 1, TimeSpan.FromMilliseconds(320), new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.7 });

    private void Press(double scale, double opacity, TimeSpan duration, IEasingFunction easing)
    {
        _pressed = scale < 1;
        var animation = new DoubleAnimation(scale, duration) { EasingFunction = easing };
        _press.BeginAnimation(ScaleTransform.ScaleXProperty, animation);
        _press.BeginAnimation(ScaleTransform.ScaleYProperty, animation);
        _image.BeginAnimation(OpacityProperty, new DoubleAnimation(opacity, TimeSpan.FromMilliseconds(120)));
    }

    public void Bounce()
    {
        var hop = new DoubleAnimation(0, -24, TimeSpan.FromMilliseconds(300))
        {
            AutoReverse = true,
            RepeatBehavior = new RepeatBehavior(8),
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
        };
        _bounce.BeginAnimation(TranslateTransform.YProperty, hop);
    }

    public void StopBounce() =>
        _bounce.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(150)));

    private static readonly ControlTemplate PlainTemplate = new(typeof(Button))
    {
        VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)),
    };
}

/// <summary>Xếp icon thành hàng, đáy thẳng nhau, mỗi icon rộng theo độ phóng to của nó.</summary>
public sealed class DockStrip : Panel
{
    /// <summary>Được làm tròn theo điểm ảnh của từng màn hình, để icon phía sau nó không lệch nửa điểm.</summary>
    public double SeparatorWidth { get; set; } = 15;
    public double IconSize { get; set; } = 50;

    /// <summary>Bề rộng khi không icon nào phóng to.</summary>
    public double RestWidth => InternalChildren.Cast<UIElement>().Sum(c => c is DockTile ? IconSize : SeparatorWidth);

    /// <summary>Bề rộng với độ phóng to hiện tại.</summary>
    public double CurrentWidth => InternalChildren.Cast<UIElement>().Sum(c => c is DockTile t ? IconSize * t.Scale : SeparatorWidth);

    private Size SizeOf(UIElement child) => child is DockTile tile
        ? new Size(IconSize * tile.Scale, IconSize * tile.Scale + DockTile.DotSpace)
        : new Size(SeparatorWidth, IconSize);

    protected override Size MeasureOverride(Size available)
    {
        double width = 0, height = 0;
        foreach (UIElement child in InternalChildren)
        {
            Size size = SizeOf(child);
            child.Measure(size);
            width += size.Width;
            height = Math.Max(height, size.Height);
        }
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        double x = 0;
        foreach (UIElement child in InternalChildren)
        {
            Size size = SizeOf(child);
            child.Arrange(new Rect(new Point(x, final.Height - size.Height), size));
            x += size.Width;
        }
        return final;
    }
}
