using System.IO.Pipes;
using Miri.App;
using Miri.Core;
using Miri.Hands;

namespace Miri.Tests;

/// <summary>When she goes to which furniture (docs/house/PLAN.md, section 4, HouseLife), without a real pet or house.</summary>
public class HouseMindTests
{
    private static HouseSpot Spot(string id, string kind, double x = 100, double seconds = 10, bool visible = true, bool chase = false) =>
        new(id, id.Split(':')[0], kind, x, 1000, null, kind == "bed" ? "Sleep" : "Sit", null, seconds, 0, visible, chase);

    private static readonly HouseSpot Bed = Spot("bed1", "bed", 100, 40), Box = Spot("box1", "box", 300), Shelf = Spot("shelf1", "shelf", 500);

    /// <summary>A pet that arrives 2 s after she sets off and leaves when her time is up.</summary>
    private sealed class Sim
    {
        public double Now;
        public uint Idle = 5000;
        public bool Busy, Ready = true;      // Busy: chat open. Ready = false: she can't set off (in the air, in your hand)
        public readonly List<string> Log = [];
        public readonly HouseMind Mind;
        public HouseSpot? Going, At;
        private double _t;

        public Sim(params HouseSpot[] spots)
        {
            Mind = new HouseMind(Visit, End, (dx, dy) => Log.Add($"carry {dx},{dy}"), () => Now, new Random(5));
            Mind.OnSpots([.. spots]);
        }

        private bool Visit(HouseSpot s)
        {
            if (!Ready) return false;
            Leave();
            Going = s;
            _t = Now + 2;
            Log.Add("go " + s.Id);
            return true;
        }

        private void End(bool gone)
        {
            Log.Add(gone ? "gone" : "end");
            Going = null;
            Leave();
        }

        private void Leave()
        {
            if (At is not { } a) return;
            At = null;
            Log.Add("left " + a.Id);
            Mind.OnLeft(a.Id);
        }

        public void PickUp() { Going = null; Leave(); }

        public void Drop(HouseSpot s) { At = s; _t = Now + s.Seconds; Mind.OnArrived(s.Id); }

        public Sim Run(double seconds, bool idling = false)
        {
            for (double end = Now + seconds; Now < end; Now++)
            {
                if (idling) Idle += 1000;
                if (Going is { } g && Busy) Going = null;                      // a chat stops her on the way
                else if (Going is { } h && Now >= _t) { Going = null; Log.Add("at " + h.Id); Drop(h); }
                else if (At != null && Now >= _t && !Busy) Leave();
                bool calm = !Busy;
                Mind.Tick(new PetNow((Going ?? At)?.Id, calm && Going == null && At == null, calm, calm, Idle));
            }
            return this;
        }

        public Sim Until(string line, double limit = 200)
        {
            double end = Now + limit;
            while (Log.LastOrDefault() != line) { Assert.True(Now < end, $"no '{line}' in: {string.Join(", ", Log)}"); Run(1); }
            return this;
        }

        public string[] Went => [.. Log.Where(l => l.StartsWith("go ")).Select(l => l[3..])];
    }

    // ------------------------------------------------------------------ on her own

    [Fact]
    public void VisitsByHerselfEvery25To70Seconds()
    {
        var gaps = new List<double>();
        var s = new Sim(Box, Shelf);
        double from = 0;
        for (int n = 1; n <= 60; n++)
        {
            while (s.Went.Length < n) s.Run(1);
            gaps.Add(s.Now - from);
            while (!s.Log[^1].StartsWith("left")) s.Run(1);
            from = s.Now;
        }
        Assert.InRange(gaps.Min(), 24, 32);
        Assert.InRange(gaps.Max(), 62, 73);
    }

