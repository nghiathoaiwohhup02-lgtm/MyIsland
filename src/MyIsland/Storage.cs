using System.IO;
using System.Text.Json;

namespace MyIsland;

/// <summary>Đọc và ghi dữ liệu trong %APPDATA%\MyIsland.</summary>
public static class Storage
{
    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MyIsland");

    private static string NotesFile => Path.Combine(Folder, "notes.txt");
    private static string ShortcutsFile => Path.Combine(Folder, "shortcuts.json");

    public static string LoadNotes() => File.Exists(NotesFile) ? File.ReadAllText(NotesFile) : "";

    public static void SaveNotes(string text) => WriteSafely(NotesFile, text);

    public static List<string> LoadShortcuts()
    {
        if (!File.Exists(ShortcutsFile)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<string>>(File.ReadAllText(ShortcutsFile)) ?? [];
        }
        catch (JsonException ex)
        {
            // Giữ lại file hỏng để còn cứu được dữ liệu.
            Log(ex);
            File.Move(ShortcutsFile, ShortcutsFile + ".hong", overwrite: true);
            return [];
        }
    }

    public static void SaveShortcuts(IEnumerable<string> paths) =>
        WriteSafely(ShortcutsFile, JsonSerializer.Serialize(paths.ToList()));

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
