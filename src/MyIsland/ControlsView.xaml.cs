using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace MyIsland;

public partial class ControlsView : UserControl
{
    private const string TrayTarget = "";
    private static readonly (string Glyph, string Name, string Target)[] Shortcuts =
    [
        ("\uE722", "Chụp màn hình", "ms-screenclip:"),
        ("\uE701", "Wi-Fi", "ms-availablenetworks:"),
        ("\uE702", "Bluetooth", "ms-settings:bluetooth"),
        ("\uE7F5", "Loa và micro", "ms-settings:sound"),
        ("\uE793", "Ánh sáng ban đêm", "ms-settings:nightlight"),
        ("\uE7F4", "Màn hình", "ms-settings:display"),
        ("\uE9D9", "Task Manager", "taskmgr.exe"),
        ("\uE713", "Cài đặt", "ms-settings:"),
        ("\uE70E", "Khay hệ thống", TrayTarget),
    ];

    private readonly DispatcherTimer _brightnessTimer = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private bool _updating;

    public ControlsView()
    {
        InitializeComponent();
        foreach (var (glyph, name, target) in Shortcuts) Tiles.Children.Add(CreateTile(glyph, name, target));
        _brightnessTimer.Tick += async (_, _) =>
        {
            _brightnessTimer.Stop();
            await Brightness.SetAsync((int)BrightnessSlider.Value);
        };
        IsVisibleChanged += async (_, _) =>
        {
            if (IsVisible) await LoadBrightnessAsync();
        };
    }

    /// <summary>Đã mở một công cụ, đảo nên đóng lại.</summary>
    public event Action? Opened;
    public event Action? TrayRequested;

    public void UpdateVolume((float Level, bool Muted)? volume)
    {
        VolumeSlider.IsEnabled = MuteButton.IsEnabled = volume is not null;
        MuteButton.Content = VolumeGlyph(volume);
        VolumeText.Text = volume is { } v ? $"{Math.Round(v.Level * 100)}%" : "Không có";
        if (volume is null || (VolumeSlider.IsMouseOver && Mouse.LeftButton == MouseButtonState.Pressed)) return;
        _updating = true;
        VolumeSlider.Value = volume.Value.Level * 100;
        _updating = false;
    }

    public static string VolumeGlyph((float Level, bool Muted)? volume) => volume switch
    {
        null or { Muted: true } or { Level: <= 0 } => "\uE74F",
        { Level: < 0.34f } => "\uE993",
        { Level: < 0.67f } => "\uE994",
        _ => "\uE995",
    };

    private Button CreateTile(string glyph, string name, string target)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(new TextBlock
        {
            Text = glyph, FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 15,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0),
        });
        content.Children.Add(new TextBlock { Text = name });
        var tile = new Button { Style = (Style)FindResource("TileButton"), Content = content };
        tile.Click += (_, _) => Open(name, target);
        return tile;
    }

    private void Open(string name, string target)
    {
        try
        {
            Opened?.Invoke(); // Đóng trước để đảo không che công cụ chụp màn hình.
            if (target == TrayTarget)
            {
                TrayRequested?.Invoke();
                return;
            }
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
        }
        catch (Win32Exception ex)
        {
            Storage.Log(ex);
            StatusText.Text = $"Không mở được {name}: {ex.Message}";
        }
    }

    private async Task LoadBrightnessAsync()
    {
        int? level = await Brightness.GetAsync();
        BrightnessSlider.IsEnabled = level is not null;
        BrightnessText.Text = level is null ? "Màn hình không cho chỉnh" : $"{level}%";
        if (level is null) return;
        _updating = true;
        BrightnessSlider.Value = level.Value;
        _updating = false;
    }

    private void OnMute(object sender, RoutedEventArgs e)
    {
        if (AudioVolume.Get() is { } volume) AudioVolume.SetMuted(!volume.Muted);
        UpdateVolume(AudioVolume.Get());
    }

    private void OnVolumeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updating) return;
        AudioVolume.SetLevel((float)(e.NewValue / 100));
        VolumeText.Text = $"{Math.Round(e.NewValue)}%";
    }

    private void OnBrightnessChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_updating) return;
        BrightnessText.Text = $"{Math.Round(e.NewValue)}%";
        _brightnessTimer.Stop();
        _brightnessTimer.Start(); // Màn hình rời phản hồi chậm, chỉ gửi khi đã ngừng kéo.
    }
}
