using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;

namespace MyIsland;

public enum UpdateResult { Ready, UpToDate, NoRelease, Failed }

/// <summary>Tìm bản mới trên GitHub Releases, tải về và kiểm tra trước khi cài.</summary>
public sealed class Updater
{
    private const string ReleaseUrl = "https://api.github.com/repos/nghiathoaiwohhup02-lgtm/MyIsland/releases/latest";
    private static readonly HttpClient Http = CreateClient();

    private readonly Uri _source = new(ReleaseUrl);
    private string? _readyFile;

    /// <summary>Bản đã tải xong và chờ người dùng đồng ý cài.</summary>
    public Version? ReadyVersion { get; private set; }

    public Updater()
    {
        // Chỉ để kiểm tra tự động: cho phép đổi nguồn, nhưng chỉ sang chính máy này.
        if (Uri.TryCreate(Environment.GetEnvironmentVariable("MYISLAND_TEST_UPDATE_URL"), UriKind.Absolute, out Uri? test)
            && test.IsLoopback)
        {
            _source = test;
            FirstCheck = TimeSpan.FromSeconds(1);
        }
    }

    public TimeSpan FirstCheck { get; } = TimeSpan.FromSeconds(30);
    public static TimeSpan Interval { get; } = TimeSpan.FromMinutes(10);

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("MyIsland");
        return client;
    }

    /// <summary>Đã thấy bản mới và bắt đầu tải.</summary>
    public event Action<Version>? Downloading;

    /// <summary>Tải sẵn bản mới nếu có. <see cref="UpdateResult.Ready"/> nghĩa là gọi được <see cref="Apply"/>.</summary>
    public async Task<UpdateResult> CheckAsync()
    {
        try
        {
            using HttpResponseMessage response = await Http.GetAsync(_source);
            if (response.StatusCode == HttpStatusCode.NotFound) return UpdateResult.NoRelease;
            response.EnsureSuccessStatusCode();
            var release = await response.Content.ReadFromJsonAsync<ReleaseInfo>();
            if (release?.FindUpdate(typeof(App).Assembly.GetName().Version!) is not var (version, asset))
                return UpdateResult.UpToDate;

            if (version != ReadyVersion)
            {
                Downloading?.Invoke(version);
                _readyFile = await DownloadAsync(version, asset);
                ReadyVersion = version;
            }
            return UpdateResult.Ready;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException
            or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
            Storage.Log(ex);
            return UpdateResult.Failed;
        }
    }

    /// <summary>Mở bản mới; nó tự thay bản đang chạy.</summary>
    public void Apply()
    {
        if (_readyFile is null) return;
        Process.Start(new ProcessStartInfo(_readyFile, "--install"))?.Dispose();
    }

    /// <summary>Dọn file cập nhật đã dùng xong.</summary>
    public static void CleanUp()
    {
        try
        {
            if (Directory.Exists(Installer.UpdateFolder)) Directory.Delete(Installer.UpdateFolder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Trình cài bản mới chưa thoát hẳn; lần mở sau sẽ dọn.
        }
    }

    private async Task<string> DownloadAsync(Version version, ReleaseAsset asset)
    {
        var url = new Uri(asset.Url);
        if (url.Scheme != Uri.UriSchemeHttps && !(url.IsLoopback && _source.IsLoopback))
            throw new InvalidDataException("Địa chỉ tải bản mới không dùng HTTPS.");

        Directory.CreateDirectory(Installer.UpdateFolder);
        string file = Path.Combine(Installer.UpdateFolder, $"MyIsland-{version}.exe");
        // Đã tải từ lần trước nhưng người dùng chưa cập nhật thì dùng lại.
        if (File.Exists(file) && await HashAsync(file) == asset.Sha256) return file;
        string partial = file + ".part";
        using (HttpResponseMessage response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead))
        {
            response.EnsureSuccessStatusCode();
            await using Stream input = await response.Content.ReadAsStreamAsync();
            await using FileStream output = File.Create(partial);
            await input.CopyToAsync(output);
        }

        if (await HashAsync(partial) != asset.Sha256)
        {
            File.Delete(partial);
            throw new InvalidDataException($"Bản {version} tải về không khớp mã băm, đã bỏ.");
        }
        File.Move(partial, file, overwrite: true);
        return file;
    }

    private static async Task<string> HashAsync(string path)
    {
        await using FileStream file = File.OpenRead(path);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(file));
    }
}
