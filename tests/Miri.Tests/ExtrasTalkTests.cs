using System.Text.Json;
using Miri.App;
using Miri.Core;

namespace Miri.Tests;

/// <summary>Tips, nudges and peeks, with a made-up pack.</summary>
public class ExtrasTalkTests
{
    private static ExtrasText Text(string s) => new([s + " vi"], [s + " en"]);

    private static readonly List<ExtrasTip> Tips =
    [
        new("rug", 1, 17, 22, [1, 4, 7], Text("t1")),
        new("tv", 2, 5, 11, [2, 5], Text("t2")),
        new("bed", 3, 22, 5, [3, 6], Text("t3")),
    ];
    private static readonly DateTime First = new(2027, 2, 6, 14, 0, 0);   // day 1

    private static ExtrasState State(params int[] heard) => new()
    {
        FirstDay = new(2027, 2, 6), Since = First, Heard = [.. heard.Select(l => new ExtrasHeard(0, l, "x"))],
    };

    private static DateTime On(int day, int hour, int minute = 0) => new DateTime(2027, 2, 5).AddDays(day).AddHours(hour).AddMinutes(minute);
    private static int? Level(ExtrasState s, string kind, DateTime t) => ExtrasRules.Tip(Tips, s, kind, t)?.Level;

    // ------------------------------------------------------------------ tips

    [Fact]
    public void ADayBeginsAtFive()
    {
        var s = State();
        Assert.Equal((1, 1, 2), (ExtrasRules.DayOfSeven(s, On(1, 5)), ExtrasRules.DayOfSeven(s, On(2, 4, 59)), ExtrasRules.DayOfSeven(s, On(2, 5))));
        Assert.Equal((7, 1), (ExtrasRules.DayOfSeven(s, On(7, 12)), ExtrasRules.DayOfSeven(s, On(8, 12))));
        Assert.InRange(ExtrasRules.DayOfSeven(s, On(-400, 12)), 1, 7);   // the clock was set back
    }

    [Fact]
    public void OnlyInItsPlaceAtItsTimeOnItsDay()
    {
        var s = State();
        Assert.Equal(1, Level(s, "rug", On(1, 17)));
        Assert.Null(Level(s, "rug", On(1, 16, 59)));
        Assert.Null(Level(s, "rug", On(1, 22)));
        Assert.Null(Level(s, "rug", On(2, 18)));
        Assert.Null(Level(s, "tv", On(1, 18)));
        Assert.Equal(2, Level(s, "tv", On(2, 5)));
        Assert.True(ExtrasRules.Later(Tips, s, "rug", On(2, 18)));
        Assert.False(ExtrasRules.Later(Tips, s, "rug", On(1, 18)));
        Assert.False(ExtrasRules.Later(Tips, s, "box", On(1, 18)));
        Assert.False(ExtrasRules.Later(Tips, State(1), "rug", On(2, 18)));   // nothing left here
    }

    [Fact]
    public void TheLastPlaceGivesTheFirstOneNotHeard()
    {
        Assert.Equal(1, Level(State(), "bed", On(3, 23)));
        Assert.Equal(1, Level(State(), "bed", On(4, 4, 59)));
        Assert.Null(Level(State(), "bed", On(4, 5)));
        Assert.Equal(2, Level(State(1), "bed", On(3, 23)));
        Assert.Equal(3, Level(State(1, 2), "bed", On(6, 23)));
        Assert.Null(Level(State(1, 2, 3), "bed", On(6, 23)));
        Assert.Null(Level(State(1), "rug", On(4, 18)));
    }

    [Fact]
    public void OneNewOneADay()
    {
        var s = State();
        s.LastTip = new(2027, 2, 6);
        Assert.Null(Level(s, "rug", On(1, 18)));
        Assert.Equal(1, Level(s, "rug", On(4, 18)));
    }