    [Fact]
    public void NeverTheSameSpotTwiceInARowAndOnlyVisibleOnes()
    {
        var s = new Sim(Box, Shelf, Spot("tree1:top", "tree"), Spot("tv1", "tv", visible: false)).Run(6000);
        Assert.True(s.Went.Length > 60);
        Assert.DoesNotContain("tv1", s.Went);
        Assert.Equal(3, s.Went.Distinct().Count());
        for (int i = 1; i < s.Went.Length; i++) Assert.NotEqual(s.Went[i - 1], s.Went[i]);
    }

    [Fact]
    public void TheOnlyFurnitureIsVisitedAgain() => Assert.True(new Sim(Box).Run(400).Went.Length > 2);

    [Fact]
    public void StaysWhereSheIsWhileBusyOrWithNothingToVisit()
    {
        Assert.Empty(new Sim(Box) { Busy = true }.Run(500).Log);
        Assert.Empty(new Sim().Run(500).Log);
        Assert.Empty(new Sim(Spot("tv1", "tv", visible: false)).Run(500).Log);
    }

    [Fact]
    public void AChatOnTheWayCancelsItAndSheTriesAgainLater()
    {
        var s = new Sim(Box).Until("go box1");
        s.Busy = true;
        s.Run(100);
        Assert.Single(s.Went);
        s.Busy = false;
        s.Run(80);
        Assert.Contains("at box1", s.Log);
    }

    // ------------------------------------------------------------------ bed

    [Fact]
    public void GoesToBedAfter90SecondsAndStaysUntilYouAreBack()
    {
        var s = new Sim(Bed, Box) { Idle = 60_000 };
        s.Run(25, idling: true);
        Assert.Empty(s.Went);
        s.Run(10, idling: true);
        Assert.Equal(["go bed1", "at bed1"], s.Log);
        s.Run(3000, idling: true);
        Assert.Equal(["go bed1", "at bed1"], s.Log);
        s.Idle = 700;
        s.Run(1);
        Assert.Equal(["go bed1", "at bed1", "end", "left bed1"], s.Log);
    }

    [Fact]
    public void BackBeforeSheGetsThere()
    {
        var s = new Sim(Bed) { Idle = 95_000 }.Run(1);
        Assert.NotNull(s.Going);
        s.Idle = 0;
        s.Run(1);
        Assert.Equal(["go bed1", "end"], s.Log);
    }

    [Fact]
    public void LeavesOtherFurnitureForTheBed()
    {
        var s = new Sim(Spot("shelf1", "shelf", seconds: 60)).Until("at shelf1");
        s.Mind.OnSpots([Spot("shelf1", "shelf", seconds: 60), Bed]);
        s.Idle = 91_000;
        s.Run(5, idling: true);
        Assert.Equal(["go shelf1", "at shelf1", "left shelf1", "go bed1", "at bed1"], s.Log);
    }

    [Fact]
    public void ADaytimeNapEndsAfterItsTimeButTurnsIntoANightWhenYouLeave()
    {
        var s = new Sim(Bed).Until("at bed1");
        s.Run(30);
        Assert.NotNull(s.At);
        s.Run(15);
        Assert.Null(s.At);

        s = new Sim(Bed).Until("at bed1");
        s.Idle = 80_000;
        s.Run(500, idling: true);
        Assert.Equal(["go bed1", "at bed1"], s.Log);
    }

    [Fact]
    public void NoVisibleBedMeansNoTripAtNight()
    {
        var s = new Sim(Box, Bed with { Visible = false }) { Idle = 95_000 }.Run(300, idling: true);
        Assert.Empty(s.Log);
    }

    [Fact]
    public void DroppedOnTheBedSheSleepsThere()
    {
        var s = new Sim(Bed, Box);
        const int size = 96;   // physical pixels; her paws' middle is X + 48
        Assert.Null(s.Mind.DroppedOn(100 + 48 + 90, 1000, size));
        Assert.Null(s.Mind.DroppedOn(100 + 48, 700, size));
        Assert.Null(s.Mind.DroppedOn(300 + 48, 1000, size));   // the box: only the bed is asked for
        var spot = s.Mind.DroppedOn(100 + 48 + 40, 980, size);
        Assert.Equal("bed1", spot?.Id);
        s.Drop(spot!);
        s.Run(30);
        Assert.NotNull(s.At);
        s.Run(15);
        Assert.Equal(["end", "left bed1"], s.Log);
    }

