using System.Windows;
using Miri.App;
using Miri.Core;
using Miri.Pet;

namespace Miri.Tests;

/// <summary>Nights and naps while you are at the PC.</summary>
public class RestTests
{
    [Theory]
    [InlineData(21, false)]
    [InlineData(22, true)]
    [InlineData(0, true)]
    [InlineData(5, true)]
    [InlineData(6, false)]
    public void NightIsTenToSix(int hour, bool night) => Assert.Equal(night, Rest.IsNight(new DateTime(2027, 1, 5, hour, 0, 0)));

    [Fact]
    public void UpForFiveMinutesAfterSomeoneNeededIt()
    {
        double t = 0;
        var r = new Rest(() => new DateTime(2027, 1, 5, 23, 0, 0), () => t);
        Assert.False(r.Due(false));            // just started
        t = 301;
        Assert.True(r.Due(false));
        Assert.False(r.Due(true));             // a chat
        t = 600;
        Assert.False(r.Due(false));
        t = 602;
        Assert.True(r.Due(false));
    }

    [Fact]
    public void ANapWaitsForTheChatAndEnds()
    {
        double t = 0;
        var r = new Rest(() => new DateTime(2027, 1, 5, 14, 0, 0), () => t);
        r.Nap();
        Assert.False(r.Due(true));
        t = 10;
        Assert.True(r.Due(false));
        t = 1801;
        Assert.False(r.Due(false));
        r.Nap();
        r.StayUp();
        Assert.False(r.Due(false));
    }

    [Fact]
    public void SleepsWhileYouTypeAndGetsUpAfterwards()
    {
        var work = new Rect(0, 0, 1600, 900);
        Floor[] floors = [new(IntPtr.Zero, 900, 0, 1600)];
        var b = new PetBehaviour { Size = 96, X = 500, FeetY = 900 };
        void Run(int ticks) { for (int i = 0; i < ticks; i++) b.Tick(0.03, floors, work, 0, new Point(0, 0)); }
        Run(30);
        Assert.NotEqual(PetState.Sleeping, b.State);
        b.Bedtime = true;
        Run(30);
        Assert.Equal(PetState.Sleeping, b.State);
        b.Bedtime = false;
        Assert.Equal(PetState.Sitting, b.State);
        Run(2);
        Assert.NotEqual(PetState.Sleeping, b.State);
    }

    [Fact]
    public void BedFirstThenTheRugAlsoBehindWindows()
    {
        double now = 0;
        var went = new List<HouseSpot>();
        var ends = new List<bool>();
        HouseSpot bed = new("bed", "bed", "bed", 100, 1000, null, "Sleep", null, 40, 0, false, false), rug = bed with { Id = "rug", Prop = "rug", Kind = "rug", Anim = "Purr", Visible = true };
        HouseMind Mind() => new(s => { went.Add(s); return true; }, ends.Add, (_, _) => { }, () => now, new Random(3));
        var her = Mind();
        var him = Mind();
        her.OnSpots([bed, rug]);
        him.OnSpots([bed, rug]);
        var night = new PetNow(null, true, true, true, 0, Bedtime: true);
        her.Tick(night);
        him.Taken = her.Prop;
        him.Tick(night);
        Assert.Equal(["bed", "rug"], went.Select(s => s.Id));
        Assert.All(went, s => Assert.Equal(("Sleep", double.PositiveInfinity), (s.Anim, s.Seconds)));

        him.OnArrived("rug");
        him.OnSpots([bed, rug with { Visible = false }]);   // a window over it
        now = 500;
        him.Tick(night with { Visiting = "rug", IdleMs = 0 });
        Assert.Empty(ends);
        him.Tick(new PetNow("rug", false, true, true, 0));   // up again
        Assert.Equal([false], ends);
    }
}
