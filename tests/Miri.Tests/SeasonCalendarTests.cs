using Miri.Core;

namespace Miri.Tests;

// Contract (Design.md, Cycle 5), Miri.Core:
//   public sealed record TetInfo(DateOnly Mung1, DateOnly OngTao, int DaysLeft, int SundaysLeft, bool Countdown,
//       bool Outfit, int EnvelopesReady, bool CalmDays, bool OngTaoDay, bool Greeting);
//   public static class SeasonCalendar
//     TetInfo? Tet(DateTime local)      null outside mùng 1 - 60 .. mùng 1 + 14 (and after the table, 2027-2036)
//     DateOnly? NextTet(DateTime local) the next mùng 1, today included; null after the table
//     bool DefaultOn(string culture, string uiCulture, string timeZoneId)
//   T = mùng 1. DaysLeft = whole days to T, 0 from T on. SundaysLeft = Sundays after today and before T.
//   Countdown: before T. Outfit: ông Táo day..T+6. EnvelopesReady: 1 on T-7, +1 a day, 14 from T+6 on, 0 before T-7.
//   CalmDays: T..T+2. Greeting: T..T+6.
public class SeasonCalendarTests
{
    private static TetInfo At(string d) => SeasonCalendar.Tet(DateTime.Parse(d))!;

    [Theory]   // from Ho Ngoc Duc's algorithm at UTC+7; 2030 is one day before Chinese New Year
    [InlineData("2027-02-06", "2027-01-30")]
    [InlineData("2028-01-26", "2028-01-19")]
    [InlineData("2029-02-13", "2029-02-06")]
    [InlineData("2030-02-02", "2030-01-26")]
    [InlineData("2031-01-23", "2031-01-16")]
    [InlineData("2032-02-11", "2032-02-04")]
    [InlineData("2033-01-31", "2033-01-23")]
    [InlineData("2034-02-19", "2034-02-11")]
    [InlineData("2035-02-08", "2035-01-31")]
    [InlineData("2036-01-28", "2036-01-20")]
    public void Table(string mung1, string ongTao)
    {
        var t = At(mung1);
        Assert.Equal(DateOnly.Parse(mung1), t.Mung1);
        Assert.Equal(DateOnly.Parse(ongTao), t.OngTao);
        Assert.True(At(ongTao).OngTaoDay);
        Assert.True(At(ongTao).Outfit);
    }

    [Theory]
    [InlineData("2026-12-29 09:00", 39, 5)]
    [InlineData("2027-01-31 23:59", 6, 0)]    // a Sunday: today doesn't count
    [InlineData("2027-02-05 23:59", 1, 0)]
    [InlineData("2027-02-06 00:00", 0, 0)]
    public void DaysAndSundays(string at, int days, int sundays)
    {
        var t = At(at);
        Assert.Equal((days, sundays, days > 0), (t.DaysLeft, t.SundaysLeft, t.Countdown));
    }

    [Theory]   //                  outfit envelopes calm greeting
    [InlineData("2027-01-29", false, 0, false, false)]
    [InlineData("2027-01-30", true, 1, false, false)]
    [InlineData("2027-02-05", true, 7, false, false)]
    [InlineData("2027-02-06", true, 8, true, true)]
    [InlineData("2027-02-08", true, 10, true, true)]
    [InlineData("2027-02-09", true, 11, false, true)]
    [InlineData("2027-02-12", true, 14, false, true)]
    [InlineData("2027-02-13", false, 14, false, false)]
    [InlineData("2027-02-20", false, 14, false, false)]
    [InlineData("2033-01-23", true, 0, false, false)]   // 30-day tháng Chạp: ông Táo is T-8, envelopes start on T-7
    [InlineData("2033-01-24", true, 1, false, false)]
    public void Phases(string at, bool outfit, int envelopes, bool calm, bool greeting)
    {
        var t = At(at);
        Assert.Equal((outfit, envelopes, calm, greeting), (t.Outfit, t.EnvelopesReady, t.CalmDays, t.Greeting));
    }

    [Theory]
    [InlineData("2026-12-07", false)]
    [InlineData("2026-12-08", true)]    // T-60
    [InlineData("2027-02-20 23:59", true)]
    [InlineData("2027-02-21", false)]
    [InlineData("2027-07-01", false)]
    [InlineData("2036-02-11", true)]
    [InlineData("2036-12-20", false)]   // past the table
    public void SeasonWindow(string at, bool inSeason) => Assert.Equal(inSeason, SeasonCalendar.Tet(DateTime.Parse(at)) != null);

    [Theory]   // bool IsGiaoThua(DateTime local): the first minute of mùng 1
    [InlineData("2027-02-05 23:59:59", false)]
    [InlineData("2027-02-06 00:00:00", true)]
    [InlineData("2027-02-06 00:00:59", true)]
    [InlineData("2027-02-06 00:01:00", false)]
    [InlineData("2027-02-07 00:00:10", false)]
    [InlineData("2027-01-01 00:00:10", false)]
    public void GiaoThua(string at, bool now) => Assert.Equal(now, SeasonCalendar.IsGiaoThua(DateTime.Parse(at)));

    [Fact]
    public void NextTetWorksAllYear()
    {
        Assert.Equal(new DateOnly(2027, 2, 6), SeasonCalendar.NextTet(new DateTime(2027, 2, 6, 23, 0, 0)));
        Assert.Equal(new DateOnly(2028, 1, 26), SeasonCalendar.NextTet(new DateTime(2027, 2, 7)));
        Assert.Null(SeasonCalendar.NextTet(new DateTime(2036, 6, 1)));
    }

    [Theory]
    [InlineData("en-US", "en-US", "SE Asia Standard Time", true)]   // the user's own PC
    [InlineData("vi-VN", "en-US", "Pacific Standard Time", true)]
    [InlineData("en-US", "vi-VN", "Pacific Standard Time", true)]
    [InlineData("en-US", "en-US", "Pacific Standard Time", false)]
    [InlineData("zh-CN", "zh-CN", "China Standard Time", false)]
    public void DefaultOn(string culture, string ui, string tz, bool on) => Assert.Equal(on, SeasonCalendar.DefaultOn(culture, ui, tz));
}
