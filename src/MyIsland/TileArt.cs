using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MyIsland;

/// <summary>
/// Vẽ icon theo khuôn của dock kiểu Mac: ô vuông bo cong, nền chuyển màu, cùng một cỡ.
/// Hình được vẽ mới từ phông icon của Windows hoặc icon của chính ứng dụng, không dùng hình của Apple.
/// </summary>
public static class TileArt
{
    private const int Size = 192;
    // Chừa lề cho bóng đổ, như lưới icon của Mac.
    private const double Inset = Size * 0.075;
    private static readonly Rect Tile = new(Inset, Inset, Size - Inset * 2, Size - Inset * 2);
    private static readonly Geometry Shape = CreateShape(Tile);
    private static readonly Typeface Glyphs = new(new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
        FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly FontFamily TextFont = new("Segoe UI Variable Display, Segoe UI");
    private static readonly string CustomFolder = Path.Combine(Storage.Folder, "icons");

    // App có sẵn của Windows: tên file hoặc phần đầu mã ứng dụng, ký hiệu, màu trên, màu dưới.
    private static readonly (string App, string Glyph, string Top, string Bottom)[] Known =
    [
        ("explorer.exe", "\uE8B7", "#63C1FF", "#1670E8"),
        ("notepad.exe", "\uE8A5", "#7ADCF5", "#2A86C8"),
        ("Microsoft.WindowsNotepad", "\uE8A5", "#7ADCF5", "#2A86C8"),
        ("calc.exe", "\uE8EF", "#6B6B73", "#2B2B30"),
        ("Microsoft.WindowsCalculator", "\uE8EF", "#6B6B73", "#2B2B30"),
        ("windows.immersivecontrolpanel", "\uE713", "#B9BEC7", "#6F757F"),
        ("cmd.exe", "\uE756", "#4A4A52", "#111114"),
        ("powershell.exe", "\uE756", "#4A4A52", "#111114"),
        ("pwsh.exe", "\uE756", "#4A4A52", "#111114"),
        ("WindowsTerminal.exe", "\uE756", "#4A4A52", "#111114"),
        ("Microsoft.WindowsTerminal", "\uE756", "#4A4A52", "#111114"),
        ("taskmgr.exe", "\uE9D9", "#6BE088", "#1C9C43"),
        ("mspaint.exe", "\uE790", "#FFAE6B", "#EE3F6C"),
        ("Microsoft.Paint", "\uE790", "#FFAE6B", "#EE3F6C"),
        ("Microsoft.Windows.Photos", "\uEB9F", "#FFC857", "#E8447A"),
        ("Microsoft.ScreenSketch", "\uE7A8", "#A98CFF", "#5A3CEB"),
        ("Microsoft.WindowsCamera", "\uE722", "#9AA0AA", "#4C525C"),
        ("Microsoft.WindowsStore", "\uE719", "#4DB5FF", "#0B62EA"),
    ];

    public static ImageSource ForApp(AppIdentity app)
    {
        if (LoadCustom(app) is { } custom) return FromImage(custom);
        string name = app.IsPackaged ? app.Target : Path.GetFileName(app.Target);
        foreach (var (known, glyph, top, bottom) in Known)
        {
            bool match = app.IsPackaged ? name.StartsWith(known, StringComparison.OrdinalIgnoreCase)
                : name.Equals(known, StringComparison.OrdinalIgnoreCase);
            if (match) return Glyph(glyph, top, bottom);
        }
        return app.LoadIcon() is BitmapSource icon ? FromImage(icon) : Glyph("\uECAA", "#9AA0AA", "#4C525C");
    }

    public static ImageSource Glyph(string glyph, string top, string bottom) => Render(dc =>
    {
        DrawTile(dc, Gradient(top, bottom));
        // Ký hiệu như một miếng kính nổi: bóng mờ bên dưới, mặt trắng hơi trong.
        double middle = Tile.Top + Tile.Height / 2;
        DrawCentered(dc, glyph, Glyphs, Size * 0.48, new SolidColorBrush(Color.FromArgb(45, 0, 0, 0)), middle + 3);
        DrawCentered(dc, glyph, Glyphs, Size * 0.48, new LinearGradientBrush(Colors.White, Color.FromArgb(215, 255, 255, 255), 90), middle);
        DrawGlassEdge(dc);
    });

    /// <summary>Ảnh phủ kín ô, dùng cho bìa album.</summary>
    public static ImageSource Cover(ImageSource cover) => Render(dc =>
    {
        DrawTile(dc, new ImageBrush(cover) { Stretch = Stretch.UniformToFill });
        DrawGlassEdge(dc);
    });

    public static ImageSource Calendar(DateTime day) => Render(dc =>
    {
        DrawTile(dc, Gradient("#FFFFFF", "#EDEDF0"));
        string weekday = day.DayOfWeek == DayOfWeek.Sunday ? "CN" : $"Thứ {(int)day.DayOfWeek + 1}";
        DrawCentered(dc, weekday, new Typeface(TextFont, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
            Size * 0.15, new SolidColorBrush(Color.FromRgb(0xEB, 0x3B, 0x30)), Tile.Top + Tile.Height * 0.2);
        DrawCentered(dc, day.Day.ToString(CultureInfo.InvariantCulture),
            new Typeface(TextFont, FontStyles.Normal, FontWeights.Light, FontStretches.Normal),
            Size * 0.46, new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x1E)), Tile.Top + Tile.Height * 0.6);
        DrawGlassEdge(dc);
    });

