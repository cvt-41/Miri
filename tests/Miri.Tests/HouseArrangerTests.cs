using System.IO;
using Miri.Core;
using Miri.Home;

namespace Miri.Tests;

public class HouseArrangerTests
{
    private static readonly Room Screen = new(1920, 1080, 1030, 3);
    private static readonly List<(int Left, int Top, int Right, int Bottom)> Icons =
        [.. from c in Enumerable.Range(0, 2) from r in Enumerable.Range(0, 9) select (c * 95, r * 110, c * 95 + 90, r * 110 + 100)];
    private static readonly string[] Order = ["plant", "rug", "bed", "bookcase", "plant", "lamp"];

    private static List<PropState> Props(string which)
    {
        if (which == "none") return [];
        if (which == "one") return [Layout.Default(Screen).First(p => p.Kind == "lamp")];
        var all = Layout.Default(Screen);
        Layout.PlaceTet(all, Screen);
        Layout.Add("plant", all, Screen);
        return all;
    }

    private static List<PropState> Do(string what, List<PropState> props, int seed = 1) => what switch
    {
        "tidy" => HouseArranger.Tidy(props, Screen, Icons),
        "look" => HouseArranger.Look(props, Screen, Icons, Order),
        _ => HouseArranger.Surprise(props, Screen, Icons, new Random(seed)),
    };

    private static double H(PropState p) => Catalog.Find(p.Kind)!.H * 3;
    private static double W(PropState p) => Catalog.Find(p.Kind)!.W * 3;
    private static bool Hits(PropState p, (int Left, int Top, int Right, int Bottom) i) => p.X < i.Right && i.Left < p.X + W(p) && p.Y < i.Bottom && i.Top < p.Y + H(p);

    public static TheoryData<string, string> Every()
    {
        var all = new TheoryData<string, string>();
        foreach (string what in new[] { "tidy", "look", "surprise" })
            foreach (string which in new[] { "none", "one", "all" }) all.Add(what, which);
        return all;
    }

    [Theory]
    [MemberData(nameof(Every))]
    public void KeepsEveryPieceInTheRoomAndOffTheIcons(string what, string which)
    {
        for (int seed = 0; seed < 8; seed++)
        {
            var before = Props(which);
            string was = string.Join(";", before.Select(p => $"{p.Id} {p.X} {p.Y}"));
            var after = Do(what, before, seed);
            Assert.Equal(was, string.Join(";", before.Select(p => $"{p.Id} {p.X} {p.Y}")));   // the old one isn't touched
            Assert.Equal(before.Select(p => p.Id), after.Select(p => p.Id));
            foreach (var p in after)
            {
                Assert.InRange(p.X, 0, 1920 - W(p));
                Assert.InRange(p.Y, 0, 1030 - H(p));
                Assert.DoesNotContain(Icons, i => Hits(p, i));
                var settled = new PropState { Id = p.Id, Kind = p.Kind, X = p.X, Y = p.Y };
                Layout.Drop(settled, after.Where(o => o != p).ToList(), Screen);
                Assert.Equal((p.X, p.Y), (settled.X, settled.Y));   // nothing hangs in the air
            }
        }
    }

    [Fact]
    public void TidyTwiceIsTidyOnce()
    {
        var once = HouseArranger.Tidy(Props("all"), Screen, Icons);
        Assert.Empty(HouseArranger.Moved(once, HouseArranger.Tidy(once, Screen, Icons)));
    }

    [Fact]
    public void TidyLeavesNoOverlapWhenThereIsRoom()
    {
        var after = HouseArranger.Tidy(Layout.Default(Screen), Screen, []);
        var row = after.Where(p => p.Kind != "rug" && Math.Abs(p.Y + H(p) - 1030) < 2).OrderBy(p => p.X).ToList();
        for (int i = 1; i < row.Count; i++) Assert.True(row[i].X >= row[i - 1].X + W(row[i - 1]));
        var gaps = row.Zip(row.Skip(1), (a, b) => b.X - a.X - W(a)).ToList();
        Assert.True(gaps.Max() - gaps.Min() <= 2);
    }

    [Fact]
    public void ALookPutsItsPiecesInOrderAndPlantsOnTheFloor()
    {
        var after = HouseArranger.Look(Props("all"), Screen, [], Order);
        var x = after.Where(p => Math.Abs(p.Y + H(p) - 1030) < 2).OrderBy(p => p.X).Where(p => p.Kind != "rug").Select(p => p.Kind).ToList();
        Assert.Equal(["plant", "bed", "bookcase", "plant", "lamp"], x.Take(5));
        Assert.All(after.Where(p => p.Kind == "plant"), p => Assert.Equal(1030 - H(p), p.Y));
        var (rug, bed) = (after.Find(p => p.Kind == "rug")!, after.Find(p => p.Kind == "bed")!);
        Assert.InRange(bed.X, rug.X, rug.X + W(rug) - W(bed));
    }

    [Fact]
    public void SurpriseIsAnotherLayout() =>
        Assert.All(Enumerable.Range(0, 20), seed => Assert.NotEmpty(HouseArranger.Moved(Props("all"), HouseArranger.Surprise(Props("all"), Screen, Icons, new Random(seed)))));

