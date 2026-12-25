using System.IO;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MyIsland;

/// <summary>
/// Cách vẽ một icon, giữ dạng nét vẽ thay vì ảnh. Mỗi cỡ hiển thị được vẽ lại từ đầu đúng theo lưới điểm ảnh của nó,
/// nên không bị nhòe hay răng cưa do thu nhỏ từ một ảnh lớn.
/// </summary>
public sealed class TilePicture(Action<TileCanvas> paint)
{
    public ImageSource Draw(int pixels)
    {
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (DrawingContext dc = visual.RenderOpen()) paint(new TileCanvas(dc, pixels));
        var bitmap = new RenderTargetBitmap(pixels, pixels, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    public void DrawOn(TileCanvas canvas) => paint(canvas);
}

/// <summary>Mặt vẽ của một icon, theo điểm ảnh thật. Mép ô luôn rơi đúng ranh giới điểm ảnh.</summary>
public sealed class TileCanvas(DrawingContext dc, int pixels)
{
    public DrawingContext Context { get; } = dc;
    public int Pixels { get; } = pixels;
    public Rect Tile { get; } = TileGrid.TileOf(pixels) is var (start, size) ? new Rect(start, start, size, size) : default;
}

/// <summary>
/// Vẽ icon theo khuôn của dock kiểu Mac: ô vuông bo cong, nền chuyển màu, cùng một cỡ.
/// Hình được vẽ mới từ phông icon của Windows hoặc icon của chính ứng dụng, không dùng hình của Apple.
/// </summary>
public static class TileArt
{
    /// <summary>Tên dùng để lưu ảnh riêng của nút Start.</summary>
    public const string StartKey = "myisland:start";

    private static readonly Typeface Glyphs = new(new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
        FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    private static readonly Typeface BadgeFont = new(new FontFamily("Segoe UI Variable Display, Segoe UI"),
        FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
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

    /// <summary>null khi chưa lấy được icon của app.</summary>
    public static TilePicture? ForApp(AppIdentity app)
    {
        if (LoadCustom(app.Target) is { } custom) return FromImage(custom) ?? Unknown();
        string name = app.IsPackaged ? app.Target : Path.GetFileName(app.Target);
        foreach (var (known, glyph, top, bottom) in Known)
        {
            bool match = app.IsPackaged ? name.StartsWith(known, StringComparison.OrdinalIgnoreCase)
                : name.Equals(known, StringComparison.OrdinalIgnoreCase);
            if (match) return Glyph(glyph, top, bottom);
        }
        return app.LoadIcon() is BitmapSource icon ? FromImage(icon) : null;
    }

    public static TilePicture Unknown() => Glyph("\uECAA", "#9AA0AA", "#4C525C");

    public static TilePicture Glyph(string glyph, string top, string bottom) => new(canvas =>
    {
        DrawTile(canvas, Gradient(top, bottom));
        DrawGlyph(canvas, glyph, Brushes.White);
        DrawGlassEdge(canvas);
    });

    public static TilePicture Trash(bool onLight) => new(canvas =>
    {
        DrawTile(canvas, onLight ? Gradient("#FFFFFF", "#D9D9E0") : Gradient("#73FFFFFF", "#40FFFFFF"));
        DrawGlyph(canvas, "\uE74D", onLight ? new SolidColorBrush(Color.FromRgb(0x6A, 0x6A, 0x74)) : Brushes.White);
        DrawGlassEdge(canvas);
    });

    /// <summary>Nút Start: ảnh người dùng chọn phủ kín ô, hoặc lưới ô nhỏ nhiều màu.</summary>
    public static TilePicture Start()
    {
        if (LoadCustom(StartKey) is not { } photo) return Launcher();
        return new TilePicture(canvas =>
        {
            var fill = new ImageBrush(photo) { Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(fill, BitmapScalingMode.HighQuality);
            DrawTile(canvas, fill);
            DrawGlassEdge(canvas);
        });
    }

    private static TilePicture Launcher() => new(canvas =>
    {
        DrawTile(canvas, Gradient("#E9ECF2", "#B4BAC6"));
        string[] colors = ["#FF5F57", "#FF9F0A", "#FFD60A", "#30D158", "#40C8E0", "#0A84FF", "#5E5CE6", "#BF5AF2", "#FF375F"];
        var (cell, gap, start) = TileGrid.LauncherOf((int)canvas.Tile.Width);
        for (int i = 0; i < colors.Length; i++)
        {
            var spot = new Rect(canvas.Tile.Left + start + i % 3 * (cell + gap), canvas.Tile.Top + start + i / 3 * (cell + gap), cell, cell);
            canvas.Context.DrawRoundedRectangle(new SolidColorBrush((Color)ColorConverter.ConvertFromString(colors[i])), null,
                spot, cell * 0.24, cell * 0.24);
        }
        DrawGlassEdge(canvas);
    });

    /// <summary>Icon có chấm đỏ báo số ở góc.</summary>
    public static TilePicture WithBadge(TilePicture icon, string text) => new(canvas =>
    {
        icon.DrawOn(canvas);
        double size = canvas.Pixels;
        var center = new Point(size * 0.82, size * 0.18);
        canvas.Context.DrawEllipse(new SolidColorBrush(Color.FromRgb(0xFF, 0x3B, 0x30)), null, center, size * 0.15, size * 0.15);
        FormattedText label = Text(text, BadgeFont, size * 0.19, Brushes.White);
        canvas.Context.DrawText(label, new Point(center.X - label.Width / 2, center.Y - label.Height / 2));
    });

    public static bool HasCustom(string key) => File.Exists(CustomPath(key));

    /// <summary>Dùng ảnh người dùng chọn làm icon; null là bỏ và dùng lại icon mặc định.</summary>
    /// <exception cref="UnreadablePictureException">Ảnh không đọc được; thông báo nói rõ lý do.</exception>
    public static void SetCustom(string key, string? imagePath)
    {
        string target = CustomPath(key);
        if (imagePath is null)
        {
            File.Delete(target);
            return;
        }
        // Lưu bản PNG nhỏ gọn thay vì chép nguyên ảnh gốc, để lần sau luôn đọc được dù ảnh gốc là loại nào.
        BitmapSource picture = PictureReader.Read(imagePath, maxSize: 512);
        Directory.CreateDirectory(CustomFolder);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
        string temp = target + ".tmp";
        using (FileStream stream = File.Create(temp)) encoder.Save(stream);
        File.Move(temp, target, overwrite: true);
    }

    private static string CustomPath(string key) => Path.Combine(CustomFolder,
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(key.ToLowerInvariant())))[..24] + ".img");

    private static BitmapSource? LoadCustom(string key)
    {
        string path = CustomPath(key);
        if (!File.Exists(path)) return null;
        try
        {
            return PictureReader.Read(path, maxSize: 512);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UnreadablePictureException)
        {
            Storage.Log(ex);
            return null;
        }
    }

    // Icon vốn đã là ô vuông đầy đặn thì phủ kín khuôn; icon có hình riêng thì đặt trên nền sáng.
    private static TilePicture? FromImage(BitmapSource image)
    {
        var bgra = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        int width = bgra.PixelWidth, height = bgra.PixelHeight;
        byte[] pixels = new byte[width * height * 4];
        bgra.CopyPixels(pixels, width * 4, 0);
        IconShape shape = IconShape.Measure(pixels, width, height);
        if (shape.IsEmpty) return null;
        var cropped = new CroppedBitmap(bgra, new Int32Rect(shape.Left, shape.Top, shape.Width, shape.Height));
        cropped.Freeze();

        return new TilePicture(canvas =>
        {
            Rect tile = canvas.Tile;
            DrawTile(canvas, Gradient("#FFFFFF", "#ECECF0"));
            if (shape.FillsSquare)
            {
                canvas.Context.PushClip(ShapeOf(tile));
                tile.Inflate(tile.Width * 0.012, tile.Width * 0.012); // Che mép bo góc sẵn có của icon.
                canvas.Context.DrawImage(cropped, tile);
                canvas.Context.Pop();
            }
            else
            {
                var (x, y, w, h) = TileGrid.ContentOf((int)tile.Width, shape.Width, shape.Height);
                canvas.Context.DrawImage(cropped, new Rect(tile.Left + x, tile.Top + y, w, h));
            }
            DrawGlassEdge(canvas);
        });
    }

    private static void DrawTile(TileCanvas canvas, Brush fill)
    {
        Geometry shape = ShapeOf(canvas.Tile);
        double unit = canvas.Pixels / 192.0;
        for (int i = 4; i >= 1; i--) // Bóng đổ mềm.
        {
            canvas.Context.PushTransform(new TranslateTransform(0, i * 1.4 * unit));
            canvas.Context.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(15, 0, 0, 0)), i * 2.5 * unit), shape);
            canvas.Context.Pop();
        }
        canvas.Context.DrawGeometry(fill, null, shape);
    }

