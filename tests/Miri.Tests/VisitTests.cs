using System.Windows;
using Miri.Core;
using Miri.Pet;

namespace Miri.Tests;

/// <summary>Miri using furniture (docs/house/PLAN.md, section 4). Everything in DIPs on a 1536x824 work area.</summary>
public class VisitTests
{
    private const double Dt = 1 / 32.0, S = 76.8, Px = S / 32;   // scale 3 at 125 %
    private static readonly Rect Work = new(0, 0, 1536, 824);
    private static readonly Floor Ground = new(IntPtr.Zero, 824, 0, 1536);

    private static readonly Visit Tv = new("tv", 900, 824, null, PetAnimation.Think, null, 3, 0);
    private static readonly Visit Shelf = new("shelf", 900, 400, null, PetAnimation.Sit, null, 3, 0);
    private static readonly Visit Rug = new("rug", 900, 824 - 2 * Px, null, PetAnimation.Purr, null, 3, 0);
    private static readonly Visit Bed = new("bed", 900, 824 - 5 * Px, 824 - 9 * Px, PetAnimation.Sleep, null, 3, 0);

    private sealed class Sim
    {
        public readonly PetBehaviour B = new() { Size = S, X = 500, FeetY = 824 };
        public readonly List<string> Log = [];
        public List<Floor> Floors = [Ground];
        public PetAnimation Anim;
        public bool Mirrored;

        public Sim()
        {
            B.Arrived += id => Log.Add("+" + id);
            B.Left += id => Log.Add("-" + id);
            B.ReachedTarget += () => Log.Add("reached");
            Run(1);
            Assert.Equal(PetState.Sitting, B.State);
        }

        public void Tick(uint idle = 5000) => (Anim, Mirrored) = B.Tick(Dt, Floors, Work, idle, new Point(-999, -999));
        public void Run(double seconds) { for (double t = 0; t < seconds; t += Dt) Tick(); }

        public void Until(Func<bool> done, double limit = 20)
        {
            for (double t = 0; t < limit; t += Dt) { if (done()) return; Tick(); }
            Assert.Fail($"never happened; state {B.State}, x {B.X:0}, feet {B.FeetY:0}, log {string.Join(' ', Log)}");
        }

        public Sim Go(Visit v) { Assert.True(B.Visit(v, Work)); return this; }
        public Sim GoAndStay(Visit v) { Go(v); Until(() => Log.Contains("+" + v.Id)); Run(0.2); return this; }
    }

    // ------------------------------------------------------------------ going there and leaving

    [Fact]
    public void WalksToASpotAtHerHeightAndHoldsThePose()
    {
        var s = new Sim().Go(Tv);
        s.Until(() => { Assert.NotEqual(PetState.Jumping, s.B.State); return s.Log.Count > 0; });
        s.Tick();
        Assert.Equal((900, 824, PetAnimation.Think, false), (s.B.X, s.B.FeetY, s.Anim, s.Mirrored));
        s.Run(2.5);
        Assert.Equal(PetAnimation.Think, s.Anim);
        s.Run(1);
        Assert.Equal(["+tv", "-tv"], s.Log);      // and never "reached": Mischief and PointAt wait on that one
        Assert.Equal(PetState.Sitting, s.B.State);
        Assert.Null(s.B.Visiting);
    }

    [Fact]
    public void ComesFromTheRightWithoutFacingAway()
    {
        var s = new Sim();
        s.B.X = 1300;
        s.GoAndStay(Tv);
        Assert.Equal((900.0, false), (s.B.X, s.Mirrored));
    }

    [Fact]
    public void StepsOntoTheRugWithoutAJump()
    {
        var s = new Sim().Go(Rug);
        s.Until(() => { Assert.NotEqual(PetState.Jumping, s.B.State); return s.Log.Count > 0; });
        Assert.Equal(Rug.FeetY, s.B.FeetY);
    }

    [Fact]
    public void JumpsUpToTheShelfFromCloseByAndDropsBackDown()
    {
        var s = new Sim().Go(Shelf);
        s.Until(() => s.B.State == PetState.Jumping);
        Assert.InRange(Math.Abs(s.B.X - 900), 0, S * 1.3);
        Assert.Equal(824, s.B.FeetY);
        s.Until(() => s.Log.Count > 0);
        Assert.Equal((900, 400), (s.B.X, s.B.FeetY));
        Assert.Null(s.B.ClipY);
        s.Until(() => s.B.State == PetState.Sitting && s.B.FeetY == 824);
        Assert.Equal(["+shelf", "-shelf"], s.Log);
    }

