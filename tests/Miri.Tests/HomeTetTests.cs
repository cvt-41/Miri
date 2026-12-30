using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Miri.Core;
using Miri.Home;

namespace Miri.Tests;

public class HomeTetTests
{
    private static readonly Room Room = new(1920, 1080, 1030, 3);
    private static readonly DateTime Noon = new(2027, 2, 6, 12, 0, 0), Night = new(2027, 2, 6, 21, 0, 0);

    private static uint[] Golden(string name, out int w)
    {
        using var s = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "golden", name));
        var f = new FormatConvertedBitmap(BitmapFrame.Create(s, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad), PixelFormats.Bgra32, null, 0);
        w = f.PixelWidth;
        var px = new uint[f.PixelWidth * f.PixelHeight];
        f.CopyPixels(px, w * 4, 0);
        return px;
    }

    private static PropState P(string kind, bool on = false) => new() { Id = kind + "-1", Kind = kind, On = on };
    private static string Where(IEnumerable<PropState> props) => string.Join("; ", props.OrderBy(p => p.Id).Select(p => $"{p.Id} {p.X},{p.Y} {p.On} {p.Stage}"));

    [Fact]
    public void SixTetKinds()
    {
        Assert.Equal(["kumquat", "peach", "banhchung", "goat", "lixi", "banner"], Catalog.Tet.Select(k => k.Kind));
        Assert.All(Catalog.Tet, k => Assert.Same(k, Catalog.Find(k.Kind)));
        Assert.All(Catalog.Tet, k => Assert.True(Catalog.IsTet(k.Kind)));
        Assert.All(Catalog.All, k => Assert.False(Catalog.IsTet(k.Kind)));
        var goat = Assert.Single(Catalog.Find("goat")!.Spots);
        Assert.Equal((-25, 31, "Purr", 8.0), (goat.X, goat.Feet, goat.Anim, goat.Seconds));
        Assert.Empty(Catalog.Find("banner")!.Spots);
    }

    [Theory]
    [InlineData("room-tet-day.png", "tet-day")]
    [InlineData("room-tet-night.png", "tet-night")]
    public void TetRoomMatchesTheDrawing(string golden, string wall)
    {
        var want = Golden(golden, out _);
        foreach (var floor in new[] { "oak", "tile" })
        {
            var got = RoomArt.Paint(640, 360, 344, wall, floor);
            for (int i = 0; i < want.Length; i++)
                Assert.True(want[i] == got[i], $"({i % 640},{i / 640}): want {want[i]:X8}, got {got[i]:X8}");
        }
        Assert.DoesNotContain(wall, RoomArt.Walls);   // the theme picks it, not the user
        RoomArt.Paint(10, 10, 5, wall, "oak");
    }

    [Theory]
    [InlineData("window", false, 12, 0, 0, "window_day")]
    [InlineData("window", false, 21, 0, 0, "window_night_1")]
    [InlineData("window", false, 21, 0, 3, "window_night_4")]
    [InlineData("window", false, 21, 0, 6, "window_night_3")]
    [InlineData("tank", false, 12, 0, 0, "tank_a")]
    [InlineData("tank", false, 12, 1, 0, "tank_b")]
    [InlineData("lights", true, 12, 1, 0, "lights_b")]
    [InlineData("lixi", false, 12, 0, 0, "lixi")]
    [InlineData("lixi", true, 12, 0, 0, "lixi_open")]
    [InlineData("bed", false, 12, 0, 0, "bed")]
    public void TetSprites(string kind, bool on, int hour, int lightTick, int fireTick, string sprite) =>
        Assert.Equal(sprite, Layout.Sprite(P(kind, on), Noon.Date.AddHours(hour), lightTick, tet: true, fireTick));

    [Fact]
    public void EverydayNeverAsksForATetFrame()
    {
        Assert.Equal("window_night", Layout.Sprite(P("window"), Night, 1, tet: false, 2));
        Assert.Equal("tank", Layout.Sprite(P("tank"), Night, 1, tet: false, 2));
    }

    [Fact]
    public void OnlyTheFolderChanges()
    {
        foreach (var k in Catalog.All.Concat(Catalog.Tet))
            foreach (bool on in new[] { true, false })
                foreach (var now in new[] { Noon, Night })
                    for (int tick = 0; tick < 4; tick++)
                    {
                        var s = PropSprite.Load(Layout.Sprite(P(k.Kind, on), now, tick, tet: true, tick), tet: true);
                        Assert.Equal((k.Kind, k.W, k.H), (k.Kind, s.W, s.H));
                    }
        Assert.NotEqual(PropSprite.Load("bed").Pixels, PropSprite.Load("bed", tet: true).Pixels);
        Assert.Equal(PropSprite.Load("bed").Pixels, PropSprite.Load("bed", tet: false).Pixels);
    }

    // The drawing's own positions: at night everything but the light sources is a little darker.
    [Theory]
    [InlineData("goat", 126, 235)]
    [InlineData("banner", 243, 40)]
    [InlineData("picture", 196, 136)]
    [InlineData("bookcase", 112, 266)]
    [InlineData("tv_on", 58, 300)]
    [InlineData("lights_a", 56, 62)]
    public void PropsMatchTheDrawingDayAndNight(string sprite, int x, int y)
    {
        foreach (bool night in new[] { false, true })
        {
            var scene = Golden(night ? "scene-tet-night.png" : "scene-tet-day.png", out int w);
            var s = PropSprite.Load(sprite, tet: true, dim: night && !Layout.IsLight(sprite));
            for (int j = 0; j < s.H; j++)
                for (int i = 0; i < s.W; i++)
                {
                    if (!s.IsOpaque(i, j)) continue;
                    uint want = scene[(y + j) * 3 * w + (x + i) * 3], got = s.Pixels[j * s.W + i];
                    for (int c = 0; c < 24; c += 8)
                        Assert.True(Math.Abs((int)(want >> c & 255) - (int)(got >> c & 255)) <= 1, $"{sprite} night={night} ({i},{j}): want {want:X8}, got {got:X8}");
                }
        }
    }

    [Theory]
    [InlineData("bookcase", 120, 266)]
    [InlineData("picture", 198, 148)]
    [InlineData("box", 572, 318)]
    [InlineData("tv_on", 62, 300)]
    public void EverydayPropsMatchTheNightDrawing(string sprite, int x, int y)
    {
        var scene = Golden("scene-night.png", out int w);
        var s = PropSprite.Load(sprite, dim: !Layout.IsLight(sprite), plain: true);
        for (int j = 0; j < s.H; j++)
            for (int i = 0; i < s.W; i++)
                if (s.IsOpaque(i, j))
                    for (int c = 0; c < 24; c += 8)
                        Assert.InRange((int)(s.Pixels[j * s.W + i] >> c & 255) - (int)(scene[(y + j) * w + x + i] >> c & 255), -1, 1);
    }

    [Fact]
    public void TetThingsArriveOnceAndNothingElseMoves()
    {
        var props = Layout.Default(Room);
        var before = Where(props);
        Layout.PlaceTet(props, Room);
        Assert.Equal(before, Where(props.Where(p => !Catalog.IsTet(p.Kind))));
        var tet = props.Where(p => Catalog.IsTet(p.Kind)).ToList();
        Assert.Equal(Catalog.Tet.Select(k => k.Kind + "-1").Order(), tet.Select(p => p.Id).Order());

        PropState One(string kind) => props.First(p => p.Kind == kind);
        Assert.Equal(One("shelf").Y, One("lixi").Y + 22 * 3);          // stands on the shelf
        Assert.Equal(One("bookcase").Y, One("goat").Y + 31 * 3);       // and the goat on the bookcase
        Assert.Equal(Room.Floor, One("kumquat").Y + 64 * 3);
        // the big ones look for a free place: at most a small overlap with the furniture (rug and yarn don't count)
        foreach (var kind in new[] { "kumquat", "peach", "banhchung" })
        {
            var t = One(kind);
            double w = Catalog.Find(kind)!.W * 3;
            double covered = props.Where(o => o != t && o.Kind is not ("rug" or "yarn") && Catalog.Find(o.Kind)!.On == Place.Floor)
                .Sum(o => Math.Max(0, Math.Min(t.X + w, o.X + Catalog.Find(o.Kind)!.W * 3) - Math.Max(t.X, o.X)));
            Assert.True(covered <= 10 * 3, $"{kind} at {t.X} is covered for {covered}");
        }
        // behind the user's own things, but above the rug
        Assert.Equal("rug", props[0].Kind);
        Assert.True(props.IndexOf(One("kumquat")) < props.IndexOf(One("bowl")));
    }

    [Theory]
    [InlineData(1366, 768, 728, 3)]
    [InlineData(800, 600, 560, 4)]
    public void TetThingsFitSmallAndEmptyRooms(int w, int h, int floor, int scale)
    {
        var room = new Room(w, h, floor, scale);
        foreach (var props in new[] { Layout.Default(room), [] })
        {
            Layout.PlaceTet(props, room);
            foreach (var p in props.Where(p => Catalog.IsTet(p.Kind)))
            {
                var k = Catalog.Find(p.Kind)!;
                Assert.True(p.X >= 0 && p.Y >= 0 && p.X + k.W * scale <= w && p.Y + k.H * scale <= floor, $"{p.Id} {p.X},{p.Y}");
            }
        }
    }

    [Fact]
    public void AddWorksForTetKinds()
    {
        var props = Layout.Default(Room);
        for (int i = 1; i <= Layout.MaxOfAKind; i++) Assert.Equal("peach-" + i, Layout.Add("peach", props, Room)!.Id);
        Assert.Null(Layout.Add("peach", props, Room));
        Assert.All(Catalog.Tet.Where(k => k.Kind != "peach"), k => Assert.NotNull(Layout.Add(k.Kind, props, Room)));
    }

    [Fact]
    public void TheGoatRidesTheBookcaseButThePlantDoesNotStandOnIt()
    {
        var props = Layout.Default(Room);
        Layout.PlaceTet(props, Room);
        var goat = props.First(p => p.Kind == "goat");
        var bookcase = props.First(p => p.Kind == "bookcase");
        double dx = goat.X - bookcase.X;
        Layout.MoveBy(bookcase, 60, 0, props, Room);
        Assert.Equal(dx, goat.X - bookcase.X);
        Layout.Drop(goat, props, Room);
        Assert.Equal(bookcase.Y, goat.Y + 31 * 3);

        var plant = props.First(p => p.Kind == "plant");
        plant.X = bookcase.X;
        plant.Y = 0;
        Layout.Drop(plant, props, Room);
        Assert.Equal(Room.Floor, plant.Y + 48 * 3);
    }

    [Theory]
    [InlineData("auto", "normal", false)]
    [InlineData("auto", "tet", true)]       // Miri isn't running: the last theme she sent
    [InlineData("everyday", "tet", false)]
    [InlineData("tet", "normal", true)]
    public void ThemeChoice(string choice, string last, bool tet) =>
        Assert.Equal(tet, new HouseSettings { Theme = choice, LastTheme = last }.IsTet);

    [Fact]
    public void ThemeIsRememberedAndBadValuesAreIgnored()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            Assert.False(HouseSettings.Load(path).TetPlaced);
            new HouseSettings { LastTheme = "tet", TetPlaced = true }.Save(path);
            var s = HouseSettings.Load(path);
            Assert.True(s.IsTet && s.TetPlaced);
            Assert.False(JsonDocument.Parse(File.ReadAllText(path)).RootElement.TryGetProperty("IsTet", out _));
            File.WriteAllText(path, """{"LastTheme":"banana"}""");
            Assert.Equal("normal", HouseSettings.Load(path).LastTheme);
        }
        finally { File.Delete(path); File.Delete(path + ".bak"); }
    }

    [Fact]
    public void OnlyAWindowOverTheTaskbarIsFullScreen()
    {
        Assert.False(Cover.FullScreen([], 1920, 1080));                                  // bare desktop
        Assert.False(Cover.FullScreen([(-8, -8, 1928, 1038), (100, 100, 900, 700)], 1920, 1080));   // maximized
        Assert.True(Cover.FullScreen([(100, 100, 900, 700), (0, 0, 1920, 1080)], 1920, 1080));
    }

    [Fact]
    public void FireworksStartAtMidnightOfTheFirstDay()
    {
        Assert.Equal(TimeSpan.FromSeconds(30), FireworkShow.Wait(new DateTime(2027, 2, 5, 23, 59, 30)));
        Assert.Equal(TimeSpan.Zero, FireworkShow.Wait(new DateTime(2027, 2, 6, 0, 0, 20)));   // the house was opened just after midnight
        Assert.Null(FireworkShow.Wait(new DateTime(2027, 2, 6, 0, 1, 0)));
        Assert.Null(FireworkShow.Wait(new DateTime(2027, 2, 4, 23, 59, 30)));
        Assert.Null(FireworkShow.Wait(new DateTime(2026, 12, 31, 23, 59, 30)));
    }

    [Theory]
    [InlineData(1920, 1080, 1030, 3)]
    [InlineData(800, 600, 560, 4)]
    public void FireworksStayOnTheWallAndStopAfterAMinute(int w, int h, int floor, int scale)
    {
        var show = new FireworkShow(new Room(w, h, floor, scale), new Random(1));
        var frames = new HashSet<int>();
        int max = 0;
        double t = 0;
        for (; !show.Done && t < 100_000; t += 50)
        {
            var bursts = show.Step(50);
            max = Math.Max(max, bursts.Count);
            foreach (var (x, y, frame) in bursts)
            {
                frames.Add(frame);
                Assert.True(x >= 0 && x + 23 * scale <= w && y >= 0 && y + 23 * scale <= floor - 81 * scale, $"{x},{y}");
            }
        }
        Assert.InRange(t, 58_000, 63_000);
        Assert.InRange(max, 3, FireworkShow.Max);
        Assert.Equal(6, FireworkShow.Max);
        Assert.Equal([0, 1, 2, 3], frames.Order());
        Assert.Empty(show.Step(50));
    }

    [Fact]
    public void SheIsCalledToAFallenKumquatButNeverPicksItHerself()
    {
        var spot = Layout.FruitSpot("fruit-1", 900, new Room(1920, 1080, 1032, 3));
        Assert.Equal((900 - 34 * 3, 1032.0, "Nudge", false), (spot.X, spot.Feet, spot.Anim, spot.Visible));

        double now = 0;
        string? went = null;
        var mind = new Miri.App.HouseMind(s => { went = s.Id; return true; }, _ => { }, (_, _) => { }, () => now, new Random(1));
        mind.OnSpots([spot]);
        var free = new Miri.App.PetNow(null, true, true, true, 0);
        for (now = 1; now < 300; now++) mind.Tick(free);
        Assert.Null(went);
        mind.OnCall("fruit-1");
        mind.Tick(free);
        Assert.Equal("fruit-1", went);
    }

    [Fact]
    public void AKumquatRollsLikeTheYarnButIsSmaller()
    {
        var ball = new YarnBall(1000, 900, 300, 0, 4, 4);
        for (int i = 0; i < 1000 && !ball.Resting; i++) ball.Step(0.016, Room);
        Assert.True(ball.Resting && ball.X > 1000);
        Assert.Equal(Room.Floor - 4 * 3, ball.Y);
    }
}