    [Fact]
    public void AfterAWeekAnyTimeWillDo()
    {
        Assert.Null(Level(State(), "tv", On(7, 13)));
        Assert.Equal(2, Level(State(), "tv", On(8, 14)));
        Assert.Null(Level(State(), "box", On(8, 14)));
    }

    [Fact]
    public void ThereIsAlwaysANextOne()
    {
        Assert.Equal("bed", ExtrasRules.Next(Tips, State(1, 2), On(1, 18))!.Kind);
        Assert.Equal("tv", ExtrasRules.Next(Tips, State(1), On(1, 18))!.Kind);
        Assert.Null(ExtrasRules.Next(Tips, State(1, 2, 3), On(1, 18)));
    }

    // ------------------------------------------------------------------ nudges

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void NudgesAreRare(int step)
    {
        var rng = new Random(7);
        var s = State();
        s.Step = step;
        var at = new List<DateTime>();
        for (var t = First; t < First.AddDays(60); t = t.AddMinutes(20))
        {
            if (ExtrasRules.Day(t).DayNumber % 9 == 0) s.LastTip = ExtrasRules.Day(t);
            if (!ExtrasRules.NudgeDue(s, t)) continue;
            Assert.NotEqual(s.LastTip, ExtrasRules.Day(t));
            ExtrasRules.Nudged(s, t, rng);
            at.Add(t);
        }
        Assert.True(at[0] >= First.AddDays(2));
        Assert.InRange(at.Count, 15, 30);
        Assert.All(at.Zip(at.Skip(1)), p => Assert.InRange((p.Second - p.First).TotalDays, 2, 5));   // up to 4, one more over a tip day
    }

    [Fact]
    public void NoNudgeWhenAskedToStopOrNearAPeek()
    {
        var t = First.AddDays(3);
        var s = State();
        Assert.True(ExtrasRules.NudgeDue(s, t));
        s.QuietUntil = t.AddDays(14);
        Assert.False(ExtrasRules.NudgeDue(s, t.AddDays(13)));
        Assert.True(ExtrasRules.NudgeDue(s, t.AddDays(14)));
        s = State();
        s.LastPeek = t.AddMinutes(-59);
        Assert.False(ExtrasRules.NudgeDue(s, t));
        s.LastPeek = null;
        s.PeekAt = t.AddMinutes(59);
        Assert.False(ExtrasRules.NudgeDue(s, t));
        s.PeekAt = t.AddHours(2);
        Assert.True(ExtrasRules.NudgeDue(s, t));
        s.NextNudge = t.AddYears(1);   // the clock was set back
        Assert.True(ExtrasRules.NudgeDue(s, t));
    }

    [Fact]
    public void NeverTheSameLineTwice()
    {
        var rng = new Random(1);
        for (int i = 0, last = -1; i < 200; i++)
        {
            int n = ExtrasRules.Other(3, last, rng);
            Assert.InRange(n, 0, 2);
            Assert.NotEqual(last, n);
            last = n;
        }
        Assert.Equal(0, ExtrasRules.Other(1, 0, rng));
    }

    // ------------------------------------------------------------------ peeks

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void AThousandNights(int seed)
    {
        var rng = new Random(seed);
        var s = State();
        int seen = 0, without = 0;
        for (int d = 1; d <= 1000; d++)
        {
            ExtrasRules.PlanNight(s, On(d, 9), rng);
            var at = s.PeekAt;
            ExtrasRules.PlanNight(s, On(d, 21), rng);
            Assert.Equal(at, s.PeekAt);   // decided once
            if (at is not { } t)
            {
                if (d > 1) Assert.True(++without <= 3);
                continue;
            }
            Assert.NotEqual(1, d);
            Assert.InRange(t, On(d, 19), On(d + 1, 4, 59));
            Assert.False(ExtrasRules.PeekDue(s, t.AddSeconds(-1)));
            Assert.True(ExtrasRules.PeekDue(s, t));
            seen++;
            without = 0;
            s.Blank = 0;
            s.PeekAt = null;
        }
        Assert.InRange(seen, 370, 460);
    }