    [Theory]
    [InlineData(900)]
    [InlineData(10)]      // no room on the left
    [InlineData(1450)]    // no room on the right
    public void IsHiddenBehindTheBedsRimOnlyFromTheTopOfTheJumpInToTheTopOfTheJumpOut(double x)
    {
        var bed = Bed with { X = x };
        var s = new Sim().Go(bed);
        double last = s.B.FeetY;
        s.Until(() =>
        {
            if (s.B.FeetY < last) Assert.Null(s.B.ClipY);                                             // going up, in front of the bed
            if (s.B.FeetY > last && s.B.FeetY > bed.ClipY) Assert.Equal(bed.ClipY, s.B.ClipY);        // coming down, behind the rim
            last = s.B.FeetY;
            return s.Log.Count > 0;
        });
        s.Run(0.3);
        Assert.Equal((bed.FeetY, bed.ClipY, PetAnimation.Sleep), (s.B.FeetY, s.B.ClipY, s.Anim));

        s.Until(() => s.Log.Contains("-bed"));
        Assert.Equal(bed.ClipY, s.B.ClipY);
        s.Until(() => s.B.FeetY < bed.ClipY - 10);
        s.Until(() => s.B.ClipY == null);
        Assert.True(s.B.FeetY < bed.ClipY, "still behind the rim when the clip went away");
        s.Until(() => s.B.State == PetState.Sitting);
        Assert.Equal(824, s.B.FeetY);
        Assert.True(Math.Abs(s.B.X - x) >= S * 1.2, $"landed at {s.B.X}, still in the bed at {x}");
        Assert.InRange(s.B.X, 0, 1536 - S);
    }

    [Fact]
    public void EatsThenLooksHappy()
    {
        var s = new Sim().GoAndStay(new Visit("bowl", 700, 824, null, PetAnimation.Eat, PetAnimation.Happy, 4.5, 2));
        Assert.Equal(PetAnimation.Eat, s.Anim);
        s.Run(4.5);
        Assert.Equal(PetAnimation.Happy, s.Anim);
        s.Run(1.5);
        Assert.Equal(PetAnimation.Happy, s.Anim);
        s.Run(0.7);
        Assert.Equal(["+bowl", "-bowl"], s.Log);
    }

    [Fact]
    public void ComesDownFromAWindowFirstInsteadOfFlyingAcrossTheScreen()
    {
        var s = new Sim();
        s.Floors = [new Floor(new IntPtr(7), 300, 50, 400), Ground];
        s.B.BeginDrag(); s.B.X = 200; s.B.FeetY = 290; s.B.EndDrag();
        s.Until(() => s.B.State == PetState.Sitting);
        Assert.Equal(300, s.B.FeetY);
        s.Go(Bed with { X = 1200 });
        double widest = 0, from = double.NaN;
        s.Until(() =>
        {
            if (s.B.State is PetState.Jumping or PetState.Falling) { if (double.IsNaN(from)) from = s.B.X; widest = Math.Max(widest, Math.Abs(s.B.X - from)); }
            else from = double.NaN;
            return s.Log.Count > 0;
        });
        Assert.True(widest < S * 4, $"one jump was {widest:0} wide");
        Assert.Equal(1200, s.B.X);
    }

    [Fact]
    public void AWindowThatDisappearsOnTheWayDoesNotStopHer()
    {
        var s = new Sim();
        s.Floors = [new Floor(new IntPtr(7), 300, 50, 1000), Ground];
        s.B.BeginDrag(); s.B.X = 200; s.B.FeetY = 290; s.B.EndDrag();
        s.Until(() => s.B.State == PetState.Sitting);
        s.Go(Tv);
        s.Run(0.5);
        s.Floors = [Ground];
        s.Until(() => s.Log.Contains("+tv"));
    }

    [Fact]
    public void GoesFromTheBedToAnotherSpot()
    {
        var s = new Sim().GoAndStay(Bed);
        s.Go(Shelf with { X = 300 });
        s.Until(() => s.Log.Contains("+shelf"));
        Assert.Equal(["+bed", "-bed", "+shelf"], s.Log);
        Assert.Null(s.B.ClipY);
    }

    [Fact]
    public void WakesUpToGo()
    {
        var s = new Sim();
        s.Tick(idle: 200_000);
        Assert.Equal(PetState.Sleeping, s.B.State);
        s.Go(Tv);
        s.Until(() => s.Log.Count > 0);
    }

    // ------------------------------------------------------------------ the brain, teasing and you always win

    public static TheoryData<string, string> Interruptions()
    {
        var d = new TheoryData<string, string>();
        foreach (var how in new[] { "drag", "reach", "walk", "jump" })
            foreach (var when in new[] { "on the way", "crouching", "going up", "coming down", "there", "leaving" })
                d.Add(how, when);
        return d;
    }

