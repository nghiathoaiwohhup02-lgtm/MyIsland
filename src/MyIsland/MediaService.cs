using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace MyIsland;

public sealed record MediaInfo(string Title, string Artist, bool IsPlaying, ImageSource? Cover);

/// <summary>Theo dõi và điều khiển nhạc qua trình điều khiển media của Windows.</summary>
public sealed class MediaService(Dispatcher ui)
{
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private int _refreshVersion;

    /// <summary>Phát trên luồng giao diện; null là không có gì đang mở.</summary>
    public event Action<MediaInfo?>? Changed;

    public async Task StartAsync()
    {
        try
        {
            _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            _manager.CurrentSessionChanged += (_, _) => ui.InvokeAsync(AttachCurrentSession);
            AttachCurrentSession();
        }
        catch (Exception ex)
        {
            Storage.Log(ex);
        }
    }

    public Task PreviousAsync() => SendAsync(async s => await s.TrySkipPreviousAsync());
    public Task PlayPauseAsync() => SendAsync(async s => await s.TryTogglePlayPauseAsync());
    public Task NextAsync() => SendAsync(async s => await s.TrySkipNextAsync());

    private async Task SendAsync(Func<GlobalSystemMediaTransportControlsSession, Task<bool>> command)
    {
        if (_session is null) return;
        try
        {
            await command(_session);
        }
        catch (Exception ex)
        {
            // App nhạc có thể vừa đóng.
            Storage.Log(ex);
        }
    }

    private void AttachCurrentSession()
    {
        if (_session is not null)
        {
            _session.MediaPropertiesChanged -= OnSessionChanged;
            _session.PlaybackInfoChanged -= OnSessionChanged;
        }

        _session = _manager?.GetCurrentSession();

        if (_session is not null)
        {
            _session.MediaPropertiesChanged += OnSessionChanged;
            _session.PlaybackInfoChanged += OnSessionChanged;
        }
        _ = RefreshAsync();
    }

    private void OnSessionChanged(GlobalSystemMediaTransportControlsSession sender, object args) =>
        ui.InvokeAsync(() => { _ = RefreshAsync(); });

    private async Task RefreshAsync()
    {
        // Windows báo nhiều lần liên tiếp khi đổi bài; chỉ giữ kết quả mới nhất.
        int version = ++_refreshVersion;
        MediaInfo? info = null;
        try
        {
            if (_session is { } session)
            {
                var properties = await session.TryGetMediaPropertiesAsync();
                bool playing = session.GetPlaybackInfo()?.PlaybackStatus
                    == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                ImageSource? cover = await LoadCoverAsync(properties?.Thumbnail);
                info = new MediaInfo(properties?.Title ?? "", properties?.Artist ?? "", playing, cover);
            }
        }
        catch (Exception ex)
        {
            Storage.Log(ex);
        }
        if (version == _refreshVersion) Changed?.Invoke(info);
    }

    private static async Task<ImageSource?> LoadCoverAsync(IRandomAccessStreamReference? thumbnail)
    {
        if (thumbnail is null) return null;
        try
        {
            using var source = await thumbnail.OpenReadAsync();
            using var input = source.AsStreamForRead();
            using var buffer = new MemoryStream();
            await input.CopyToAsync(buffer);
            buffer.Position = 0;

            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 192;
            image.StreamSource = buffer;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex)
        {
            // Thiếu ảnh bìa thì vẫn hiện tên bài.
            Storage.Log(ex);
            return null;
        }
    }
}
