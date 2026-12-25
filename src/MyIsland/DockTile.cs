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

    public DockTile(string label, ImageSource icon)
    {
        Focusable = false;
        AllowDrop = true;
        Template = PlainTemplate;
        _image.Source = icon;
        _image.Margin = new Thickness(0, 0, 0, DotSpace);
        _image.RenderTransform = _bounce;
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);
        Content = new Grid { Background = Brushes.Transparent, Children = { _image, _dot } };
        Label = label;
    }

    /// <summary>Độ phóng to hiện tại; icon mới bắt đầu từ gần 0 rồi lớn dần.</summary>
    public double Scale { get; set; } = 0.05;

    public DockItem? Item { get; init; }

    public string Label
    {
        get => AutomationProperties.GetName(this);
        set => AutomationProperties.SetName(this, value);
    }

    public ImageSource Icon
    {
        set => _image.Source = value;
    }

    public bool IsRunning
    {
        set => _dot.Visibility = value ? Visibility.Visible : Visibility.Hidden;
    }

    public Brush DotColor
    {
        set => _dot.Fill = value;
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
    public const double SeparatorWidth = 15;
    public double IconSize { get; set; } = 50;

    /// <summary>Bề rộng khi không icon nào phóng to.</summary>
    public double RestWidth => InternalChildren.Cast<UIElement>().Sum(c => c is DockTile ? IconSize : SeparatorWidth);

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