    // ------------------------------------------------------------------ a seat

    private static readonly HouseSpot Seat = Spot("seat", "seat", 700), Bowl = Spot("bowl1", "bowl", 900), Tv = Spot("tv1", "tv", 1100);

    [Fact]
    public void SheKeepsToHerSeatUntilItsGone()
    {
        var s = new Sim(Bed, Box);
        s.Mind.Lead = "bowl";
        s.Mind.OnSpots([Bed, Box, Bowl, Seat]);
        s.Run(300);
        Assert.Equal(["go seat", "at seat"], s.Log);
        s.PickUp();
        s.Run(5);
        Assert.Equal(["go seat", "at seat", "left seat", "go seat", "at seat"], s.Log);
        s.Log.Clear();
        s.Mind.OnCall("box1");
        s.Run(5);
        Assert.Empty(s.Log);
        s.Mind.OnCall("bowl1");
        s.Run(4);
        Assert.Equal(["left seat", "go bowl1", "at bowl1"], s.Log);
        s.Run(30);
        Assert.Equal("seat", s.At?.Id);     // and back
        s.Mind.OnSpots([Bed, Box, Bowl]);
        Assert.Null(s.At);
    }

    [Fact]
    public void ACoveredSeatHoldsUpNothing()
    {
        var s = new Sim(Box, Seat with { Visible = false }).Run(200);
        Assert.Contains("at box1", s.Log);
        Assert.DoesNotContain("go seat", s.Log);
    }

    [Fact]
    public void PutDownBesideFurnitureSheGoesToIt()
    {
        var s = new Sim(Bed, Tv);
        Assert.Null(s.Mind.DroppedOn(1100 + 48, 1000, 96));
        s.Run(3);
        Assert.Empty(s.Log);
        s.Mind.Beside = ["tv"];
        Assert.Null(s.Mind.DroppedOn(1100 - 60, 850, 96));
        s.Run(4);
        Assert.Equal(["go tv1", "at tv1"], s.Log);
    }

    [Fact]
    public void SheMayBePutDownElsewhereEvenWhenSheHasASeat()
    {
        var s = new Sim(Bed, Tv, new HouseSpot("seat", "box1", "seat", 300, 1000, null, "Sit", null, 60, 0, true, false));
        s.Mind.Lead = "bowl";
        s.Mind.Beside = ["tv"];
        s.Run(4);
        Assert.Equal("at seat", s.Log[^1]);
        s.Mind.OnCall("tv1");
        s.Run(3);
        Assert.Equal("at seat", s.Log[^1]);        // a click doesn't move her
        Assert.Null(s.Mind.DroppedOn(1100 + 48, 1000, 96));
        s.Run(10);
        Assert.Equal("at tv1", s.Log[^1]);         // and she stays there for a while
    }

    // ------------------------------------------------------------------ called

    [Fact]
    public void ComesAtOnceWhenCalledByPropOrSpot()
    {
        var s = new Sim(Box, Spot("tree1:mid", "tree"), Spot("tree1:top", "tree")).Run(2);
        s.Mind.OnCall("tree1");
        s.Run(1);
        Assert.StartsWith("go tree1:", Assert.Single(s.Log));
        s.Run(4);
        s.Mind.OnCall("box1");
        s.Run(1);
        Assert.Equal("go box1", s.Log[^1]);
    }

