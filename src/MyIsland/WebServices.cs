using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace MyIsland;

public sealed record DayForecast(DateOnly Day, int Code, double Max, double Min);
public sealed record WeatherReport(string Place, double Temperature, int Code, List<DayForecast> Days);

/// <summary>Các dịch vụ trên mạng: thời tiết (Open-Meteo) và lời bài hát (LRCLIB).</summary>
public static class WebServices
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("MyIsland/0.2");
        return client;
    }

    /// <summary>Trả về null khi không tìm thấy thành phố.</summary>
    public static async Task<WeatherReport?> GetWeatherAsync(string city)
    {
        var places = await Http.GetFromJsonAsync<PlaceResult>(
            $"https://geocoding-api.open-meteo.com/v1/search?count=1&language=vi&name={Uri.EscapeDataString(city)}");
        if (places?.Results is not [var place, ..]) return null;

        var forecast = await Http.GetFromJsonAsync<Forecast>(string.Create(CultureInfo.InvariantCulture,
            $"https://api.open-meteo.com/v1/forecast?latitude={place.Latitude}&longitude={place.Longitude}&current=temperature_2m,weather_code&daily=weather_code,temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days=4"));
        if (forecast?.Current is null || forecast.Daily is null) return null;

        Daily daily = forecast.Daily;
        var days = daily.Time.Select((t, i) => new DayForecast(
            DateOnly.ParseExact(t, "yyyy-MM-dd", CultureInfo.InvariantCulture), daily.Code[i], daily.Max[i], daily.Min[i])).ToList();
        return new WeatherReport(place.Name, forecast.Current.Temperature, forecast.Current.Code, days);
    }

    /// <summary>Lời có mốc thời gian; trống khi không có bài này.</summary>
    public static async Task<Lyrics> GetLyricsAsync(string title, string artist, TimeSpan duration)
    {
        string url = $"https://lrclib.net/api/get?track_name={Uri.EscapeDataString(title)}&artist_name={Uri.EscapeDataString(artist)}";
        if (duration > TimeSpan.Zero) url += $"&duration={(int)duration.TotalSeconds}";
        using HttpResponseMessage response = await Http.GetAsync(url);
        if (response.StatusCode == HttpStatusCode.NotFound) return Lyrics.Parse(null);
        response.EnsureSuccessStatusCode();
        return Lyrics.Parse((await response.Content.ReadFromJsonAsync<LyricsResult>())?.SyncedLyrics);
    }

    /// <summary>Tên tiếng Việt của mã thời tiết WMO.</summary>
    public static string Describe(int code) => code switch
    {
        0 => "Trời quang", 1 or 2 => "Ít mây", 3 => "Nhiều mây", 45 or 48 => "Sương mù",
        >= 51 and <= 57 => "Mưa phùn", >= 61 and <= 67 => "Mưa", >= 71 and <= 77 => "Tuyết",
        >= 80 and <= 82 => "Mưa rào", 85 or 86 => "Mưa tuyết", >= 95 => "Giông", _ => "Không rõ",
    };

    private sealed record PlaceResult(List<Place>? Results);
    private sealed record Place(string Name, double Latitude, double Longitude);
    private sealed record LyricsResult(string? SyncedLyrics);
    private sealed record Forecast(Current? Current, Daily? Daily);
    private sealed record Current(
        [property: JsonPropertyName("temperature_2m")] double Temperature,
        [property: JsonPropertyName("weather_code")] int Code);
    private sealed record Daily(
        List<string> Time,
        [property: JsonPropertyName("weather_code")] List<int> Code,
        [property: JsonPropertyName("temperature_2m_max")] List<double> Max,
        [property: JsonPropertyName("temperature_2m_min")] List<double> Min);
}