    // Ánh sáng loang nhẹ ở nửa trên, và một nét viền rất mờ. Viền sáng rõ sẽ thành bậc thang ở góc bo khi icon nhỏ.
    private static void DrawGlassEdge(TileCanvas canvas)
    {
        Rect tile = canvas.Tile;
        Geometry shape = ShapeOf(tile);
        canvas.Context.PushClip(shape);
        var shine = new LinearGradientBrush(Color.FromArgb(46, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90);
        canvas.Context.DrawRectangle(shine, null, new Rect(tile.Left, tile.Top, tile.Width, tile.Height * 0.5));
        double strength = Math.Clamp((canvas.Pixels - 40) / 60.0, 0, 1); // Chỉ hiện dần khi icon đủ lớn.
        if (strength > 0)
        {
            var rim = new LinearGradientBrush(Color.FromArgb((byte)(120 * strength), 255, 255, 255),
                Color.FromArgb((byte)(25 * strength), 255, 255, 255), 60);
            canvas.Context.DrawGeometry(null, new Pen(rim, 2), shape); // Nửa ngoài của nét bị cắt đi.
        }
        canvas.Context.Pop();
    }

    // Ký hiệu được vẽ như hình khối thay vì chữ, để cỡ nào cũng mượt như nhau.
    private static void DrawGlyph(TileCanvas canvas, string glyph, Brush ink)
    {
        Geometry shape = Text(glyph, Glyphs, canvas.Tile.Width * 0.56, ink).BuildGeometry(new Point(0, 0));
        Rect bounds = shape.Bounds;
        double x = Math.Round(canvas.Tile.Left + (canvas.Tile.Width - bounds.Width) / 2) - bounds.Left;
        double y = Math.Round(canvas.Tile.Top + (canvas.Tile.Height - bounds.Height) / 2) - bounds.Top;
        canvas.Context.PushTransform(new TranslateTransform(x, y));
        canvas.Context.DrawGeometry(ink, null, shape);
        canvas.Context.Pop();
    }

    private static FormattedText Text(string text, Typeface font, double size, Brush brush) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, font, size, brush, 1);