    public static ImageSource Clock(DateTime time) => Render(dc =>
    {
        DrawTile(dc, Gradient("#3A3A40", "#0F0F12"));
        var center = new Point(Size / 2.0, Size / 2.0);
        double radius = Tile.Width * 0.41;
        dc.DrawEllipse(Brushes.White, null, center, radius, radius);
        for (int hour = 0; hour < 12; hour++)
        {
            bool quarter = hour % 3 == 0;
            dc.DrawLine(Pen("#3A3A40", quarter ? 4 : 2), At(hour * 30, radius * (quarter ? 0.8 : 0.86)), At(hour * 30, radius * 0.94));
        }
        dc.DrawLine(Pen("#1C1C1E", 7), center, At(time.Hour % 12 * 30 + time.Minute * 0.5, radius * 0.5));
        dc.DrawLine(Pen("#1C1C1E", 5), center, At(time.Minute * 6, radius * 0.76));
        dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0xFF, 0x95, 0x00)), null, center, 5, 5);
        DrawGlassEdge(dc);

        Point At(double degrees, double length) => new(
            center.X + Math.Sin(degrees * Math.PI / 180) * length, center.Y - Math.Cos(degrees * Math.PI / 180) * length);
    });

    public static ImageSource Trash(bool onLight) => Render(dc =>
    {
        DrawTile(dc, onLight ? Gradient("#FFFFFF", "#D9D9E0") : Gradient("#73FFFFFF", "#40FFFFFF"));
        Brush ink = onLight ? new SolidColorBrush(Color.FromRgb(0x6A, 0x6A, 0x74)) : Brushes.White;
        DrawCentered(dc, "\uE74D", Glyphs, Size * 0.46, ink, Tile.Top + Tile.Height / 2);
        DrawGlassEdge(dc);
    });

    /// <summary>Lưới ô nhỏ nhiều màu, cho nút mở menu Start.</summary>
    public static ImageSource Launcher() => Render(dc =>
    {
        DrawTile(dc, Gradient("#E9ECF2", "#B4BAC6"));
        string[] colors = ["#FF5F57", "#FF9F0A", "#FFD60A", "#30D158", "#40C8E0", "#0A84FF", "#5E5CE6", "#BF5AF2", "#FF375F"];
        double cell = Tile.Width * 0.2, gap = Tile.Width * 0.07, start = (Size - cell * 3 - gap * 2) / 2;
        for (int i = 0; i < colors.Length; i++)
        {
            var spot = new Rect(start + i % 3 * (cell + gap), start + i / 3 * (cell + gap), cell, cell);
            dc.DrawRoundedRectangle(new SolidColorBrush((Color)ColorConverter.ConvertFromString(colors[i])), null, spot, 8, 8);
        }
        DrawGlassEdge(dc);
    });

    /// <summary>Icon có chấm đỏ báo số ở góc.</summary>
    public static ImageSource WithBadge(ImageSource icon, string text) => Render(dc =>
    {
        dc.DrawImage(icon, new Rect(0, 0, Size, Size));
        var center = new Point(Size * 0.82, Size * 0.18);
        dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(0xFF, 0x3B, 0x30)), null, center, Size * 0.15, Size * 0.15);
        var label = Text(text, new Typeface(TextFont, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), Size * 0.19, Brushes.White);
        dc.DrawText(label, new Point(center.X - label.Width / 2, center.Y - label.Height / 2));
    });

    /// <summary>Thu nhỏ sẵn về đúng cỡ lớn nhất sẽ hiện, để lúc phóng to thu nhỏ không phải tính lại độ nét.</summary>
    public static ImageSource Fit(ImageSource icon, int pixels) => Render(dc => dc.DrawImage(icon, new Rect(0, 0, pixels, pixels)), pixels);

    public static bool HasCustom(AppIdentity app) => File.Exists(CustomPath(app));

    /// <summary>Dùng ảnh người dùng chọn làm icon; null là bỏ và dùng lại icon mặc định.</summary>
    public static void SetCustom(AppIdentity app, string? imagePath)
    {
        string target = CustomPath(app);
        if (imagePath is null)
        {
            File.Delete(target);
            return;
        }
        Load(imagePath); // Ảnh không đọc được thì báo lỗi ngay, trước khi chép.
        Directory.CreateDirectory(CustomFolder);
        File.Copy(imagePath, target, overwrite: true);
    }

    private static string CustomPath(AppIdentity app) => Path.Combine(CustomFolder,
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(app.Target.ToLowerInvariant())))[..24] + ".img");

    private static BitmapSource? LoadCustom(AppIdentity app)
    {
        string path = CustomPath(app);
        if (!File.Exists(path)) return null;
        try
        {
            return Load(path);
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or FileFormatException or UnauthorizedAccessException)
        {
            Storage.Log(ex);
            return null;
        }
    }

    // File .ico chứa nhiều cỡ; lấy cỡ lớn nhất.
    private static BitmapSource Load(string path)
    {
        using FileStream stream = File.OpenRead(path);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        BitmapSource image = decoder.Frames.OrderByDescending(f => f.PixelWidth).First();
        image.Freeze();
        return image;
    }

    // Icon vốn đã là ô vuông đầy đặn thì phủ kín khuôn; icon có hình riêng thì đặt trên nền sáng.
    private static ImageSource FromImage(BitmapSource image)
    {
        var bgra = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        int width = bgra.PixelWidth, height = bgra.PixelHeight;
        byte[] pixels = new byte[width * height * 4];
        bgra.CopyPixels(pixels, width * 4, 0);
        IconShape shape = IconShape.Measure(pixels, width, height);
        if (shape.IsEmpty) return Glyph("\uECAA", "#9AA0AA", "#4C525C");
        var cropped = new CroppedBitmap(bgra, new Int32Rect(shape.Left, shape.Top, shape.Width, shape.Height));

        return Render(dc =>
        {
            if (shape.FillsSquare)
            {
                DrawTile(dc, Gradient("#FFFFFF", "#EDEDF0"));
                dc.PushClip(Shape);
                Rect over = Tile;
                over.Inflate(2, 2); // Che mép bo góc sẵn có của icon.
                dc.DrawImage(cropped, over);
                dc.Pop();
                DrawGlassEdge(dc);
                return;
            }
            DrawTile(dc, Gradient("#FFFFFF", "#E9E9EE"));
            double scale = Tile.Width * 0.72 / Math.Max(shape.Width, shape.Height);
            double w = shape.Width * scale, h = shape.Height * scale;
            dc.DrawImage(cropped, new Rect((Size - w) / 2, (Size - h) / 2, w, h));
            DrawGlassEdge(dc);
        });
    }

    private static ImageSource Render(Action<DrawingContext> draw, int size = Size)
    {
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (DrawingContext dc = visual.RenderOpen()) draw(dc);
        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    private static void DrawTile(DrawingContext dc, Brush fill)
    {
        for (int i = 4; i >= 1; i--) // Bóng đổ mềm.
        {
            dc.PushTransform(new TranslateTransform(0, i * 1.2));
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(16, 0, 0, 0)), i * 2.5), Shape);
            dc.Pop();
        }
        dc.DrawGeometry(fill, null, Shape);
    }

    // Lớp kính trên mặt icon: ánh sáng loang ở nửa trên và viền bắt sáng ở hai góc đối nhau.
    private static void DrawGlassEdge(DrawingContext dc)
    {
        dc.PushClip(Shape);
        var shine = new LinearGradientBrush(Color.FromArgb(70, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90);
        dc.DrawRectangle(shine, null, new Rect(Tile.Left, Tile.Top, Tile.Width, Tile.Height * 0.45));
        var rim = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(1, 1),
            GradientStops =
            [
                new GradientStop(Color.FromArgb(235, 255, 255, 255), 0.08), new GradientStop(Color.FromArgb(70, 255, 255, 255), 0.35),
                new GradientStop(Color.FromArgb(30, 255, 255, 255), 0.6), new GradientStop(Color.FromArgb(150, 255, 255, 255), 0.95),
            ],
        };
        dc.DrawGeometry(null, new Pen(rim, 5), Shape); // Nửa ngoài của nét bị cắt đi.
        dc.Pop();
    }

    private static void DrawCentered(DrawingContext dc, string text, Typeface font, double size, Brush brush, double middle)
    {
        FormattedText formatted = Text(text, font, size, brush);
        dc.DrawText(formatted, new Point((Size - formatted.Width) / 2, middle - formatted.Height / 2));
    }

    private static FormattedText Text(string text, Typeface font, double size, Brush brush) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, font, size, brush, 1);

    private static Pen Pen(string color, double width) =>
        new(new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)), width)
        { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

    private static LinearGradientBrush Gradient(string top, string bottom) => new(
        (Color)ColorConverter.ConvertFromString(top), (Color)ColorConverter.ConvertFromString(bottom), 90);

    // Đường cong siêu elip: cạnh gần thẳng, góc cong liên tục thay vì cung tròn.
    private static Geometry CreateShape(Rect r)
    {
        const double power = 2 / 4.6;
        var points = new List<Point>();
        for (int degree = 0; degree < 360; degree += 2)
        {
            double cos = Math.Cos(degree * Math.PI / 180), sin = Math.Sin(degree * Math.PI / 180);
            points.Add(new Point(
                r.Left + r.Width / 2 * (1 + Math.Sign(cos) * Math.Pow(Math.Abs(cos), power)),
                r.Top + r.Height / 2 * (1 + Math.Sign(sin) * Math.Pow(Math.Abs(sin), power))));
        }
        var figure = new PathFigure(points[0], [new PolyLineSegment(points.Skip(1), true)], true);
        var geometry = new PathGeometry([figure]);
        geometry.Freeze();
        return geometry;
    }
}
