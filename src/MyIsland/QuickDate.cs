using System.Text.RegularExpressions;

namespace MyIsland;

/// <summary>Tách ngày giờ khỏi câu tiếng Việt, ví dụ "gọi mẹ 6h tối mai".</summary>
public sealed record QuickDate(string Text, DateOnly? Day, TimeOnly? Time)
{
    private const RegexOptions Options = RegexOptions.CultureInvariant;

    private static readonly Regex Later = new(
        @"\b(?:sau\s+)?(\d{1,3})\s*(phút|p|tiếng|giờ|h)\s+nữa\b", Options | RegexOptions.IgnoreCase);
    private static readonly Regex Clock = new(
        @"\b(?:lúc\s+)?(\d{1,2})(?:\s*(?:h|giờ)\s*([0-5]\d|rưỡi)?|:([0-5]\d))(?!\w)(?:\s*(sáng|trưa|chiều|tối|đêm)\b)?",
        Options | RegexOptions.IgnoreCase);
    // Phân biệt hoa thường: "mai" là ngày mai, "Mai" là tên người.
    private static readonly Regex RelativeDay = new(
        @"\b(?:(sáng|trưa|chiều|tối)\s+|ngày\s+)?(hôm nay|nay|mai|mốt|kia)\b", Options);
    private static readonly Regex Weekday = new(
        @"\b(?:thứ\s*([2-7]|hai|ba|tư|năm|sáu|bảy)|(chủ nhật))(\s+tuần sau)?\b", Options | RegexOptions.IgnoreCase);
    private static readonly Regex Date = new(
        @"\b(?:ngày\s+)?(\d{1,2})/(\d{1,2})(?:/(\d{4}))?\b", Options | RegexOptions.IgnoreCase);

    public static QuickDate Parse(string input, DateTime now)
    {
        string text = input.Trim();
        DateOnly today = DateOnly.FromDateTime(now);
        DateOnly? day = null;
        TimeOnly? time = null;

        if (Later.Match(text) is { Success: true } later)
        {
            int amount = int.Parse(later.Groups[1].Value);
            bool minutes = later.Groups[2].Value.StartsWith('p') || later.Groups[2].Value.StartsWith('P');
            DateTime due = now + (minutes ? TimeSpan.FromMinutes(amount) : TimeSpan.FromHours(amount));
            return new QuickDate(Clean(Remove(text, later), input), DateOnly.FromDateTime(due),
                new TimeOnly(due.Hour, due.Minute));
        }

        string period = "";
        if (Clock.Match(text) is { Success: true } clock && int.Parse(clock.Groups[1].Value) < 24)
        {
            string minute = clock.Groups[2].Success ? clock.Groups[2].Value : clock.Groups[3].Value;
            time = new TimeOnly(int.Parse(clock.Groups[1].Value),
                minute.Length == 0 ? 0 : char.IsDigit(minute[0]) ? int.Parse(minute) : 30);
            period = clock.Groups[4].Value.ToLowerInvariant();
            text = Remove(text, clock);
        }

        if (RelativeDay.Match(text) is { Success: true } relative && IsRealDay(relative))
        {
            day = relative.Groups[2].Value switch { "mai" => today.AddDays(1), "mốt" or "kia" => today.AddDays(2), _ => today };
            // Đã có buổi đi kèm giờ thì chữ buổi còn lại thuộc nội dung ("ăn trưa 12h trưa mai").
            bool keepPeriod = period.Length > 0 && relative.Groups[1].Success;
            if (period.Length == 0) period = relative.Groups[1].Value;
            Group removed = keepPeriod ? relative.Groups[2] : relative;
            text = text.Remove(removed.Index, removed.Length);
        }
        else if (Weekday.Match(text) is { Success: true } weekday)
        {
            day = NextWeekday(today, weekday);
            text = Remove(text, weekday);
        }
        else if (Date.Match(text) is { Success: true } date && ToDate(date, today) is { } parsed)
        {
            day = parsed;
            text = Remove(text, date);
        }

        if (time is { } t)
        {
            if (period is "chiều" or "tối" or "trưa" && t.Hour is > 0 and < 11) t = t.AddHours(12);
            if (period is "chiều" or "tối" && t.Hour == 11) t = t.AddHours(12);
            if (period == "đêm" && t.Hour == 12) t = t.AddHours(-12);
            else if (period == "đêm" && t.Hour is >= 8 and < 12) t = t.AddHours(12);
            time = t;
            day ??= today.ToDateTime(t) > now ? today : today.AddDays(1);
        }
        return new QuickDate(Clean(text, input), day, time);
    }

    // "nay" và "kia" đứng một mình thường không phải ngày ("lâu nay", "cái kia").
    private static bool IsRealDay(Match match) =>
        match.Groups[2].Value is "hôm nay" or "mai"
        || match.Groups[1].Success
        || match.Value.StartsWith("ngày", StringComparison.Ordinal);

    private static DateOnly NextWeekday(DateOnly today, Match match)
    {
        // Thứ 2 = 0 ... Chủ nhật = 6.
        int target = match.Groups[2].Success ? 6 : match.Groups[1].Value.ToLowerInvariant() switch
        {
            "2" or "hai" => 0, "3" or "ba" => 1, "4" or "tư" => 2,
            "5" or "năm" => 3, "6" or "sáu" => 4, _ => 5,
        };
        int current = ((int)today.DayOfWeek + 6) % 7;
        if (match.Groups[3].Success) return today.AddDays(7 - current + target);
        int days = (target - current + 7) % 7;
        return today.AddDays(days == 0 ? 7 : days);
    }

    private static DateOnly? ToDate(Match match, DateOnly today)
    {
        int day = int.Parse(match.Groups[1].Value), month = int.Parse(match.Groups[2].Value);
        bool hasYear = match.Groups[3].Success;
        int year = hasYear ? int.Parse(match.Groups[3].Value) : today.Year;
        if (month is < 1 or > 12 || year < 1 || day < 1 || day > DateTime.DaysInMonth(year, month)) return null;
        var date = new DateOnly(year, month, day);
        return !hasYear && date < today ? date.AddYears(1) : date;
    }

    private static string Remove(string text, Match match) => text.Remove(match.Index, match.Length);

    private static string Clean(string text, string original)
    {
        text = Regex.Replace(text, @"\s+", " ").Trim(' ', ',', '-');
        text = Regex.Replace(text, @"\s+(lúc|vào)$", "", RegexOptions.IgnoreCase);
        return text.Length > 0 ? text : original.Trim();
    }
}