    [Theory]
    [InlineData("lamp", "left", -1, 0)]
    [InlineData("lamp", "right", 1, 0)]
    [InlineData("picture", "up", 0, -1)]
    [InlineData("picture", "down", 0, 1)]
    [InlineData("shelf", "left", -1, 0)]
    public void MovesOnePiece(string kind, string way, int dx, int dy)
    {
        var before = Layout.Default(Screen);
        var after = HouseArranger.MoveOne(before, Screen, [], kind, way)!;
        var (a, b) = (before.Find(p => p.Kind == kind)!, after.Find(p => p.Kind == kind)!);
        Assert.Equal((dx, dy), (Math.Sign(b.X - a.X), Math.Sign(b.Y - a.Y)));
        var riders = Layout.Riders(a, before, Screen).Select(p => p.Id).ToList();
        Assert.Equal(riders.Append(a.Id).Order(), HouseArranger.Moved(before, after).Order());   // what stands on it comes along, nothing else
    }

    [Fact]
    public void APlantGoesDownAndUpAgain()
    {
        var down = HouseArranger.MoveOne(Layout.Default(Screen), Screen, [], "plant", "down")!;
        var p = down.Find(x => x.Kind == "plant")!;
        Assert.Equal(1030 - H(p), p.Y);
        var up = HouseArranger.MoveOne(down, Screen, [], "plant", "up")!;
        Assert.Equal(up.Find(x => x.Kind == "shelf")!.Y - H(p), up.Find(x => x.Kind == "plant")!.Y);
    }

    [Fact]
    public void WhatIsntThereCantMove() => Assert.Null(HouseArranger.MoveOne(Props("one"), Screen, [], "tank", "left"));

    [Fact]
    public void UndoGivesBackExactlyTheOldRoomAfterARestart()
    {
        string path = Path.Combine(Path.GetTempPath(), $"miri-undo-{Guid.NewGuid():N}.json");
        try
        {
            var s = new HouseSettings { Props = Props("all"), Wall = "mint" };
            var rooms = new List<string>();
            string Now() => string.Join(";", s.Props!.Select(p => FormattableString.Invariant($"{p.Id} {p.X:R} {p.Y:R}")));
            for (int n = 0; n < 12; n++)
            {
                rooms.Add(Now());
                HouseArranger.Remember(s, s.Props!);
                s.Colors = new() { ["#FBF1E4"] = $"#0000{n:X2}" };
                s.Props = HouseArranger.Surprise(s.Props!, Screen, Icons, new Random(n));
            }
            s.Save(path);
            s = HouseSettings.Load(path);
            Assert.Equal(HouseArranger.MaxUndo, s.Undo.Count);
            for (int n = 11; n >= 2; n--)
            {
                var last = s.Undo[^1];
                s.Props = HouseArranger.Before(s.Props!, last, Screen);
                s.Undo.RemoveAt(s.Undo.Count - 1);
                Assert.Equal(rooms[n], Now());
                Assert.Equal($"#0000{n - 1:X2}", last.Colors!["#FBF1E4"]);
                Assert.Equal("mint", last.Wall);
            }
        }
        finally
        {
            foreach (string f in new[] { path, path + ".bak" }) File.Delete(f);
        }
    }

    [Fact]
    public void UndoLeavesNothingInTheAirOrOffTheScreen()
    {
        var s = new HouseSettings { Props = Layout.Default(Screen) };
        HouseArranger.Remember(s, s.Props);
        s.Props.RemoveAll(p => p.Kind == "shelf");
        var plant = HouseArranger.Before(s.Props, s.Undo[0], Screen).Find(p => p.Kind == "plant")!;
        Assert.Equal(1030 - H(plant), plant.Y);
        var small = new Room(1280, 720, 680, 3);
        Assert.All(HouseArranger.Before(s.Props, s.Undo[0], small), p => Assert.True(p.X + W(p) <= 1280 && p.Y + H(p) <= 680 && p.X >= 0 && p.Y >= 0));
    }

    [Fact]
    public void OldAndBrokenSettingsStillLoad()
    {
        string path = Path.Combine(Path.GetTempPath(), $"miri-undo-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, """{"Wall":"pink","Undo":[null,{"Wall":"cream"}],"Colors":null}""");
            var s = HouseSettings.Load(path);
            Assert.Equal("pink", s.Wall);
            Assert.Empty(s.Undo);
            File.WriteAllText(path, """{"Undo":null}""");
            Assert.Empty(HouseSettings.Load(path).Undo);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void ColoursAreSwappedAndNonsenseIsLeftOut()
    {
        Assert.Null(Tint.Parse(null));
        Assert.Null(Tint.Parse(new() { ["red"] = "#000000", ["#12345"] = "#000000", ["#GGGGGG"] = "#000000" }));
        var map = Tint.Parse(new() { ["#010203"] = "#0A0B0C" });
        Assert.Equal([0xFF0A0B0Cu, 0xFF010204u, 0u], Tint.Apply([0xFF010203u, 0xFF010204u, 0u], map));
    }

    [Fact]
    public void NewMessagesGoThroughThePipeAsTheyAre()
    {
        var look = new HouseLook(new() { ["#FBF1E4"] = "#000000" }, ["lamp", "rug"]);
        Assert.True(HouseProtocol.TryRead(HouseProtocol.Write(new HouseMessage(HouseProtocol.Arrange, Arrange: new HouseArrange("look", Look: look))), out var m));
        Assert.Equal(look.Order, m.Arrange!.Look!.Order);
        Assert.Equal("#000000", m.Arrange.Look.Colors!["#FBF1E4"]);
        foreach (string type in new[] { HouseProtocol.Preview, HouseProtocol.Apply, HouseProtocol.Cancel })
            Assert.True(HouseProtocol.TryRead(HouseProtocol.Write(new HouseMessage(type)), out _));
    }
}
