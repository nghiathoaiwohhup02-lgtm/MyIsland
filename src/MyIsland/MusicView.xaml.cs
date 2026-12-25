using System.Windows;
using System.Windows.Controls;

namespace MyIsland;

public partial class MusicView : UserControl
{
    private const string PlayGlyph = "\uE768";
    private const string PauseGlyph = "\uE769";

    public MusicView() => InitializeComponent();

    public MediaService? Media { get; set; }

    public void Update(MediaInfo? info)
    {
        Player.Visibility = info is null ? Visibility.Collapsed : Visibility.Visible;
        EmptyText.Visibility = info is null ? Visibility.Visible : Visibility.Collapsed;
        if (info is null) return;

        TitleText.Text = info.Title.Length > 0 ? info.Title : "Không rõ tên bài";
        ArtistText.Text = info.Artist;
        PlayButton.Content = info.IsPlaying ? PauseGlyph : PlayGlyph;
        Cover.ImageSource = info.Cover;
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
}