    [Theory, MemberData(nameof(Interruptions))]
    public void AnyOtherCommandCancelsTheVisit(string how, string when)
    {
        var s = new Sim().Go(Bed);
        double last = 0;
        bool Moving(int dir) { bool r = s.B.State == PetState.Jumping && last != 0 && Math.Sign(s.B.FeetY - last) == dir; last = s.B.FeetY; return r; }
        switch (when)
        {
            case "on the way": s.Run(0.5); Assert.Equal(PetState.WalkingTo, s.B.State); break;
            case "crouching": s.Until(() => s.B.State == PetState.Jumping); break;
            case "going up": s.Until(() => Moving(-1)); break;
            case "coming down": s.Until(() => Moving(1)); break;
            case "there": s.Until(() => s.Log.Count > 0); break;
            case "leaving": s.Until(() => s.Log.Contains("-bed")); s.Until(() => Moving(-1)); break;
        }

        var button = new Rect(300, 500, 60, 24);
        switch (how)
        {
            case "drag": s.B.BeginDrag(); break;
            case "reach": s.B.ReachFor(button, Work); break;
            case "walk": s.B.SetMood(PetMood.Pointing); s.B.WalkTo(new Point(300, 800)); break;
            case "jump": s.B.JumpLeftOf(button, Work); break;
        }
        Assert.Null(s.B.Visiting);
        Assert.Equal(when is "there" or "leaving", s.Log.Contains("-bed"));   // Home hears "leave" only after "use"
        if (how == "drag")
        {
            Assert.Null(s.B.ClipY);
            Assert.Equal(PetState.Dragged, s.B.State);
            s.B.EndDrag();
            s.Until(() => s.B.State == PetState.Sitting);
        }
        else if (how == "walk")
        {
            s.Until(() => s.B.State == PetState.Pointing && s.Anim == PetAnimation.Point);
            Assert.InRange(s.B.CenterX, 300, 300 + S);
        }
        else
        {
            s.Until(() => s.Log.Contains("reached"));
            Assert.Equal(500, s.B.FeetY);
        }
        Assert.Null(s.B.ClipY);
        s.B.SetMood(PetMood.Idle);
        s.Run(8);
        Assert.Equal(when is "there" or "leaving" ? 1 : 0, s.Log.Count(l => l == "+bed"));   // she doesn't go back by herself
    }

    [Fact]
    public void PettingAndMoodsShowInsteadOfThePoseAndDoNotEndTheVisit()
    {
        var s = new Sim().GoAndStay(Shelf with { Seconds = 6 });
        s.B.Pet();
        s.Tick();
        Assert.Equal(PetAnimation.Purr, s.Anim);
        s.Run(3.1);
        Assert.Equal(PetAnimation.Sit, s.Anim);
        s.B.SetMood(PetMood.Thinking);
        s.Tick();
        Assert.Equal(PetAnimation.Think, s.Anim);
        s.Run(10);                                    // she doesn't leave in the middle of an answer
        Assert.Equal(400, s.B.FeetY);
        s.B.SetMood(PetMood.Idle);
        s.Run(0.2);
        Assert.Equal(["+shelf", "-shelf"], s.Log);
    }

    [Fact]
    public void StaysWhileTheChatIsOpenAndWakesWhenClickedInBed()
    {
        var s = new Sim().GoAndStay(Bed);
        s.B.HoldStill = true;
        s.B.Poke();
        s.Run(10);
        Assert.Equal(("bed", PetAnimation.Sit), (s.B.Visiting, s.Anim));
        s.B.HoldStill = false;
        s.Until(() => s.Log.Contains("-bed"));
    }

    [Theory]
    [InlineData("chat")]
    [InlineData("pause")]
    [InlineData("mood")]
    [InlineData("pet")]
    public void StopsOnTheWayWhenYouNeedHer(string what)
    {
        var s = new Sim().Go(Tv);
        s.Run(0.5);
        switch (what)
        {
            case "chat": s.B.HoldStill = true; break;
            case "pause": s.B.Paused = true; break;
            case "mood": s.B.SetMood(PetMood.Thinking); break;
            case "pet": s.B.Pet(); break;
        }
        s.Run(0.2);
        Assert.Equal((PetState.Sitting, null), (s.B.State, s.B.Visiting));
        Assert.Empty(s.Log);
    }

    [Fact]
    public void RefusesWhileInYourHandInTheAirOrOnAnErrand()
    {
        var s = new Sim();
        s.B.ReachFor(new Rect(1200, 700, 60, 24), Work);
        Assert.False(s.B.Visit(Tv, Work));
        s.Until(() => s.Log.Contains("reached"));
        s.B.BeginDrag();
        Assert.False(s.B.Visit(Tv, Work));
        s.B.EndDrag();
        Assert.False(s.B.Visit(Tv, Work));
        s.Until(() => s.B.State == PetState.Sitting);
        Assert.True(s.B.Visit(Tv, Work));
    }

    // ------------------------------------------------------------------ the furniture moves

