namespace MyIsland;

/// <summary>So đường dẫn của hai file chương trình.</summary>
public static class AppPath
{
    /// <summary>
    /// File đang chạy có phải là ứng dụng đã ghim không. Nhiều app (như Zalo) được ghim bằng file ở thư mục gốc nhưng khi chạy lại là
    /// file cùng tên trong thư mục của từng phiên bản: "...\Zalo\Zalo.exe" và "...\Zalo\Zalo-25.1\Zalo.exe".
    /// </summary>
    /// <param name="pinnedIsGone">
    /// File đã ghim không còn trên máy, thường do app tự cập nhật sang thư mục mới. Còn đủ cả hai thì là hai bản
    /// cài song song (như Revit 2024 và Revit 2025), không được gộp.
    /// </param>
    public static bool IsSameApp(string pinned, string running, Func<bool> pinnedIsGone)
    {
        if (pinned.Equals(running, StringComparison.OrdinalIgnoreCase)) return true;
        var (folderA, nameA) = Split(pinned);
        var (folderB, nameB) = Split(running);
        if (!nameA.Equals(nameB, StringComparison.OrdinalIgnoreCase) || folderA.Length == 0 || folderB.Length == 0) return false;
        return IsInside(folderA, folderB) || IsInside(folderB, folderA) || (AreVersions(folderA, folderB) && pinnedIsGone());
    }

    private static bool IsInside(string inner, string outer) =>
        inner.StartsWith(outer + "\\", StringComparison.OrdinalIgnoreCase);

    // Hai thư mục phiên bản nằm cạnh nhau: "app-1.0" và "app-1.1".
    private static bool AreVersions(string a, string b)
    {
        var (parentA, versionA) = Split(a);
        var (parentB, versionB) = Split(b);
        return parentA.Equals(parentB, StringComparison.OrdinalIgnoreCase) && versionA.Any(char.IsDigit) && versionB.Any(char.IsDigit);
    }

    private static (string Folder, string Name) Split(string path)
    {
        int slash = path.LastIndexOf('\\');
        return slash < 0 ? ("", path) : (path[..slash], path[(slash + 1)..]);
    }
}
