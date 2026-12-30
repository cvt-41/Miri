using System.IO.Pipes;
using System.Windows.Media.Imaging;
using Miri.Core;
using Miri.Home;

namespace Miri.Tests;

public class HomeCatalogTests
{
    private static string Sprites => Path.Combine(AppContext.BaseDirectory, "assets", "house");

    [Fact]
    public void SixteenKindsAsInThePlan() => Assert.Equal(
        ["bed", "bookcase", "bowl", "box", "lamp", "lights", "picture", "plant", "rug", "scratcher", "shelf", "tank", "tree", "tv", "window", "yarn"],
        Catalog.All.Select(k => k.Kind).Order());

    [Fact]
    public void EverySpriteExistsWithTheSizeInTheTable()
    {
        foreach (var k in Catalog.All)
            foreach (bool on in new[] { true, false })
                foreach (int stage in new[] { 1, 2, 3 })
                    foreach (int hour in new[] { 3, 12 })
                        foreach (int tick in new[] { 0, 1 })
                        {
                            var name = Layout.Sprite(new PropState { Kind = k.Kind, On = on, Stage = stage }, new DateTime(2027, 1, 1, hour, 0, 0), tick);
                            using var s = File.OpenRead(Path.Combine(Sprites, name + ".png"));
                            var f = BitmapFrame.Create(s, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                            Assert.Equal((name, k.W, k.H), (name, f.PixelWidth, f.PixelHeight));
                        }
    }

    [Theory]
    [InlineData("tv", true, 1, 12, 0, "tv_on")]
    [InlineData("tv", false, 1, 12, 0, "tv_off")]
    [InlineData("bowl", true, 1, 12, 0, "bowl_full")]
    [InlineData("bowl", false, 1, 12, 0, "bowl_empty")]
    [InlineData("lamp", true, 1, 12, 0, "lamp_on")]
    [InlineData("plant", false, 2, 12, 0, "plant_2")]
    [InlineData("window", false, 1, 6, 0, "window_day")]
    [InlineData("window", false, 1, 17, 0, "window_day")]
    [InlineData("window", false, 1, 18, 0, "window_night")]
    [InlineData("window", false, 1, 5, 0, "window_night")]
    [InlineData("lights", true, 1, 12, 0, "lights_a")]
    [InlineData("lights", true, 1, 12, 1, "lights_b")]
    [InlineData("lights", false, 1, 12, 1, "lights_off")]
    public void SpriteFollowsState(string kind, bool on, int stage, int hour, int tick, string sprite) =>
        Assert.Equal(sprite, Layout.Sprite(new PropState { Kind = kind, On = on, Stage = stage }, new DateTime(2027, 1, 1, hour, 30, 0), tick));
}

public class HomeLayoutTests
{
    private static readonly Room Room = new(1920, 1080, 1030, 3);

    private static PropState P(string kind, double x, double y) => new() { Id = kind + "-1", Kind = kind, X = x, Y = y };
    private static double Bottom(PropState p) => p.Y + Catalog.Find(p.Kind)!.H * Room.Scale;

    [Theory]
    [InlineData(1920, 1080, 1030, 3)]
    [InlineData(1366, 768, 728, 3)]
    [InlineData(3840, 2160, 2100, 3)]
    [InlineData(1280, 720, 720, 2)]
    public void DefaultLayoutHasEverythingInsideTheRoom(int w, int h, int floor, int scale)
    {
        var room = new Room(w, h, floor, scale);
        var all = Layout.Default(room);
        Assert.Equal(Catalog.All.Select(k => k.Kind).Order(), all.Select(p => p.Kind).Distinct().Order());
        Assert.Equal(all.Count, all.Select(p => p.Id).Distinct().Count());
        foreach (var p in all)
        {
            var k = Catalog.Find(p.Kind)!;
            Assert.True(p.X >= 0 && p.X + k.W * scale <= w, $"{p.Id} x {p.X}");
            Assert.True(p.Y >= 0 && p.Y + k.H * scale <= floor, $"{p.Id} y {p.Y}");
            if (k.On == Place.Floor) Assert.Equal(floor, p.Y + k.H * scale);
            var before = (p.X, p.Y);
            Layout.Drop(p, all, room);
            Assert.Equal(before, (p.X, p.Y));   // already where it would land
        }
    }

    [Fact]
    public void FloorPropsFallToTheFloorAndStayOnScreen()
    {
        var bed = P("bed", -500, 100);
        Layout.Drop(bed, [bed], Room);
        Assert.Equal((0, 1030), (bed.X, Bottom(bed)));
        bed.X = 5000;
        Layout.Drop(bed, [bed], Room);
        Assert.Equal(1920 - 46 * 3, bed.X);
    }

