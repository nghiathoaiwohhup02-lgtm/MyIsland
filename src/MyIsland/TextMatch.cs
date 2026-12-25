using System.Globalization;
using System.Text;

namespace MyIsland;

/// <summary>So khớp không phân biệt hoa thường và dấu: "am thanh" tìm ra "Âm thanh".</summary>
public static class TextMatch
{
    /// <summary>0 là không khớp; càng lớn càng khớp.</summary>
    public static int Score(string text, string query)
    {
        string t = Fold(text), q = Fold(query.Trim());
        if (q.Length == 0) return 0;
        if (t == q) return 4;
        if (t.StartsWith(q, StringComparison.Ordinal)) return 3;
        if (t.Contains(" " + q, StringComparison.Ordinal)) return 2;
        return q.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => t.Contains(w, StringComparison.Ordinal)) ? 1 : 0;
    }

    private static string Fold(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (char c in text.ToLowerInvariant().Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                result.Append(c == 'đ' ? 'd' : c);
        return result.ToString();
    }
}