    [Fact]
    public void RidesAlongWhenYouDragTheShelf()
    {
        var s = new Sim().GoAndStay(Shelf);
        s.B.CarryVisit(-50, 30);
        s.Tick();
        Assert.Equal((850, 430, PetAnimation.Sit), (s.B.X, s.B.FeetY, s.Anim));
        Assert.Equal(["+shelf"], s.Log);

        var bed = new Sim().GoAndStay(Bed);
        bed.B.CarryVisit(20, -100);
        bed.Tick();
        Assert.Equal(Bed.ClipY - 100, bed.B.ClipY);
        Assert.Equal(Bed.FeetY - 100, bed.B.FeetY);
    }

    [Fact]
    public void FollowsFurnitureThatMovesWhileSheIsOnTheWay()
    {
        foreach (bool jumping in new[] { false, true })
        {
            var s = new Sim().Go(Shelf);
            if (jumping) s.Until(() => s.B.State == PetState.Jumping && s.B.FeetY < 700); else s.Run(0.3);
            s.B.CarryVisit(40, 20);
            s.Until(() => s.Log.Count > 0);
            Assert.Equal((940, 420), (s.B.X, s.B.FeetY));
        }
    }

    [Fact]
    public void EndVisitGetsOutOfTheBedOrDropsWhenItIsGone()
    {
        var s = new Sim().GoAndStay(Bed);
        s.B.EndVisit();
        Assert.Equal((PetState.Jumping, Bed.ClipY), (s.B.State, s.B.ClipY));   // hops out, still behind the rim
        s = new Sim().GoAndStay(Bed);
        s.B.EndVisit(gone: true);
        Assert.Null(s.B.ClipY);
        s.Until(() => s.B.State == PetState.Sitting);
        Assert.Equal(["+bed", "-bed"], s.Log);
        s.B.EndVisit();                                                          // nothing to end
        Assert.Equal(PetState.Sitting, s.B.State);
    }

    [Fact]
    public void DroppedOnTheBedSheSleepsThere()
    {
        var s = new Sim();
        s.B.BeginDrag();
        s.B.X = 880; s.B.FeetY = 790;
        s.B.SettleAt(Bed);
        s.Run(0.2);
        Assert.Equal((900, Bed.FeetY, Bed.ClipY, PetAnimation.Sleep), (s.B.X, s.B.FeetY, s.B.ClipY, s.Anim));
        Assert.Equal(["+bed"], s.Log);
        s.B.EndVisit();
        s.Until(() => s.B.State == PetState.Sitting);
        Assert.InRange(Math.Abs(s.B.X - Bed.X), S * 1.2, S * 1.3);   // beside the bed
        Assert.Equal(["+bed", "-bed"], s.Log);
    }

    // ------------------------------------------------------------------ what the house sends (physical pixels)

    private static HouseSpot Spot(double x, double feet, double? clip = null, string anim = "Sit", string? then = null) =>
        new("a", "a", "bed", x, feet, clip, anim, then, 5, 0, true, false);

    [Fact]
    public void ReadsASpotInPhysicalPixels()
    {
        var v = Visit.From(Spot(1000, 1015, 1003, "Eat", "Happy"), Work, S, 1.25);
        Assert.Equal((800, 812, 802.4, PetAnimation.Eat, PetAnimation.Happy), (v.X, v.FeetY, v.ClipY!.Value, v.Anim, v.Then!.Value));
        Assert.Equal(PetAnimation.Sit, Visit.From(Spot(0, 1030, null, "Dance"), Work, S, 1.25).Anim);
        Assert.Equal(PetAnimation.Sit, Visit.From(Spot(0, 1030, null, "12345"), Work, S, 1.25).Anim);
    }

    [Theory]
    [InlineData(-500, -500, 0, S)]
    [InlineData(99999, 99999, 1536 - S, 824)]
    public void KeepsEverySpotOnTheScreen(double x, double feet, double wantX, double wantFeet)
    {
        var v = Visit.From(Spot(x, feet), Work, S, 1.25);
        Assert.Equal((wantX, wantFeet), (v.X, v.FeetY));
    }

    [Fact]
    public void ShowsWholePixelRowsAboveTheRim()
    {
        // bed at the work bottom (1030 px), scale 3: feet 15 px up, rim 27 px up, so the lowest 4 sprite rows are hidden
        Assert.Equal(28 * 3 / 1.25, PetController.ClipHeight((1030 - 27) / 1.25, (1030 - 15) / 1.25, 1.25, 96), 6);
        Assert.Equal(96 / 1.25, PetController.ClipHeight(null, 800, 1.25, 96), 6);
        Assert.Equal(96 / 1.25, PetController.ClipHeight(900, 800, 1.25, 96), 6);   // rim below her feet: all of her
        Assert.Equal(0, PetController.ClipHeight(100, 800, 1.25, 96), 6);
    }
}