    [Fact]
    public void ACallWaitsAFewSecondsThenIsForgotten()
    {
        var s = new Sim(Box) { Ready = false };
        s.Mind.OnCall("box1");
        s.Run(5);
        s.Ready = true;
        s.Run(1);
        Assert.Equal("go box1", Assert.Single(s.Log));

        s = new Sim(Box) { Busy = true };
        s.Mind.OnCall("box1");
        s.Run(15);
        s.Busy = false;
        s.Run(5);
        Assert.Empty(s.Log);
    }

    [Fact]
    public void CallsForWhereSheIsOrForNothingDoNothing()
    {
        var s = new Sim(Box).Until("at box1");
        int before = s.Log.Count;
        s.Mind.OnCall("box1");
        s.Run(3);
        s.Mind.OnCall("nope");
        s.Mind.OnCall(null);
        s.Run(3);
        Assert.Equal(before, s.Log.Count);
    }

    // ------------------------------------------------------------------ the house changes under her

    [Fact]
    public void RidesAlongWhenTheFurnitureMoves()
    {
        var s = new Sim(Shelf).Until("at shelf1");
        s.Mind.OnSpots([Shelf with { X = 530, Feet = 960 }]);
        s.Mind.OnSpots([Shelf with { X = 530, Feet = 960 }]);
        Assert.Equal(1, s.Log.Count(l => l.StartsWith("carry")));
        Assert.Contains("carry 30,-40", s.Log);
    }

    [Fact]
    public void DropsWhenItIsRemovedOrCovered()
    {
        foreach (var next in new HouseSpot[][] { [], [Shelf with { Visible = false }] })
        {
            var s = new Sim(Shelf).Until("at shelf1");
            s.Mind.OnSpots([.. next]);
            Assert.Equal(["gone", "left shelf1"], s.Log.TakeLast(2));
        }
    }

    [Fact]
    public void AnEmptiedBowlDoesNotInterruptHerMeal()
    {
        var bowl = Spot("bowl1", "bowl");
        var s = new Sim(bowl).Until("at bowl1");
        s.Mind.OnSpots([bowl with { Visible = false }]);
        s.Run(3);
        Assert.Equal("at bowl1", s.Log[^1]);
    }

    [Fact]
    public void TheHouseClosingInTheMiddleOfAVisitLeavesANormalCat()
    {
        foreach (var when in new[] { "go box1", "at box1" })
        {
            var s = new Sim(Box).Until(when);
            s.Mind.OnCall("box1");
            s.Mind.OnClosed();
            Assert.Contains("gone", s.Log);
            Assert.True(s.Going == null && s.At == null);
            int n = s.Log.Count;
            s.Idle = 80_000;
            s.Run(400, idling: true);
            Assert.Equal(n, s.Log.Count);
        }
    }

    // ------------------------------------------------------------------ yarn

    [Fact]
    public void ChasesTheYarnThreeOrFourTimesThenStops()
    {
        double x = 100;
        var s = new Sim(Spot("yarn1", "yarn", x, seconds: 1, chase: true)).Until("at yarn1");
        for (int i = 0; i < 8; i++)
        {
            x += 200;
            s.Mind.OnSpots([Spot("yarn1", "yarn", x, seconds: 1, chase: true)]);   // it rolled away
            s.Run(6);
        }
        Assert.InRange(s.Went.Length, 4, 5);   // the first nudge + 3 or 4 chases
        Assert.DoesNotContain(s.Log, l => l.StartsWith("carry"));   // she doesn't glide along with it
    }

    [Fact]
    public void YarnThatDidNotMoveIsNotChased()
    {
        var s = new Sim(Spot("yarn1", "yarn", seconds: 1, chase: true)).Until("at yarn1");
        s.Run(12);
        Assert.Single(s.Went);
    }

    [Fact]
    public void BrokenSpotsAreSkipped()
    {
        var s = new Sim();
        s.Mind.OnSpots([null!, Box with { Id = null! }, Box with { Prop = null! }, Box with { Kind = null! }, Shelf]);
        Assert.All(s.Run(300).Went, id => Assert.Equal("shelf1", id));
        s.Mind.OnSpots(null);
    }