    [Fact]
    public void ANightWithoutAMomentDoesntCount()
    {
        var s = State();
        s.Blank = 3;
        ExtrasRules.PlanNight(s, On(5, 9), new Random(1));
        Assert.NotNull(s.PeekAt);
        Assert.False(ExtrasRules.PeekDue(s, On(6, 5)));
        ExtrasRules.PlanNight(s, On(6, 9), new Random(1));
        Assert.NotNull(s.PeekAt);   // still owed
        ExtrasRules.PlanNight(s, On(7, 2), new Random(1));
        Assert.InRange(s.PeekAt!.Value, On(6, 19), On(7, 4, 59));
        ExtrasRules.PlanNight(s, On(-300, 23), new Random(1));   // the clock was set back
        Assert.Null(s.PeekAt);
    }

    // ------------------------------------------------------------------ chat

    [Fact]
    public void WholeWordsOnly()
    {
        Assert.Equal(" dung nhac nua ", ExtrasRules.Words("Đừng  nhắc nữa!!"));
        Assert.True(ExtrasRules.Has(ExtrasRules.Words("What's in the box?"), ["the box"]));
        Assert.False(ExtrasRules.Has(ExtrasRules.Words("the boxes"), ["the box"]));
    }

    // ------------------------------------------------------------------ all together

    private sealed class Sim
    {
        public DateTime Now = On(1, 18);
        public double Seconds;
        public ExtrasState State = new();
        public Extras E;
        public readonly List<string> Log = [];

        public Sim()
        {
            var view = new HouseView("window", ["e"], ["a", "b"], 1, 150);
            byte[] first = JsonSerializer.SerializeToUtf8Bytes(new ExtrasLayer(
            [
                new(new(Seat: new("lixi", 0, 0, "Sit")), Rule: new("lamp"), Tips: Tips, Nudge: new([Text("n1"), Text("n2")], ["lixi"], "window"), Peek: new([view], [Text("after")])),
            ],
            new(["the letters"], ["write"], [Text("a1"), Text("a2")], ["stop it"], Text("stopped")),
            new(new() { ["rug"] = Text("where"), ["tv"] = Text("where"), ["bed"] = Text("where") }, new() { [17] = Text("when"), [5] = Text("when"), [22] = Text("when") })));
            byte[] second = JsonSerializer.SerializeToUtf8Bytes(new ExtrasLayer([new(new(), Paper: Text("paper"))]));
            E = new Extras(ExtrasPack.Read(ExtrasPack.Write([([""], first), (["red"], second)], 1000))!, State, () => { }, () => Now, () => Seconds, new Random(3));
            E.Said += t => Log.Add(string.Join("+", t.En.Select(x => x.Replace(" en", ""))));
            E.Sign += () => Log.Add("sign");
            E.Goes += k => Log.Add("go " + k);
            E.Looks += () => Log.Add("look");
        }

        public void Run(double seconds, ExtrasMoment? m = null)
        {
            for (int i = 0; i < seconds; i++)
            {
                Seconds++;
                Now = Now.AddSeconds(1);
                E.Talk(m ?? new ExtrasMoment(1000, true));
            }
        }
    }

    [Fact]
    public async Task SheTellsItOnceAndAgainWhenStroked()
    {
        var s = new Sim();
        await s.E.SetActive(true);
        s.E.OnArrived("rug");
        s.Run(9);
        Assert.Empty(s.Log);
        s.Run(5, new ExtrasMoment(1000, false));   // chatting
        Assert.Empty(s.Log);
        s.Run(30);
        Assert.Contains(Assert.Single(s.Log), new[] { "t1+where", "t1+when" });
        s.E.OnPetted();
        s.E.OnPetted();
        Assert.Equal("t1", s.Log[^1]);
        Assert.Equal(2, s.Log.Count);
        s.E.OnLeft();
        s.E.OnPetted();
        s.E.OnArrived("tv");
        s.Run(30);
        Assert.Equal("sign", s.Log[^1]);           // here, but not now: one sign on each visit
        Assert.Equal(3, s.Log.Count);
        await s.E.OnTry("lamp", "red");
        Assert.Equal("t1 en", s.E.Backs[0][0].En[0]);
    }

