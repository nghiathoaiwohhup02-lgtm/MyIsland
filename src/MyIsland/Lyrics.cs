using System.Globalization;
using System.Text.RegularExpressions;

namespace MyIsland;

/// <summary>Lời bài hát có mốc thời gian (định dạng LRC).</summary>
public sealed class Lyrics
{
    private static readonly Regex Stamp = new(@"\[(\d{1,3}):(\d{2}(?:\.\d{1,3})?)\]", RegexOptions.CultureInvariant);
    private readonly List<(TimeSpan At, string Text)> _lines = [];

    public bool IsEmpty => _lines.Count == 0;

    public static Lyrics Parse(string? lrc)
    {
        var lyrics = new Lyrics();
        foreach (string line in (lrc ?? "").Split('\n'))
        {
            string text = Stamp.Replace(line, "").Trim();
            foreach (Match m in Stamp.Matches(line))
            {
                double seconds = int.Parse(m.Groups[1].Value) * 60
                    + double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                lyrics._lines.Add((TimeSpan.FromSeconds(seconds), text));
            }
        }
        lyrics._lines.Sort((a, b) => a.At.CompareTo(b.At));
        return lyrics;
    }

    /// <summary>Câu đang hát và câu kế tiếp.</summary>
    public (string Current, string Next) At(TimeSpan position)
    {
        int index = _lines.FindLastIndex(l => l.At <= position);
        return (index >= 0 ? _lines[index].Text : "", index + 1 < _lines.Count ? _lines[index + 1].Text : "");
    }
}
