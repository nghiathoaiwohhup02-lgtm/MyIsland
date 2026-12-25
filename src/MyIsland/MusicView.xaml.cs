using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace MyIsland;

public partial class MusicView : UserControl
{
    private const string PlayGlyph = "\uE768";
    private const string PauseGlyph = "\uE769";

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private MediaInfo? _info;
    private Lyrics? _lyrics;
    private string _lyricsFor = "";
    private bool _updatingVolume;

    public MusicView()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => UpdateTimeline();
        IsVisibleChanged += (_, _) =>
        {
            _timer.IsEnabled = IsVisible;
            if (IsVisible) UpdateTimeline();
        };
    }

    public MediaService? Media { get; set; }
    public AppSettings Settings { get; set; } = new();

    public void Update(MediaInfo? info)
    {
        _info = info;
        Player.Visibility = info is null ? Visibility.Collapsed : Visibility.Visible;
        EmptyText.Visibility = info is null ? Visibility.Visible : Visibility.Collapsed;
        if (info is null) return;

        TitleText.Text = info.Title.Length > 0 ? info.Title : "Không rõ tên bài";
        ArtistText.Text = info.Artist;
        PlayButton.Content = info.IsPlaying ? PauseGlyph : PlayGlyph;
        Cover.ImageSource = info.Cover;
        SourceButton.Content = info.AppName;
        SourceButton.IsEnabled = info.SourceCount > 1;
        _ = UpdateLyricsAsync();
    }

    private void UpdateTimeline()
    {
        if (Media is null || _info is null) return;
        (TimeSpan position, TimeSpan duration) = Media.GetTimeline();
        Timeline.Visibility = duration > TimeSpan.Zero ? Visibility.Visible : Visibility.Collapsed;
        PositionText.Text = Format(position);
        DurationText.Text = Format(duration);
        if (duration > TimeSpan.Zero && !IsDragging(SeekSlider)) SeekSlider.Value = position / duration;

        if (!IsDragging(VolumeSlider) && AudioVolume.Get() is { } volume)
        {
            _updatingVolume = true;
            VolumeSlider.Value = volume.Level * 100;
            _updatingVolume = false;
        }

        if (_lyrics is { IsEmpty: false }) (LyricText.Text, NextLyricText.Text) = _lyrics.At(position);
    }

    private static bool IsDragging(Slider slider) =>
        slider.IsMouseOver && Mouse.LeftButton == MouseButtonState.Pressed;

    private static string Format(TimeSpan time) => $"{(int)time.TotalMinutes}:{time.Seconds:00}";

    private async Task UpdateLyricsAsync()
    {
        LyricsButton.Opacity = Settings.ShowLyrics ? 1 : 0.55;
        LyricsPanel.Visibility = Settings.ShowLyrics ? Visibility.Visible : Visibility.Collapsed;
        if (!Settings.ShowLyrics || _info is not { Title.Length: > 0, Artist.Length: > 0 } info) return;

        string song = $"{info.Artist}\n{info.Title}";
        if (song == _lyricsFor) return;
        _lyricsFor = song;
        _lyrics = null;
        ShowLyricMessage("Đang tìm lời...");
        try
        {
            Lyrics found = await WebServices.GetLyricsAsync(info.Title, info.Artist, Media?.GetTimeline().Duration ?? default);
            if (song != _lyricsFor) return; // Đã sang bài khác.
            _lyrics = found;
            ShowLyricMessage(found.IsEmpty ? "Chưa có lời cho bài này" : "");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            Storage.Log(ex);
            if (song == _lyricsFor) ShowLyricMessage("Không tải được lời bài hát");
        }
    }

    private void ShowLyricMessage(string message)
    {
        LyricText.Text = message;
        NextLyricText.Text = "";
    }

    private async void OnPrevious(object sender, RoutedEventArgs e)
    {
        if (Media is not null) await Media.PreviousAsync();
    }

    private async void OnPlayPause(object sender, RoutedEventArgs e)
    {
        if (Media is not null) await Media.PlayPauseAsync();
    }

    private async void OnNext(object sender, RoutedEventArgs e)
    {
        if (Media is not null) await Media.NextAsync();
    }

    private async void OnSeek(object sender, MouseButtonEventArgs e)
    {
        if (Media is not null) await Media.SeekAsync(Media.GetTimeline().Duration * SeekSlider.Value);
    }

    private void OnNextSource(object sender, RoutedEventArgs e) => Media?.SelectNextSource();

    private void OnVolumeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_updatingVolume) AudioVolume.SetLevel((float)(e.NewValue / 100));
    }

    private void OnToggleLyrics(object sender, RoutedEventArgs e)
    {
        Settings.ShowLyrics = !Settings.ShowLyrics;
        Storage.TrySave("settings", Settings);
        _lyricsFor = "";
        _ = UpdateLyricsAsync();
    }
}