    [Fact]
    public void ASmallerScreenForAWhileChangesNoPlaces()
    {
        var bed = P("bed", 1700, 0);
        var pic = P("picture", 1500, 300);
        var shelf = P("shelf", 1650, 600);
        var plant = P("plant", 1680, 200);
        List<PropState> all = [bed, pic, shelf, plant];
        Layout.Fit(all, Room);
        var before = all.Select(p => (p.X, p.Y)).ToList();

        Layout.Fit(all, new Room(1024, 768, 718, 3));
        Assert.All(all, p => Assert.True(p.X + Catalog.Find(p.Kind)!.W * 3 <= 1024));
        all = System.Text.Json.JsonSerializer.Deserialize<List<PropState>>(System.Text.Json.JsonSerializer.Serialize(all))!;   // closed and opened again
        Layout.Fit(all, new Room(800, 600, 550, 3));
        all[1].X = 100;   // the user moves the picture on the small screen
        Layout.Fit(all, Room);

        before[1] = (100, all[1].Y);
        Assert.Equal(before, all.Select(p => (p.X, p.Y)));
    }

    [Fact]
    public void WallPropsStayWhereTheyAreHung()
    {
        var pic = P("picture", 700, 300);
        Layout.Drop(pic, [pic], Room);
        Assert.Equal((700, 300), (pic.X, pic.Y));
        pic.Y = 2000;
        Layout.Drop(pic, [pic], Room);
        Assert.Equal(1030, Bottom(pic));
        pic.Y = -50;
        Layout.Drop(pic, [pic], Room);
        Assert.Equal(0, pic.Y);
    }

    [Fact]
    public void PlantLandsOnTheShelfBelowItElseOnTheFloor()
    {
        var shelf = P("shelf", 900, 600);
        var plant = P("plant", 930, 200);
        var all = new List<PropState> { shelf, plant };
        Layout.Drop(plant, all, Room);
        Assert.Equal(600, Bottom(plant));
        plant.Y = 700;                        // let go below the shelf
        Layout.Drop(plant, all, Room);
        Assert.Equal(1030, Bottom(plant));
        (plant.X, plant.Y) = (200, 200);      // beside it
        Layout.Drop(plant, all, Room);
        Assert.Equal(1030, Bottom(plant));
    }

    [Fact]
    public void PlantRidesAlongWhenTheShelfMoves()
    {
        var shelf = P("shelf", 900, 600);
        var plant = P("plant", 930, 200);
        var other = P("plant", 200, 200);
        other.Id = "plant-2";
        var all = new List<PropState> { shelf, plant, other };
        foreach (var p in all) Layout.Drop(p, all, Room);
        double floorY = other.Y;
        Layout.MoveBy(shelf, -300, 50, all, Room);
        Assert.Equal((600, 650), (shelf.X, shelf.Y));
        Assert.Equal((630, 650), (plant.X, Bottom(plant)));
        Assert.Equal((200, floorY), (other.X, other.Y));
    }

    [Fact]
    public void PlantGrowsOnceADay()
    {
        var p = new PropState { Kind = "plant", Stage = 1 };
        var day = new DateTime(2027, 1, 1, 8, 0, 0);
        Assert.True(Layout.Water(p, day));
        Assert.Equal(2, p.Stage);
        Assert.False(Layout.Water(p, day.AddHours(10)));
        Assert.True(Layout.Water(p, day.AddDays(1)));
        Assert.Equal(3, p.Stage);
        Layout.Water(p, day.AddDays(2));
        Assert.Equal(3, p.Stage);
    }

    [Fact]
    public void SpotsAreInScreenPixels()
    {
        var bed = P("bed", 300, 976);
        var tree = P("tree", 1500, 736);
        var pic = P("picture", 600, 300);
        var spots = Layout.Spots([bed, tree, pic], Room, _ => true);
        var b = Assert.Single(spots, s => s.Prop == "bed-1");
        Assert.Equal((300 + 6 * 3, 976 + 13 * 3, 976 + 9 * 3, "Sleep", 40), (b.X, b.Feet, b.Clip!.Value, b.Anim, b.Seconds));
        Assert.Equal(2, spots.Count(s => s.Prop == "tree-1"));
        Assert.Equal(spots.Count, spots.Select(s => s.Id).Distinct().Count());
        Assert.DoesNotContain(spots, s => s.Kind == "picture");
        Assert.All(spots, s => Assert.True(Enum.TryParse<Miri.Pet.PetAnimation>(s.Anim, out _) && (s.Then == null || Enum.TryParse<Miri.Pet.PetAnimation>(s.Then, out _))));
    }

    [Fact]
    public void CoveredOrEmptyIsNotVisible()
    {
        var full = P("bowl", 100, 1006);
        full.On = true;
        var empty = P("bowl", 300, 1006);
        empty.Id = "bowl-2";
        var bed = P("bed", 500, 976);
        var yarn = P("yarn", 800, 991);
        var spots = Layout.Spots([full, empty, bed, yarn], Room, p => p.Kind != "bed").ToDictionary(s => s.Prop);
        Assert.True(spots["bowl-1"].Visible);
        Assert.False(spots["bowl-2"].Visible);   // nothing to eat
        Assert.False(spots["bed-1"].Visible);
        Assert.True(spots["yarn-1"].Chase);
        Assert.False(spots["bed-1"].Chase);
        Assert.Equal(("Eat", 4.5, "Happy", 2), (spots["bowl-1"].Anim, spots["bowl-1"].Seconds, spots["bowl-1"].Then, spots["bowl-1"].ThenSeconds));
    }