    [Fact]
    public async Task ItLooksInAndHides()
    {
        var s = new Sim();
        await s.E.SetActive(true);
        s.Now = On(2, 20);
        s.State.Blank = 3;
        s.State.Night = null;
        s.Run(1);
        s.Now = s.State.PeekAt!.Value;
        s.Run(20);                                  // covered
        Assert.Null(s.E.Scene!.View);
        var free = new ExtrasMoment(1000, false, ViewFree: true, Near: true);
        s.Run(1, free);
        Assert.Equal((150, true), (s.E.Scene!.View!.Shy, s.E.Scene.View.StaySeconds >= 3));
        s.E.Shoo(seen: false);                      // the mouse was there already
        Assert.Null(s.E.Scene!.View);
        s.Run(30, free);
        Assert.Null(s.E.Scene!.View);
        s.Run(32, free);                            // a minute later it tries again
        Assert.NotNull(s.E.Scene!.View);
        s.Run(10, free);
        Assert.Null(s.E.Scene!.View);
        s.Run(3600, free);
        Assert.Null(s.E.Scene!.View);               // once a night
        Assert.Equal(0, s.State.Blank);
        Assert.DoesNotContain("look", s.Log);       // she was busy
        s.Now = s.Now.AddDays(3);
        s.State.Night = null;
        s.State.Blank = 3;
        s.Run(1);
        s.Now = s.State.PeekAt!.Value;
        s.Run(1, free with { CanGo = true });
        Assert.DoesNotContain("look", s.Log);       // first see whether it really starts
        s.Run(1, free with { CanGo = true });
        Assert.Contains("look", s.Log);
    }

    [Fact]
    public async Task NudgesOnlyInACalmMomentAndNeverATipFromOne()
    {
        var s = new Sim();
        await s.E.SetActive(true);
        s.Run(1);
        s.State.Night = ExtrasRules.Day(On(5, 12));
        s.Now = On(5, 12);
        s.Run(30, new ExtrasMoment(5000, true, CanGo: true));   // typing
        s.Run(30, new ExtrasMoment(40_000, false, CanGo: true));
        s.E.NoNudges = true;
        s.Run(30, new ExtrasMoment(40_000, true, CanGo: true));
        Assert.Empty(s.Log);
        s.E.NoNudges = false;
        for (int i = 0; i < 12; i++)
        {
            s.Now = s.Now.AddDays(4).Date.AddHours(12);
            s.State.Night = ExtrasRules.Day(s.Now);
            s.Run(5, new ExtrasMoment(40_000, true, CanGo: true));
            if (!s.Log[^1].StartsWith("go")) continue;
            s.E.OnArrived(s.Log[^1][3..]);
            s.Run(20);                              // stuck for a week by now: would be a tip
            s.E.OnLeft();
        }
        Assert.Equal(12, s.Log.Count);
        Assert.Contains("go lixi", s.Log);
        Assert.Contains("n1", s.Log);
        Assert.DoesNotContain(s.Log, l => l.StartsWith('t'));
    }

    [Fact]
    public async Task FixedAnswers()
    {
        var s = new Sim();
        Assert.Null(s.E.Answer("where are the letters?"));   // not in this room
        await s.E.SetActive(true);
        Assert.StartsWith("a", s.E.Answer("Where are THE LETTERS?")!.En[0]);
        Assert.Null(s.E.Answer("write the letters of the alphabet"));
        Assert.Null(s.E.Answer("hello"));
        Assert.Equal("stopped en", s.E.Answer("please stop it!")!.En[0]);
        Assert.Equal(s.Now.AddDays(14), s.State.QuietUntil);
        await s.E.OnTry("lamp", "red");
        Assert.Null(s.E.Answer("the letters"));              // the last part: nothing to hide
    }
}
