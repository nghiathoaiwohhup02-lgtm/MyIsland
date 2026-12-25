using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace MyIsland;

/// <summary>Giờ, pin, âm thanh, độ sáng và bốn nút hay dùng nhất.</summary>
public partial class ControlsView : UserControl
{
    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");

    private readonly DispatcherTimer _brightnessTimer = new() { Interval = TimeSpan.FromMilliseconds(150) };
    private readonly TextBlock _networkGlyph;
    private readonly TextBlock _networkText;
    private bool _updating;

    public ControlsView()
    {
        InitializeComponent();
        (_networkGlyph, _networkText) = AddTile("\uE701", "Mạng", () => Open("ms-availablenetworks:"));
        AddTile("\uE702", "Bluetooth", () => Open("ms-settings:bluetooth"));
        AddTile("\uE722", "Chụp màn hình", () => Open("ms-screenclip:"));
        AddTile("\uE70E", "Khay hệ thống", () =>
        {
            Opened?.Invoke();
            TrayRequested?.Invoke();
        });
        ShowBrightness(null);
        _brightnessTimer.Tick += async (_, _) =>
        {
            _brightnessTimer.Stop();
            await Brightness.SetAsync((int)BrightnessSlider.Value);
        };
        IsVisibleChanged += async (_, _) =>
        {
            if (!IsVisible) return;
            Refresh();
            await Task.WhenAll(LoadBrightnessAsync(), LoadNetworkAsync());
        };
    }

    /// <summary>Đã mở một công cụ, bảng nên đóng lại.</summary>
    public event Action? Opened;
    public event Action? TrayRequested;

    /// <summary>Cập nhật giờ, pin và âm lượng; gọi đều đặn khi bảng đang mở.</summary>
    public void Refresh()
    {
        DateTime now = DateTime.Now;
        TimeText.Text = now.ToString("HH:mm");
        string date = now.ToString("dddd, d/M", Vietnamese);
        DateText.Text = char.ToUpper(date[0], Vietnamese) + date[1..];

        var power = System.Windows.Forms.SystemInformation.PowerStatus;
        bool hasBattery = power.BatteryChargeStatus is not (System.Windows.Forms.BatteryChargeStatus.NoSystemBattery
            or System.Windows.Forms.BatteryChargeStatus.Unknown);
        bool charging = power.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online;
        BatteryText.Text = hasBattery ? $"Pin {Math.Round(power.BatteryLifePercent * 100)}%{(charging ? ", đang cắm sạc" : "")}" : "";

        UpdateVolume(AudioVolume.Get());
    }

    private void UpdateVolume((float Level, bool Muted)? volume)
    {
        VolumeSlider.IsEnabled = MuteButton.IsEnabled = volume is not null;
        MuteButton.Content = VolumeGlyph(volume);
        VolumeText.Text = volume switch
        {
            null => "Không có loa",
            { Muted: true } => "Đang tắt tiếng",
            { } v => $"{Math.Round(v.Level * 100)}%",
        };
        if (volume is null || (VolumeSlider.IsMouseOver && Mouse.LeftButton == MouseButtonState.Pressed)) return;
        _updating = true;
        VolumeSlider.Value = volume.Value.Level * 100;
        _updating = false;
    }

    private static string VolumeGlyph((float Level, bool Muted)? volume) => volume switch
    {
        null or { Muted: true } or { Level: <= 0 } => "\uE74F",
        { Level: < 0.34f } => "\uE993",
        { Level: < 0.67f } => "\uE994",
        _ => "\uE995",
    };

    private (TextBlock Glyph, TextBlock Label) AddTile(string glyph, string name, Action clicked)
    {
        var icon = new TextBlock
        {
            Text = glyph, FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 20, HorizontalAlignment = HorizontalAlignment.Center,
        };
        var label = new TextBlock
        {
            Text = name, FontSize = 12, Margin = new Thickness(0, 7, 0, 0), TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var tile = new Button
        {
            Style = (Style)FindResource("TileButton"), Margin = new Thickness(5, 0, 5, 0), Height = 72,
            Content = new StackPanel { Children = { icon, label } },
        };
        tile.Click += (_, _) => clicked();
        Tiles.Children.Add(tile);
        return (icon, label);
    }

    private void OnOpen(object sender, RoutedEventArgs e) => Open((string)((Button)sender).Tag);

    private void Open(string target)
    {
        try
        {
            Opened?.Invoke(); // Đóng trước để bảng không che công cụ chụp màn hình.
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
        }
        catch (Win32Exception ex)
        {
            Storage.Log(ex);
            StatusText.Text = $"Không mở được: {ex.Message}";
        }
    }

    private async Task LoadNetworkAsync()
    {
        // Hỏi mạng có thể mất vài trăm mili giây khi đang có VPN.
        NetworkInterfaceType? kind = await Task.Run(() => NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.GetIPProperties().GatewayAddresses.Count > 0)
            .OrderByDescending(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
            .Select(n => (NetworkInterfaceType?)n.NetworkInterfaceType).FirstOrDefault());
        (_networkGlyph.Text, _networkText.Text) = kind switch
        {
            null => ("\uEB55", "Không có mạng"),
            NetworkInterfaceType.Wireless80211 => ("\uE701", "Wi-Fi: đã kết nối"),
            _ => ("\uE839", "Mạng dây"),
        };
    }

    private async Task LoadBrightnessAsync() => ShowBrightness(await Brightness.GetAsync());

    // Màn hình không cho chỉnh thì bỏ hẳn phần độ sáng, nhường chỗ cho âm thanh.
    private void ShowBrightness(int? level)
    {
        BrightnessCard.Visibility = level is null ? Visibility.Collapsed : Visibility.Visible;
        Gap.Width = new GridLength(level is null ? 0 : 10);
        BrightnessColumn.Width = level is null ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        if (level is null) return;
        BrightnessText.Text = $"{level}%";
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