    [Fact]
    public void TeasingSkipsTheHouseApp()
    {
        Assert.True(Tease.IsHouse("Miri.Home"));
        Assert.True(Tease.IsHouse("miri.home"));
        Assert.False(Tease.IsHouse("notepad"));
    }

    [Fact]
    public void TheHouseIsOffByDefault() => Assert.False(new MiriSettings().House);
}

/// <summary>Miri's end of the pipe against a real one.</summary>
public class HouseClientTests
{
    private readonly string _name = "Miri.Test." + Guid.NewGuid().ToString("N");
    private readonly System.Collections.Concurrent.BlockingCollection<string> _seen = [];

    private NamedPipeServerStream Server() => new(_name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

    private HouseClient Client() => new(_name, m => _seen.Add(m.Type + " " + m.Id), on => _seen.Add(on ? "on" : "off"), retryMs: 100);

    private string Next() => _seen.TryTake(out var s, 5000) ? s : "nothing";

    private static async Task<string?> Line(StreamReader r) => await r.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5));

    [Fact]
    public async Task TalksBothWaysSkipsRubbishAndComesBackAfterAHouseCrash()
    {
        var c = Client();
        c.Start();                     // no house yet
        await Task.Delay(300);
        for (int round = 0; round < 2; round++)
        {
            await using var pipe = Server();
            await pipe.WaitForConnectionAsync().WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal("on", Next());
            await pipe.WriteAsync("rubbish\n{\"Type\":\"call\",\"Id\":\"bed1\"}\n"u8.ToArray());
            Assert.Equal("call bed1", Next());
            c.Send(new HouseMessage(HouseProtocol.Use, Id: "bed1"));
            c.Send(new HouseMessage(HouseProtocol.Leave, Id: "bed1"));
            var r = new StreamReader(pipe);
            Assert.Contains("\"use\"", await Line(r));
            Assert.Contains("\"leave\"", await Line(r));
            pipe.Dispose();
            Assert.Equal("off", Next());
        }
        c.Stop();
    }

    [Fact]
    public async Task QuitArrivesBeforeTheLineCloses()
    {
        var c = Client();
        c.Start();
        await using var pipe = Server();
        await pipe.WaitForConnectionAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("on", Next());
        c.Stop(new HouseMessage(HouseProtocol.Quit));
        await Task.Delay(200);
        var r = new StreamReader(pipe);
        Assert.Contains("\"quit\"", await Line(r));
        Assert.Null(await Line(r));
    }

    [Fact]
    public async Task StoppedWithoutAHouseItNeverConnectsAgain()
    {
        var c = Client();
        c.Start();
        c.Stop();
        await using var pipe = Server();
        await Assert.ThrowsAsync<TimeoutException>(() => pipe.WaitForConnectionAsync().WaitAsync(TimeSpan.FromMilliseconds(600)));
        Assert.Equal("nothing", _seen.TryTake(out var s) ? s : "nothing");
    }

    [Fact]
    public async Task AHouseThatIsStillOpeningGetsTheQuit()
    {
        var c = Client();
        c.Start();
        c.Stop(new HouseMessage(HouseProtocol.Quit));
        await Task.Delay(300);
        await using var pipe = Server();
        await pipe.WaitForConnectionAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Contains("\"quit\"", await Line(new StreamReader(pipe)));
        Assert.Equal("nothing", _seen.TryTake(out var s) ? s : "nothing");
    }

    [Fact]
    public async Task AQuitThatWasTakenBackIsNotSent()
    {
        var c = Client();
        c.Start();
        c.Stop(new HouseMessage(HouseProtocol.Quit));
        c.TakeBack();
        await Task.Delay(300);
        await using var pipe = Server();
        await Assert.ThrowsAsync<TimeoutException>(() => pipe.WaitForConnectionAsync().WaitAsync(TimeSpan.FromMilliseconds(600)));
    }
}
