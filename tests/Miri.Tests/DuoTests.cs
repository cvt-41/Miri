using System.Text.Json;
using Miri.App;
using Miri.Core;

namespace Miri.Tests;

/// <summary>Scenes and commands, with made-up texts.</summary>
public class DuoTests
{
    private static ExtrasText T(string s) => new([s], [s]);
    private static ExtrasBeat Say(string s) => new("her", Say: T(s), Wait: 1);
    private static ExtrasPlay Play(string id, string? when = null) => new(id, [Say(id)], When: when);

    // ------------------------------------------------------------------ when

    [Fact]
    public void LivelyIsTenToTwentyFiveMinutes()
    {
        for (int seed = 0; seed < 50; seed++)
        {
            double now = 1000;
            var d = new DuoDirector(new Random(seed), () => now);
            now += 10 * 60 - 1;
            Assert.False(d.Due("lively"));
            now += 15 * 60 + 1;
            Assert.True(d.Due("lively"));
            d.Started(Play("a"));
            Assert.False(d.Due("lively"));
        }
    }

    [Fact]
    public void CalmIsAnHourAndOffIsNever()
    {
        double now = 0;
        var d = new DuoDirector(new Random(1), () => now);
        now = 3599;
        Assert.True(d.Due("lively"));
        Assert.False(d.Due("calm"));
        now = 3601;
        Assert.True(d.Due("calm"));
        now = 1e6;
        Assert.False(d.Due("off"));
    }

    [Fact]
    public void NeverTheSameTwiceAndNeverAnEventByChance()
    {
        var d = new DuoDirector(new Random(3), () => 0);
        List<ExtrasPlay> plays = [Play("a"), Play("b"), Play("c"), Play("s", "sulk"), Play("f", "fireworks"), Play("n", "night")];
        var seen = new HashSet<string>();
        string? last = null;
        for (int n = 0; n < 300; n++)
        {
            var p = d.Pick(plays, p => p.Id != "c")!;
            Assert.NotEqual(last, p.Id);
            d.Started(p);
            Assert.Equal(p.Id, d.Last);
            seen.Add(last = p.Id);
        }
        Assert.Equal(["a", "b", "n"], seen.Order());
        Assert.Null(d.Pick([Play(last!)], _ => true));
        Assert.Null(d.Pick(plays, _ => false));
    }

    [Fact]
    public void EverySecondOneIsSilent()
    {
        var d = new DuoDirector(new Random(1), () => 0);
        Assert.Equal([true, false, true, false], Enumerable.Range(0, 4).Select(n => d.Started(Play("p" + n))).ToList());
    }

    [Fact]
    public void SideBySideOnceAMinute()
    {
        double now = 5;
        var d = new DuoDirector(new Random(1), () => now);
        Assert.True(d.SideBySide());
        now += 59;
        Assert.False(d.SideBySide());
        now += 2;
        Assert.True(d.SideBySide());
    }

    [Fact]
    public void BeatsRepeatUpToThreeTimesAndCanBeSilent()
    {
        var play = new ExtrasPlay("x", [Say("a")], Again: [Say("b"), Say("c")], Times: 3, After: [Say("d")]);
        var lengths = Enumerable.Range(0, 60).Select(s => DuoDirector.Beats(play, new Random(s), lines: true).Count).Distinct().Order();
        Assert.Equal([4, 6, 8], lengths);
        var quiet = DuoDirector.Beats(play, new Random(1), lines: false, first: Say("hello"));
        Assert.Equal("hello", quiet[0].Say!.En[0]);
        Assert.All(quiet.Skip(1), b => Assert.Null(b.Say));
        Assert.NotNull(play.Beats[0].Say);
    }

    // ------------------------------------------------------------------ commands

