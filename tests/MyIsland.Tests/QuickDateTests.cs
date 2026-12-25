namespace MyIsland.Tests;

public class QuickDateTests
{
    // Thứ 6, 25/12/2026, 10:00
    private static readonly DateTime Now = new(2026, 12, 25, 10, 0, 0);

    [Theory]
    [InlineData("gọi mẹ 6h tối mai", "gọi mẹ", "2026-12-26", "18:00")]
    [InlineData("tối mai 9h xem phim", "xem phim", "2026-12-26", "21:00")]
    [InlineData("họp lúc 14h30", "họp", "2026-12-25", "14:30")]
    [InlineData("họp 9h", "họp", "2026-12-26", "09:00")]
    [InlineData("uống thuốc 7 giờ rưỡi tối", "uống thuốc", "2026-12-25", "19:30")]
    [InlineData("tắt bếp 15 phút nữa", "tắt bếp", "2026-12-25", "10:15")]
    [InlineData("đón con 2 tiếng nữa", "đón con", "2026-12-25", "12:00")]
    [InlineData("nộp báo cáo thứ 2", "nộp báo cáo", "2026-12-28", null)]
    [InlineData("nộp báo cáo thứ sáu", "nộp báo cáo", "2027-01-01", null)]
    [InlineData("đi chợ chủ nhật", "đi chợ", "2026-12-27", null)]
    [InlineData("họp nhóm thứ 4 tuần sau", "họp nhóm", "2026-12-30", null)]
    [InlineData("đóng tiền nhà 5/1", "đóng tiền nhà", "2027-01-05", null)]
    [InlineData("sinh nhật 30/12/2026 8:15", "sinh nhật", "2026-12-30", "08:15")]
    [InlineData("ăn trưa 12h trưa mai", "ăn trưa", "2026-12-26", "12:00")]
    public void FindsDayAndTime(string input, string text, string day, string? time)
    {
        QuickDate result = QuickDate.Parse(input, Now);
        Assert.Equal(text, result.Text);
        Assert.Equal(DateOnly.Parse(day), result.Day);
        Assert.Equal(time is null ? null : TimeOnly.Parse(time), result.Time);
    }

    [Theory]
    [InlineData("gọi chị Mai")]
    [InlineData("mua cái kia")]
    [InlineData("đọc chương 31/2")]
    [InlineData("mua 3 hộp sữa")]
    public void LeavesOrdinaryTextAlone(string input)
    {
        QuickDate result = QuickDate.Parse(input, Now);
        Assert.Equal(new QuickDate(input, null, null), result);
    }

    [Fact]
    public void KeepsOriginalTextWhenOnlyADateIsGiven() =>
        Assert.Equal("ngày mai", QuickDate.Parse("ngày mai", Now).Text);
}
