using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace MyIsland;

public sealed record MediaInfo(string Title, string Artist, string AppName, bool IsPlaying, ImageSource? Cover, int SourceCount);

/// <summary>Theo dõi và điều khiển nhạc qua trình điều khiển media của Windows.</summary>
public sealed class MediaService(Dispatcher ui)
{
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private string? _chosenApp;
    private int _refreshVersion;
    private bool _hasTitle;
    private bool _wasPlaying;

    /// <summary>Phát trên luồng giao diện; null là không có gì đang mở.</summary>
    public event Action<MediaInfo?>? Changed;

    public async Task StartAsync()
    {
        try
        {
            _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            _manager.CurrentSessionChanged += (_, _) => ui.InvokeAsync(AttachCurrentSession);
            _manager.SessionsChanged += (_, _) => ui.InvokeAsync(AttachCurrentSession);
            AttachCurrentSession();
        }
        catch (Exception ex)
        {
            Storage.Log(ex);
        }
    }

    /// <summary>
    /// Gọi vài giây một lần. Windows đôi khi báo có phiên phát trước khi phiên đó sẵn sàng, rồi không báo lại nữa.
    /// </summary>
    public void Recheck()
    {
        if (_manager is null || _chosenApp is not null) return;
        try
        {
            var current = _manager.GetCurrentSession();
            bool changed = current?.SourceAppUserModelId != _session?.SourceAppUserModelId;
            if (changed) AttachCurrentSession();
            else if (current is not null && (!_hasTitle || IsPlaying(current) != _wasPlaying)) _ = RefreshAsync();
        }
        catch (COMException)
        {
            // App nhạc vừa đóng; lần sau sẽ thấy.
        }
    }

    public Task PreviousAsync() => SendAsync(async s => await s.TrySkipPreviousAsync());
    public Task PlayPauseAsync() => SendAsync(async s => await s.TryTogglePlayPauseAsync());
    public Task NextAsync() => SendAsync(async s => await s.TrySkipNextAsync());

    public Task SeekAsync(TimeSpan position) =>
        SendAsync(async s => await s.TryChangePlaybackPositionAsync(position.Ticks));

    /// <summary>Chuyển sang app đang phát kế tiếp.</summary>
    public void SelectNextSource()
    {
        if (_manager is null) return;
        var sessions = _manager.GetSessions();
        if (sessions.Count < 2) return;
        int index = sessions.ToList().FindIndex(s => s.SourceAppUserModelId == _session?.SourceAppUserModelId);
        _chosenApp = sessions[(index + 1) % sessions.Count].SourceAppUserModelId;
        AttachCurrentSession();
    }

    /// <summary>Vị trí đang phát và độ dài bài; độ dài 0 khi app không cho biết.</summary>
    public (TimeSpan Position, TimeSpan Duration) GetTimeline()
    {
        if (_session is null) return default;
        try
        {
            var timeline = _session.GetTimelineProperties();
            TimeSpan position = timeline.Position, duration = timeline.EndTime - timeline.StartTime;
            // App chỉ báo vị trí thỉnh thoảng, nên cộng thêm thời gian đã trôi qua.
            if (IsPlaying(_session) && timeline.LastUpdatedTime.Year > 2000)
                position += DateTimeOffset.Now - timeline.LastUpdatedTime;
            return (position > duration ? duration : position, duration);
        }
        catch (COMException)
        {
            return default; // App nhạc vừa đóng.
        }
    }

    private static bool IsPlaying(GlobalSystemMediaTransportControlsSession session) =>
        session.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

    // "SpotifyAB.SpotifyMusic_abc!Spotify" -> "Spotify", "chrome.exe" -> "chrome"
    private static string AppName(string id)
    {
        string name = id[(id.LastIndexOfAny(['!', '\\']) + 1)..];
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
    }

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

        _session = _manager?.GetSessions().FirstOrDefault(s => s.SourceAppUserModelId == _chosenApp)
            ?? _manager?.GetCurrentSession();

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
                ImageSource? cover = await LoadCoverAsync(properties?.Thumbnail);
                info = new MediaInfo(properties?.Title ?? "", properties?.Artist ?? "",
                    AppName(session.SourceAppUserModelId), IsPlaying(session), cover, _manager!.GetSessions().Count);
            }
        }
        catch (Exception ex)
        {
            Storage.Log(ex);
        }
        if (version != _refreshVersion) return;
        _hasTitle = info is { Title.Length: > 0 };
        _wasPlaying = info is { IsPlaying: true };
        Changed?.Invoke(info);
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