    private static readonly ExtrasDecor Decor = new(
        [
            new("undo", ["step back", "lùi bước", "=rewind"]),
            new("calm", ["hush now"]),
            new("play", ["go wild"]),
            new("move", ["carry", "khiêng"]),
            new("look", ["blue", "màu xanh"], ["paint it", "sơn"], "blue"),
            new("surprise", ["roll the dice", "đổ xúc xắc"]),
            new("tidy", ["sweep up", "quét sân"]),
            new("sleep", ["go to bed"]),
            new("go", ["go to", "đi tới"]),
            new("eat", ["=how about lunch"]),
        ],
        new() { ["cup"] = ["cup", "tách"], ["teacup"] = ["tea cup", "tách trà"], ["clock"] = ["clock", "đến"], ["wool"] = ["len"] },
        new() { ["left"] = ["left", "trái"], ["right"] = ["right", "phải"], ["up"] = ["up", "lên"], ["down"] = ["down", "xuống"] },
        new() { ["blue"] = new HouseLook(new() { ["#000000"] = "#0000FF" }, ["lamp"]) },
        [], T("Yes"), T("No"), ["how", "mình đang"]);

    [Theory]
    [InlineData("sweep up please", "tidy", null, null)]
    [InlineData("Quét sân giùm mình", "tidy", null, null)]
    [InlineData("quet san di", "tidy", null, null)]
    [InlineData("STEP BACK!", "undo", null, null)]
    [InlineData("Rewind!", "undo", null, null)]
    [InlineData("lui buoc di", "undo", null, null)]
    [InlineData("roll the dice", "surprise", null, null)]
    [InlineData("go to the clock", "go", "clock", null)]
    [InlineData("đi tới tách trà đi", "go", "teacup", null)]
    [InlineData("carry the cup left", "move", "cup", "left")]
    [InlineData("khiêng tách qua trái", "move", "cup", "left")]
    [InlineData("khieng tach tra sang phai", "move", "teacup", "right")]
    [InlineData("khiêng tách lên", "move", "cup", "up")]
    [InlineData("paint it blue", "look", null, null)]
    [InlineData("sơn màu xanh đi", "look", null, null)]
    public void UnderstandsBothLanguages(string text, string what, string? kind, string? way)
    {
        var got = DuoCommands.Read(Decor, text);
        Assert.NotNull(got);
        Assert.Equal((what, kind, way), (got.Value.What!.Do, got.Value.What.Kind, got.Value.What.Way));
        Assert.Equal(what == "look", got.Value.What.Look != null);
    }

    [Theory]
    [InlineData("hush now, little one", "calm")]
    [InlineData("go wild", "play")]
    [InlineData("please go to bed", "sleep")]
    [InlineData("How about lunch?", "eat")]
    public void CommandsAboutHer(string text, string what)
    {
        var got = DuoCommands.Read(Decor, text)!.Value;
        Assert.Null(got.What);
        Assert.Equal(what, got.Do);
    }

    [Fact]
    public void WithoutAWayHeAsksWhereTo()
    {
        var got = DuoCommands.Read(Decor, "carry the cup")!.Value;
        Assert.Null(got.What);
        Assert.Equal("where", got.Line);
    }

    [Theory]
    [InlineData("how are you today?")]
    [InlineData("the paint in the kitchen is blue")]
    [InlineData("I will carry it to Hanoi next year")]
    [InlineData("I would carry a cup of tea to my grandmother")]
    [InlineData("how do you sweep up")]
    [InlineData("how about lunch tomorrow")]
    [InlineData("go to the shop")]
    [InlineData("I have to go to the shop and buy a new clock")]
    [InlineData("mình đang quét sân")]
    [InlineData("quét sàn")]
    [InlineData("please rewind the film")]
    [InlineData("scarry cup left")]
    [InlineData("")]
    public void AnythingElseIsChat(string text) => Assert.Null(DuoCommands.Read(Decor, text));

    [Fact]
    public void AnOldPackStillLoads()
    {
        var beat = JsonSerializer.Deserialize<ExtrasBeat>("""{"Who":"him","Go":"window","Wait":2}""")!;
        Assert.Equal((null, null, null, null), (beat.Thing, beat.Moves, beat.At, beat.Apply));
    }
}
