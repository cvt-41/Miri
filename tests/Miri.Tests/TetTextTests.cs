using Miri.Core;

namespace Miri.Tests;

// Contract (Design.md, Cycle 5), Miri.Core; data comes from the embedded assets/season/tet-text.json:
//   public static class TetText
//     (string Wish, string? Sticker) Envelope(int number, int tetYear, bool vietnamese)   number 1..14; {year} = YearName
//     string Note(string key, bool vietnamese)
//     string YearName(int year)                       "Đinh Mùi" for 2027
//   public sealed record ScrollChoice(string Phrase, string? For);
//   public static class ScrollText
//     const int MaxLength = 40
//     bool TryCommand(string text, out string wish)   "xin chữ Thuận" -> "Thuận"; "xin chữ" -> ""; diacritics optional in the command
//     ScrollChoice Choose(string input, int index)
//       empty -> general phrases. A name (one word, or 2-4 capitalised words) -> For = the name as typed; its last word picks the
//       name phrase for index 0 when known, then the general phrases follow. Anything else -> written as typed (trimmed, max 40), For = null.
//       index wraps around and never throws.
public class TetTextTests
{
    [Fact]
    public void EveryEnvelopeHasAWishAndFiveHaveStickers()
    {
        var vi = Enumerable.Range(1, 14).Select(n => TetText.Envelope(n, 2027, true)).ToList();
        Assert.All(vi, e => Assert.False(string.IsNullOrWhiteSpace(e.Wish)));
        Assert.All(vi, e => Assert.DoesNotContain("{", e.Wish));
        Assert.Equal(5, vi.Count(e => e.Sticker != null));
        Assert.Contains("Đinh Mùi", vi[7].Wish);
        Assert.NotEqual(vi[0].Wish, TetText.Envelope(1, 2027, false).Wish);
    }

    [Theory]
    [InlineData(2027, "Đinh Mùi")]
    [InlineData(2028, "Mậu Thân")]
    [InlineData(2030, "Canh Tuất")]
    [InlineData(2036, "Bính Thìn")]
    public void YearNames(int year, string name) => Assert.Equal(name, TetText.YearName(year));

    [Theory]
    [InlineData("xin chữ Thuận", "Thuận")]
    [InlineData("Xin chữ: Vạn sự như ý!", "Vạn sự như ý!")]
    [InlineData("xin chu Lộc", "Lộc")]
    [InlineData("Miri ơi, xin chữ Tâm", "Tâm")]
    [InlineData("xin chữ", "")]
    [InlineData("xin chữ Kỳ", "Kỳ")]
    [InlineData("xin chữ Kỷ niệm đẹp", "Kỷ niệm đẹp")]
    public void Commands(string text, string wish)
    {
        Assert.True(ScrollText.TryCommand(text, out var w));
        Assert.Equal(wish, w);
    }

    [Theory]
    [InlineData("xin chữ là gì?")]
    [InlineData("cho mình xin chữ ký")]
    [InlineData("xin chu ky")]
    [InlineData("xin chữ ký của sếp")]
    [InlineData("tại sao người ta xin chữ đầu năm")]
    [InlineData("hello")]
    public void NotCommands(string text) => Assert.False(ScrollText.TryCommand(text, out _));

    [Fact]
    public void NamesAndWishes()
    {
        Assert.Equal(new ScrollChoice("Thuận buồm xuôi gió", "Thuận"), ScrollText.Choose("Thuận", 0));
        Assert.Equal(new ScrollChoice("Thuận buồm xuôi gió", "Nguyễn Văn Thuận"), ScrollText.Choose(" Nguyễn Văn Thuận ", 0));
        Assert.Equal("thuận", ScrollText.Choose("thuận", 0).For);
        Assert.NotEqual(ScrollText.Choose("Thuận", 0).Phrase, ScrollText.Choose("Thuận", 1).Phrase);
        var other = ScrollText.Choose("Trang", 0);
        Assert.Equal("Trang", other.For);
        Assert.False(string.IsNullOrWhiteSpace(other.Phrase));
        Assert.Equal(new ScrollChoice("mong cả nhà mạnh khỏe", null), ScrollText.Choose("mong cả nhà mạnh khỏe", 0));
        Assert.Null(ScrollText.Choose("", 0).For);
        Assert.True(ScrollText.Choose(new string('a', 30) + " " + new string('b', 60), 0).Phrase.Length <= ScrollText.MaxLength);
        for (int i = -3; i < 60; i++) Assert.False(string.IsNullOrWhiteSpace(ScrollText.Choose("Thuận", i).Phrase));
    }
}
