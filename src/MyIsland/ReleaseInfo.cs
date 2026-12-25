using System.Text.Json.Serialization;

namespace MyIsland;

/// <summary>Bản phát hành mới nhất, theo định dạng GitHub Releases.</summary>
public sealed record ReleaseInfo(
    [property: JsonPropertyName("tag_name")] string Tag,
    [property: JsonPropertyName("assets")] List<ReleaseAsset> Assets)
{
    /// <summary>File cài nếu đây là bản mới hơn và có đủ mã băm để kiểm tra; ngược lại là null.</summary>
    public (Version Version, ReleaseAsset Asset)? FindUpdate(Version current)
    {
        if (!Version.TryParse(Tag.TrimStart('v', 'V'), out Version? version)) return null;
        if (Normalize(version) <= Normalize(current)) return null;
        ReleaseAsset? asset = Assets.Find(a => a.Name == "MyIsland.exe" && a.Sha256 is not null);
        return asset is null ? null : (version, asset);
    }

    // "0.3.0" và "0.3.0.0" là một bản.
    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));
}

public sealed record ReleaseAsset(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("browser_download_url")] string Url,
    [property: JsonPropertyName("digest")] string? Digest)
{
    [JsonIgnore]
    public string? Sha256 => Digest is not null && Digest.StartsWith("sha256:", StringComparison.Ordinal) && Digest.Length == 71
        ? Digest[7..].ToLowerInvariant() : null;
}
