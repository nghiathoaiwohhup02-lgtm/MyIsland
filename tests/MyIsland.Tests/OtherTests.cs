namespace MyIsland.Tests;

public class LyricsTests
{
    [Fact]
    public void FindsCurrentAndNextLine()
    {
        Lyrics lyrics = Lyrics.Parse("[ar:Ai đó]\n[00:10.50]Câu một\n[00:20.00]Câu hai\n");
        Assert.Equal(("", "Câu một"), lyrics.At(TimeSpan.FromSeconds(5)));
        Assert.Equal(("Câu một", "Câu hai"), lyrics.At(TimeSpan.FromSeconds(10.5)));
        Assert.Equal(("Câu hai", ""), lyrics.At(TimeSpan.FromSeconds(99)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("lời không có mốc thời gian")]
    public void IsEmptyWithoutStamps(string? lrc) => Assert.True(Lyrics.Parse(lrc).IsEmpty);
}

public class BlurTests
{
    [Fact]
    public void KeepsAFlatColour()
    {
        byte[] pixels = Enumerable.Repeat((byte)200, 6 * 5 * 4).ToArray();
        Blur.Apply(pixels, 6, 5, 2);
        Assert.All(pixels, p => Assert.Equal(200, p));
    }

    [Fact]
    public void MeasuresBrightness()
    {
        Assert.Equal(1, Blur.Brightness(Enumerable.Repeat((byte)255, 16).ToArray()), 3);
        Assert.Equal(0, Blur.Brightness(new byte[16]), 3);
    }

    [Fact]
    public void SpreadsASharpEdge()
    {
        byte[] pixels = new byte[10 * 4 * 4];
        for (int y = 0; y < 4; y++)
            for (int x = 5; x < 10; x++)
                for (int c = 0; c < 4; c++) pixels[(y * 10 + x) * 4 + c] = 255;
        Blur.Apply(pixels, 10, 4, 1);
        Assert.InRange(pixels[4 * 4], 40, 215);
        Assert.InRange(pixels[5 * 4], 40, 215);
    }
}

public class StorageTests : IDisposable
{
    private readonly string _name = "test-" + Guid.NewGuid().ToString("N");
    private string File_ => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MyIsland", _name + ".json");

    [Fact]
    public void RoundTrips()
    {
        string[] value = [@"C:\Tài liệu\a.lnk", "https://example.com/?a=1&b=2"];
        Storage.Save(_name, value.ToList());
        Assert.Equal(value, Storage.Load<List<string>>(_name));
        Assert.False(File.Exists(File_ + ".tmp"));
    }

    [Fact]
    public void MissingFileGivesDefault() => Assert.Empty(Storage.Load<List<string>>(_name));

    [Fact]
    public void KeepsABrokenFileAside()
    {
        Storage.Save(_name, new List<string>());
        File.WriteAllText(File_, "{hong");
        Assert.Empty(Storage.Load<List<string>>(_name));
        Assert.Equal("{hong", File.ReadAllText(File_ + ".hong"));
    }

    public void Dispose()
    {
        foreach (string path in (string[])[File_, File_ + ".hong"])
            if (File.Exists(path)) File.Delete(path);
    }
}

public class TextMatchTests
{
    [Theory]
    [InlineData("Âm thanh", "am thanh", 4)]
    [InlineData("Đồng hồ", "dong", 3)]
    [InlineData("Microsoft Edge", "edge", 2)]
    [InlineData("Visual Studio Code", "code visual", 1)]
    [InlineData("Notepad", "word", 0)]
    [InlineData("Notepad", " ", 0)]
    public void ScoresMatches(string text, string query, int score) => Assert.Equal(score, TextMatch.Score(text, query));
}

public class TaskItemTests
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.Now);

    [Fact]
    public void OnlyUnfinishedPastTasksAreOverdue()
    {
        Assert.True(new TaskItem { Day = Today.AddDays(-1) }.IsOverdue);
        Assert.False(new TaskItem { Day = Today.AddDays(-1), Done = true }.IsOverdue);
        Assert.False(new TaskItem { Day = Today }.IsOverdue);
        Assert.False(new TaskItem().IsOverdue);
    }

    [Fact]
    public void ShowsFriendlyDueText()
    {
        Assert.Equal("Ngày mai 18:00", new TaskItem { Day = Today.AddDays(1), Time = new TimeOnly(18, 0) }.DueText);
        Assert.Equal("", new TaskItem().DueText);
    }
}

public class ReleaseInfoTests
{
    private static readonly string Digest = "sha256:" + new string('A', 64);

    private static ReleaseInfo Release(string tag, string? digest, string name = "MyIsland.exe") =>
        System.Text.Json.JsonSerializer.Deserialize<ReleaseInfo>(System.Text.Json.JsonSerializer.Serialize(new
        {
            tag_name = tag,
            assets = new[] { new { name, browser_download_url = "https://example.com/a", digest } },
        }))!;

    [Fact]
    public void FindsANewerRelease()
    {
        var update = Release("v0.4.0", Digest).FindUpdate(new Version(0, 3, 9, 0));
        Assert.Equal(new Version(0, 4, 0), update?.Version);
        Assert.Equal(new string('a', 64), update?.Asset.Sha256);
    }

    [Theory]
    [InlineData("v0.3.0")]
    [InlineData("v0.2.9")]
    [InlineData("ban-thu")]
    public void IgnoresOtherTags(string tag) => Assert.Null(Release(tag, Digest).FindUpdate(new Version(0, 3, 0, 0)));

    [Fact]
    public void IgnoresFilesThatCannotBeVerified()
    {
        Assert.Null(Release("v9.0.0", null).FindUpdate(new Version(0, 3, 0)));
        Assert.Null(Release("v9.0.0", "sha256:ngan").FindUpdate(new Version(0, 3, 0)));
        Assert.Null(Release("v9.0.0", Digest, "khac.exe").FindUpdate(new Version(0, 3, 0)));
    }
}
