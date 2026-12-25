using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;

namespace MyIsland;

public enum SearchKind { App, Setting, File }

public sealed record SearchResult(string Name, string Target, SearchKind Kind)
{
    public string Detail => Kind switch { SearchKind.App => "Ứng dụng", SearchKind.Setting => "Cài đặt Windows", _ => Target };
    public string Glyph => Kind switch { SearchKind.App => "\uECAA", SearchKind.Setting => "\uE713", _ => "\uE8A5" };

    [System.Text.Json.Serialization.JsonIgnore]
    public ImageSource? Icon => Kind switch
    {
        SearchKind.App => Native.GetAppIcon(Target),
        SearchKind.File => Native.GetShellIcon(Target, isUrl: false),
        _ => null,
    };
}

/// <summary>Tìm ứng dụng, trang cài đặt và file trên máy.</summary>
public sealed class SearchService
{
    private const string RecentFile = "recent";
    private const int MaxRecent = 10;

    private static readonly SearchResult[] Settings =
    [
        new("Âm thanh", "ms-settings:sound", SearchKind.Setting),
        new("Bluetooth và thiết bị", "ms-settings:bluetooth", SearchKind.Setting),
        new("Cập nhật Windows", "ms-settings:windowsupdate", SearchKind.Setting),
        new("Hình nền", "ms-settings:personalization-background", SearchKind.Setting),
        new("Màn hình", "ms-settings:display", SearchKind.Setting),
        new("Màu sắc", "ms-settings:colors", SearchKind.Setting),
        new("Mạng và Internet", "ms-settings:network", SearchKind.Setting),
        new("Wi-Fi", "ms-settings:network-wifi", SearchKind.Setting),
        new("Ngày và giờ", "ms-settings:dateandtime", SearchKind.Setting),
        new("Nguồn và pin", "ms-settings:powersleep", SearchKind.Setting),
        new("Ứng dụng đã cài", "ms-settings:appsfeatures", SearchKind.Setting),
        new("Ứng dụng khởi động cùng Windows", "ms-settings:startupapps", SearchKind.Setting),
        new("Dung lượng ổ đĩa", "ms-settings:storagesense", SearchKind.Setting),
    ];

    private readonly List<SearchResult> _recent = Storage.Load<List<SearchResult>>(RecentFile);
    private Task<List<SearchResult>>? _apps;

    public IReadOnlyList<SearchResult> Recent => _recent;

    public void LoadApps() => _apps ??= Native.RunOnStaThread(ReadApps);

    public async Task<List<SearchResult>> FindAsync(string query, CancellationToken cancel)
    {
        query = query.Trim();
        if (query.Length == 0) return [.. _recent];

        string path = query.Trim('"');
        if (Path.IsPathFullyQualified(path) && await Task.Run(() => Path.Exists(path), cancel))
            return [new SearchResult(Path.GetFileName(path.TrimEnd('\\')) is { Length: > 0 } n ? n : path, path, SearchKind.File)];

        LoadApps();
        List<SearchResult> apps = await _apps!;
        cancel.ThrowIfCancellationRequested();
        var results = apps.Concat(Settings)
            .Select(item => (item, score: TextMatch.Score(item.Name, query)))
            .Where(x => x.score > 0)
            .OrderByDescending(x => x.score).ThenBy(x => x.item.Name.Length)
            .Select(x => x.item).Take(8).ToList();

        if (query.Length >= 2)
        {
            List<SearchResult> files = await Native.RunOnStaThread(() => FindFiles(query));
            cancel.ThrowIfCancellationRequested();
            results.AddRange(files);
        }
        return results;
    }

    public void Open(SearchResult result, bool containingFolder)
    {
        if (containingFolder && result.Kind == SearchKind.File)
            Process.Start("explorer.exe", $"/select,\"{result.Target}\"")?.Dispose();
        else if (result.Kind == SearchKind.App)
            Process.Start("explorer.exe", $"\"shell:AppsFolder\\{result.Target}\"")?.Dispose();
        else
            Process.Start(new ProcessStartInfo(result.Target) { UseShellExecute = true })?.Dispose();

        _recent.Remove(result);
        _recent.Insert(0, result);
        if (_recent.Count > MaxRecent) _recent.RemoveRange(MaxRecent, _recent.Count - MaxRecent);
        Storage.TrySave(RecentFile, _recent);
    }

    // Thư mục ảo AppsFolder chứa cả app thường lẫn app từ Store.
    private static List<SearchResult> ReadApps()
    {
        var apps = new List<SearchResult>();
        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", throwOnError: true)!)!;
            foreach (dynamic item in shell.NameSpace("shell:AppsFolder").Items())
                apps.Add(new SearchResult((string)item.Name, (string)item.Path, SearchKind.App));
        }
        catch (Exception ex)
        {
            Storage.Log(ex);
        }
        return apps;
    }

    // Dùng chỉ mục có sẵn của Windows Search nên không phải quét ổ đĩa.
    private static List<SearchResult> FindFiles(string query)
    {
        var files = new List<SearchResult>();
        string text = query.Replace("'", "''").Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]");
        try
        {
            dynamic connection = Activator.CreateInstance(Type.GetTypeFromProgID("ADODB.Connection", throwOnError: true)!)!;
            connection.Open("Provider=Search.CollatorDSO;Extended Properties='Application=Windows';");
            try
            {
                dynamic rows = connection.Execute(
                    "SELECT TOP 12 System.ItemPathDisplay FROM SystemIndex WHERE scope='file:' " +
                    $"AND System.FileName LIKE '%{text}%' ORDER BY System.DateModified DESC");
                while (!(bool)rows.EOF)
                {
                    if (rows.Fields[0].Value is string path)
                        files.Add(new SearchResult(Path.GetFileName(path), path, SearchKind.File));
                    rows.MoveNext();
                }
            }
            finally
            {
                connection.Close();
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException
            or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            // Dịch vụ Windows Search bị tắt: vẫn tìm được ứng dụng và cài đặt.
        }
        return files;
    }
}