    [Fact]
    public void HalfCoveredCountsAsCovered()
    {
        Assert.True(Cover.Visible(0, 0, 100, 100, []));
        Assert.False(Cover.Visible(0, 0, 100, 100, [(-10, -10, 2000, 1000)]));
        Assert.True(Cover.Visible(0, 0, 100, 100, [(80, 0, 200, 100)]));
        Assert.False(Cover.Visible(0, 0, 100, 100, [(0, 0, 40, 100), (60, 0, 100, 100)]));   // two windows together
        Assert.True(Cover.Visible(0, 0, 100, 100, [(200, 200, 300, 300)]));
    }
}

public class HomeYarnTests
{
    private static readonly Room Room = new(1920, 1080, 1030, 3);
    private const double W = 18 * 3, H = 13 * 3;

    private static YarnBall Roll(double x, double y, double vx, double vy, double dt = 1 / 60.0)
    {
        var b = new YarnBall(x, y, vx, vy);
        for (double t = 0; t < 20 && !b.Resting; t += dt)
        {
            b.Step(dt, Room);
            Assert.InRange(b.X, 0, 1920 - W);
            Assert.InRange(b.Y, -5000, 1030 - H);
        }
        Assert.True(b.Resting, "still moving after 20 s");
        Assert.Equal(1030 - H, b.Y);
        return b;
    }

    [Fact] public void DroppedItLandsBelow() => Assert.InRange(Roll(500, 200, 0, 0).X, 499, 501);
    [Fact] public void ThrownItRollsThatWay() => Assert.True(Roll(300, 800, 900, -600).X > 600);
    [Fact] public void ItBouncesOffTheWalls() => Assert.True(Roll(1700, 900, 3000, 0).X < 1920 - W);
    [Fact] public void ALongFrameDoesNotPushItThroughTheFloor() => Roll(500, 200, 4000, 5000, 0.25);
}

public class HousePipeTests
{
    private static readonly HouseSpot Bed = new("bed-1", "bed-1", "bed", 1, 2, 3, "Sleep", null, 40, 0, true, false);

    private static async Task<(NamedPipeClientStream, StreamReader, StreamWriter)> Connect(string name)
    {
        var c = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await c.ConnectAsync(5000);
        return (c, new StreamReader(c), new StreamWriter(c) { AutoFlush = true });
    }

    private static async Task<HouseMessage> Read(StreamReader r)
    {
        var line = await r.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(HouseProtocol.TryRead(line, out var m), line);
        return m;
    }

    [Fact]
    public async Task TalksBothWaysAndTakesMiriBackAfterSheLeft()
    {
        var name = "Miri.Tests." + Guid.NewGuid().ToString("N");
        using var pipe = new HousePipe(name, () => [Bed]);
        var got = new System.Collections.Concurrent.BlockingCollection<HouseMessage>();
        pipe.Received += got.Add;
        pipe.Send(new HouseMessage(HouseProtocol.Call, Id: "nobody there"));   // must not throw or queue up
        pipe.Start();

        for (int round = 0; round < 2; round++)
        {
            var (c, r, w) = await Connect(name);
            var first = await Read(r);
            Assert.Equal(HouseProtocol.Spots, first.Type);
            Assert.Equal(Bed, Assert.Single(first.Spots!));

            await w.WriteLineAsync("garbage");
            await w.WriteLineAsync("""{"Type":"from-the-future"}""");
            await w.WriteLineAsync(HouseProtocol.Write(new HouseMessage(HouseProtocol.Use, Id: "bed-1")));
            Assert.True(got.TryTake(out var use, 5000));
            Assert.Equal((HouseProtocol.Use, "bed-1"), (use.Type, use.Id));

            pipe.Send(new HouseMessage(HouseProtocol.Call, Id: "bed-1"));
            Assert.Equal((HouseProtocol.Call, "bed-1"), await Read(r) is var m ? (m.Type, m.Id) : default);
            c.Dispose();
        }
        Assert.Empty(got);
    }
}

public sealed class HousePropsSettingsTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "house.json");
    public void Dispose() => Directory.Delete(Path.GetDirectoryName(_path)!, true);

    [Fact]
    public void LayoutSurvivesARestart()
    {
        var s = new HouseSettings { Props = Layout.Default(new Room(1920, 1080, 1030, 3)) };
        s.Props[0].X = 123;
        s.Props[1].On = true;
        s.Props[2].Stage = 3;
        s.Save(_path);
        var back = HouseSettings.Load(_path).Props!;
        Assert.Equal(s.Props.Select(p => (p.Id, p.Kind, p.X, p.Y, p.On, p.Stage, p.Watered)), back.Select(p => (p.Id, p.Kind, p.X, p.Y, p.On, p.Stage, p.Watered)));
        new HouseSettings { Props = [] }.Save(_path);
        Assert.Empty(HouseSettings.Load(_path).Props!);   // cleared on purpose, not "first start"
        new HouseSettings().Save(_path);
        Assert.Null(HouseSettings.Load(_path).Props);
        Assert.True(new HouseSettings().LampAtDusk);
    }
}
