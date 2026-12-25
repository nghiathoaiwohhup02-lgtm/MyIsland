using System.IO;
using System.Text.Json;

namespace MyIsland;

public sealed class AppSettings
{
    /// <summary>Đảo có hiện trong ảnh chụp và chia sẻ màn hình không.</summary>
    public bool VisibleInCaptures { get; set; }

    /// <summary>Dùng dock thay taskbar; null là chưa hỏi người dùng.</summary>
    public bool? UseDock { get; set; }

    /// <summary>Dock luôn ẩn, chạm chuột vào mép dưới màn hình mới hiện. Tắt thì chỉ ẩn khi có cửa sổ phóng to.</summary>
    public bool AutoHide { get; set; } = true;

    /// <summary>Mức chỉnh cỡ dock riêng cho từng màn hình; 1 là theo tỉ lệ màn hình.</summary>
    public Dictionary<string, double> DockSizes { get; set; } = [];

    /// <summary>Tìm lời bài hát trên lrclib.net (gửi tên bài và ca sĩ).</summary>
    public bool ShowLyrics { get; set; }

    /// <summary>Thành phố xem thời tiết; trống là chưa chọn.</summary>
    public string City { get; set; } = "";
}

/// <summary>Đọc và ghi dữ liệu trong %APPDATA%\MyIsland.</summary>
public static class Storage
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string Folder { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MyIsland");

    private static string NotesFile => Path.Combine(Folder, "notes.txt");

    public static string LoadNotes() => File.Exists(NotesFile) ? File.ReadAllText(NotesFile) : "";

    public static void SaveNotes(string text) => WriteSafely(NotesFile, text);

    /// <summary>Đọc file JSON; chưa có hoặc bị hỏng thì trả về giá trị mới.</summary>
    public static T Load<T>(string name) where T : new()
    {
        string path = Path.Combine(Folder, name + ".json");
        if (!File.Exists(path)) return new T();
        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json) ?? new T();
        }
        catch (JsonException ex)
        {
            // Giữ lại file hỏng để còn cứu được dữ liệu.
            Log(ex);
            File.Move(path, path + ".hong", overwrite: true);
            return new T();
        }
    }

    public static void Save<T>(string name, T value) =>
        WriteSafely(Path.Combine(Folder, name + ".json"), JsonSerializer.Serialize(value, Json));

    /// <summary>Như <see cref="Save{T}"/> nhưng chỉ ghi log và trả về false khi không ghi được đĩa.</summary>
    public static bool TrySave<T>(string name, T value)
    {
        try
        {
            Save(name, value);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log(ex);
            return false;
        }
    }

    public static void Log(Exception ex)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.AppendAllText(Path.Combine(Folder, "log.txt"),
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {ex}{Environment.NewLine}");
        }
        catch (Exception logError) when (logError is IOException or UnauthorizedAccessException)
        {
            // Không ghi được log thì không còn chỗ nào để báo.
        }
    }

    // Ghi ra file tạm rồi mới thay, để mất điện giữa chừng không làm hỏng file cũ.
    private static void WriteSafely(string path, string content)
    {
        Directory.CreateDirectory(Folder);
        string temp = path + ".tmp";
        File.WriteAllText(temp, content);
        File.Move(temp, path, overwrite: true);
    }
}