    private static LinearGradientBrush Gradient(string top, string bottom) => new(
        (Color)ColorConverter.ConvertFromString(top), (Color)ColorConverter.ConvertFromString(bottom), 90);

    // Cạnh thẳng hoàn toàn, chỉ góc là cong liên tục; cạnh hơi cong sẽ lộ thành bậc dài khi icon nhỏ.
    private static Geometry ShapeOf(Rect r)
    {
        double q = r.Width * 0.38, c = q * 0.25;
        var figure = new PathFigure { StartPoint = new Point(r.Left + q, r.Top), IsClosed = true };
        void Corner(Point line, Point a, Point b, Point end)
        {
            figure.Segments.Add(new LineSegment(line, true));
            figure.Segments.Add(new BezierSegment(a, b, end, true));
        }
        Corner(new(r.Right - q, r.Top), new(r.Right - c, r.Top), new(r.Right, r.Top + c), new(r.Right, r.Top + q));
        Corner(new(r.Right, r.Bottom - q), new(r.Right, r.Bottom - c), new(r.Right - c, r.Bottom), new(r.Right - q, r.Bottom));
        Corner(new(r.Left + q, r.Bottom), new(r.Left + c, r.Bottom), new(r.Left, r.Bottom - c), new(r.Left, r.Bottom - q));
        Corner(new(r.Left, r.Top + q), new(r.Left, r.Top + c), new(r.Left + c, r.Top), new(r.Left + q, r.Top));
        var geometry = new PathGeometry([figure]);
        geometry.Freeze();
        return geometry;
    }
}
