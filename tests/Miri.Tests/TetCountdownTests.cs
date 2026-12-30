using Miri.Brain;

namespace Miri.Tests;

// Contract (Design.md, Cycle 5), Miri.Brain (internal, like Weather):
//   static class TetCountdown
//     static bool IsQuestion(string text)               asks how long until Tết; with or without diacritics
//     static string Answer(DateTime local, Lang lang)
public class TetCountdownTests
{
    [Theory]
    [InlineData("còn mấy ngày nữa Tết?")]
    [InlineData("Còn bao nhiêu ngày nữa là đến Tết")]
    [InlineData("bao lâu nữa tới tết vậy Miri")]
    [InlineData("con may ngay nua tet")]
    [InlineData("còn mấy cái chủ nhật nữa là tết")]
    [InlineData("mấy ngày nữa là Tết Nguyên Đán?")]
    [InlineData("Tết còn bao lâu nữa vậy?")]
    [InlineData("Miri ơi còn bao nhiêu ngày đến Tết nhỉ?")]
    [InlineData("how many days until Tet?")]
    [InlineData("How long until Lunar New Year")]
    [InlineData("how many sundays till tet")]
    public void Asks(string text) => Assert.True(TetCountdown.IsQuestion(text));

    [Theory]
    [InlineData("tết này đi đâu chơi?")]
    [InlineData("Tết ăn gì ngon")]
    [InlineData("Tôi được nghỉ mấy ngày Tết?")]
    [InlineData("nghỉ bao nhiêu ngày tết")]
    [InlineData("how many days before Tet should I send the parcel?")]
    [InlineData("mấy ngày nữa là Tết rồi, nên mua gì?")]
    [InlineData("mấy ngày nữa nghỉ tết mình đi đâu")]
    [InlineData("còn mấy ngày nữa là Giáng sinh")]
    [InlineData("còn mấy ngày nữa là Tết Trung thu")]
    [InlineData("còn mấy ngày nữa là Tết Dương lịch")]
    [InlineData("mở bài Ngày Tết Quê Em")]
    [InlineData("play Bao Giờ Lấy Chồng")]
    [InlineData("how many days until new year")]
    [InlineData("nhà mình còn mấy cái ghế cho tết không")]
    [InlineData("")]
    public void DoesNotAsk(string text) => Assert.False(TetCountdown.IsQuestion(text));

    [Fact]
    public void Answers()
    {
        var vi = TetCountdown.Answer(new DateTime(2026, 12, 29), Lang.Vietnamese);
        Assert.Contains("39 ngày", vi); Assert.Contains("5 Chủ nhật", vi);
        var en = TetCountdown.Answer(new DateTime(2026, 12, 29), Lang.English);
        Assert.Contains("39 days", en); Assert.Contains("5 Sundays", en);
        Assert.Contains("1 day ", TetCountdown.Answer(new DateTime(2027, 2, 5), Lang.English) + " ");
        Assert.DoesNotContain("0 ", TetCountdown.Answer(new DateTime(2027, 2, 5), Lang.Vietnamese));   // no "0 Chủ nhật"
        Assert.Contains("mùng 1", TetCountdown.Answer(new DateTime(2027, 2, 6, 9, 0, 0), Lang.Vietnamese));
        Assert.Contains("mùng 3", TetCountdown.Answer(new DateTime(2027, 2, 8), Lang.Vietnamese));
        Assert.Contains("208 ngày", TetCountdown.Answer(new DateTime(2027, 7, 2), Lang.Vietnamese));     // to 26 Jan 2028
        Assert.False(string.IsNullOrWhiteSpace(TetCountdown.Answer(new DateTime(2040, 1, 1), Lang.English)));
    }
}
