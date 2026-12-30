using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Miri.Core;
using Miri.Pet;

namespace Miri.Tests;

// Contract (Design.md, Cycle 5), Miri.Pet:
//   public static class ScrollPainter   // red paper, gold border, Charm Bold lettering, small paw stamp; 1080x1440 at 96 dpi
//     BitmapSource Paint(string phrase, string? forName, string yearLine)    frozen
//     string Save(BitmapSource image, string folder, string phrase, DateTime now)  creates the folder, returns the new PNG's full path, never overwrites
//     internal GlyphTypeface Font
//     internal Rect TextBounds(string phrase, string? forName, string yearLine)    union of all drawn text
public sealed class ScrollPainterTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "miri-scroll-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private static void Sta(Action a)
    {
        Exception? error = null;
        var t = new Thread(() => { try { a(); } catch (Exception ex) { error = ex; } });
        t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join();
        if (error != null) throw new Xunit.Sdk.XunitException(error.ToString());
    }

    [Fact]
    public void FontHasEveryVietnameseLetter() => Sta(() =>
    {
        const string marks = "\u0300\u0301\u0303\u0309\u0323";
        var letters = "aăâbcdđeêghiklmnoôơpqrstuưvxy0123456789.,!?-".ToList();
        letters.AddRange("aăâeêioôơuưy".SelectMany(b => marks.Select(m => (b.ToString() + m).Normalize()[0])));
        var map = ScrollPainter.Font.CharacterToGlyphMap;
        var missing = letters.Concat(letters.Select(char.ToUpperInvariant)).Where(c => !map.ContainsKey(c)).ToList();
        Assert.True(missing.Count == 0, "missing: " + string.Join(" ", missing));
        Assert.Contains("Charm", ScrollPainter.Font.FamilyNames.Values.First());
    });

    [Fact]
    public void SizeAndTextStayInside() => Sta(() =>
    {
        var inner = new Rect(90, 90, 900, 1260);
        foreach (var p in new[] { "Lộc", "Thuận buồm xuôi gió", new string('W', 40), "Nghiêng nghiêng nghiêng nghiêng nghiêng no" })
            foreach (var who in new[] { null, "Nguyễn Hoàng Phương Thuận" })
                Assert.True(inner.Contains(ScrollPainter.TextBounds(p, who, "Xuân Đinh Mùi 2027")), p + " / " + who);
        var img = ScrollPainter.Paint("Thuận buồm xuôi gió", "Thuận", "Xuân Đinh Mùi 2027");
        Assert.Equal((1080, 1440, true), (img.PixelWidth, img.PixelHeight, img.IsFrozen));
    });

    // internal IReadOnlyList<string> Lines(string phrase): break after punctuation first, then lines of two words, an odd word joins the last line;
    // a clause of up to three words stays whole.
    [Theory]
    [InlineData("Lộc", "Lộc")]
    [InlineData("Thuận buồm xuôi gió", "Thuận buồm|xuôi gió")]
    [InlineData("Deadline ở xa, lộc ở gần", "Deadline ở xa,|lộc ở gần")]
    [InlineData("Tâm an vạn sự an", "Tâm an|vạn sự an")]
    [InlineData("Ăn ngon, ngủ kỹ, tiền đầy ví", "Ăn ngon,|ngủ kỹ,|tiền đầy ví")]
    public void BreaksLinesNaturally(string phrase, string lines) => Assert.Equal(lines.Split('|'), ScrollPainter.Lines(phrase));

    [Fact]
    public void LetteringFillsThePaper() => Sta(() =>
    {
        foreach (var p in new[] { "Lộc", "Thuận buồm xuôi gió" })
            Assert.True(ScrollPainter.TextBounds(p, null, "").Width >= 500, p);
    });

    [Fact]
    public void SavesSafeNamesWithoutOverwriting() => Sta(() =>
    {
        var img = ScrollPainter.Paint("Lộc", null, "2027");
        var now = new DateTime(2027, 2, 1, 9, 0, 0);
        var a = ScrollPainter.Save(img, _dir, "../a:b*?<Lộc>\\CON", now);
        var b = ScrollPainter.Save(img, _dir, "../a:b*?<Lộc>\\CON", now);
        Assert.NotEqual(a, b);
        Assert.All(new[] { a, b }, f => { Assert.Equal(_dir, Path.GetDirectoryName(f)); Assert.True(new FileInfo(f).Length > 1000); });
        Assert.EndsWith(".png", a);
    });
}
