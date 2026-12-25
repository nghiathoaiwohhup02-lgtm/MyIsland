using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MyIsland;

public sealed record DriveUsage(string Name, double Used, string Free);

public partial class WidgetsView : UserControl
{
    private static readonly TimeSpan WeatherLifetime = TimeSpan.FromMinutes(30);
    private DateTime _weatherAt = DateTime.MinValue;
    private DateTime? _timerEnd;

    public WidgetsView()
    {
        InitializeComponent();
        foreach (int minutes in (int[])[1, 5, 10, 25]) AddTimerButton($"{minutes} phút", TimeSpan.FromMinutes(minutes));
        AddTimerButton("Dừng", null);
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) return;
            _ = LoadDrivesAsync();
            if (!CityBox.IsKeyboardFocusWithin) CityBox.Text = Settings.City;
            if (Settings.City.Length > 0 && DateTime.UtcNow - _weatherAt > WeatherLifetime) _ = LoadWeatherAsync(Settings.City);
        };
    }

    public AppSettings Settings { get; set; } = new();

    /// <summary>Thời gian còn lại, hoặc null khi không hẹn giờ.</summary>
    public TimeSpan? Remaining => _timerEnd is { } end ? end - DateTime.UtcNow : null;

    /// <summary>Cập nhật đồng hồ đếm ngược; trả về true đúng một lần khi hết giờ.</summary>
    public bool TickTimer()
    {
        bool finished = Remaining is { } left && left <= TimeSpan.Zero;
        if (finished) _timerEnd = null;
        CountdownText.Text = FormatRemaining();
        return finished;
    }

    public string FormatRemaining()
    {
        TimeSpan left = Remaining is { } r && r > TimeSpan.Zero ? TimeSpan.FromSeconds(Math.Ceiling(r.TotalSeconds)) : default;
        return $"{(int)left.TotalMinutes}:{left.Seconds:00}";
    }

    private void AddTimerButton(string text, TimeSpan? duration)
    {
        var button = new Button
        {
            Style = (Style)FindResource("TileButton"), Content = text,
            Padding = new Thickness(9, 5, 9, 5), Margin = new Thickness(0, 0, 6, 6),
        };
        button.Click += (_, _) =>
        {
            _timerEnd = DateTime.UtcNow + duration;
            TickTimer();
        };
        TimerButtons.Children.Add(button);
    }

    private async Task LoadDrivesAsync()
    {
        // Ổ đang ngủ có thể mất vài giây mới trả lời.
        Drives.ItemsSource = await Task.Run(() =>
        {
            var result = new List<DriveUsage>();
            foreach (DriveInfo drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed))
            {
                try
                {
                    if (!drive.IsReady || drive.TotalSize == 0) continue;
                    result.Add(new DriveUsage(drive.Name.TrimEnd('\\'),
                        100.0 * (drive.TotalSize - drive.AvailableFreeSpace) / drive.TotalSize,
                        $"còn {drive.AvailableFreeSpace / 1073741824.0:0} GB"));
                }
                catch (IOException)
                {
                    // Ổ vừa bị rút ra.
                }
            }
            return result.Take(3).ToList();
        });
    }

    private async Task LoadWeatherAsync(string city)
    {
        WeatherText.Text = "Đang tải...";
        try
        {
            WeatherReport? report = await WebServices.GetWeatherAsync(city);
            if (report is null)
            {
                WeatherText.Text = $"Không tìm thấy \"{city}\"";
                return;
            }
            _weatherAt = DateTime.UtcNow;
            TemperatureText.Text = $"{Math.Round(report.Temperature)}°";
            WeatherText.Text = $"{report.Place}, {WebServices.Describe(report.Code).ToLowerInvariant()}";
            Forecast.Children.Clear();
            foreach (DayForecast day in report.Days.Skip(1)) Forecast.Children.Add(CreateForecast(day));
            if (Settings.City == city) return;
            Settings.City = city;
            Storage.TrySave("settings", Settings);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            Storage.Log(ex);
            WeatherText.Text = "Không tải được thời tiết, hãy kiểm tra mạng";
        }
    }

    private StackPanel CreateForecast(DayForecast day)
    {
        var panel = new StackPanel { Margin = new Thickness(6, 0, 0, 4) };
        string name = day.Day.DayOfWeek == DayOfWeek.Sunday ? "CN" : $"Thứ {(int)day.Day.DayOfWeek + 1}";
        panel.Children.Add(Line(name, 12, "PrimaryText"));
        panel.Children.Add(Line(string.Create(CultureInfo.InvariantCulture, $"{day.Max:0}° / {day.Min:0}°"), 12, "PrimaryText"));
        panel.Children.Add(Line(WebServices.Describe(day.Code), 11, "SecondaryText"));
        return panel;
    }

    private TextBlock Line(string text, double size, string brush) =>
        new() { Text = text, FontSize = size, Foreground = (Brush)FindResource(brush) };

    private void OnCityKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || CityBox.Text.Trim() is not { Length: > 0 } city) return;
        e.Handled = true;
        _ = LoadWeatherAsync(city);
    }
}
