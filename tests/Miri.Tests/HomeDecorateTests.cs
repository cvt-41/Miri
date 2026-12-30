using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Miri.Home;

namespace Miri.Tests;

public class HomeDecorateTests
{
    private static readonly Room Room = new(1920, 1080, 1030, 3);

    private sealed class FakeHost : IDecorateHost
    {
        public readonly List<string> Log = [];
        public string Wall { get; set; } = "cream";
        public string Floor { get; set; } = "oak";
        public string Theme { get; set; } = "auto";
        public bool RoomWallpaper { get; set; } = true;
        public bool LampAtDusk { get; set; } = true;
        public bool Locked { get; set; }
        public bool Reminders { get; set; } = true;
        public bool MiriHere { get; set; } = true;
        public bool Tet { get; set; }
        public event Action? Changed;
        private void Did(string s) { Log.Add(s); Changed?.Invoke(); }
        public void SetWall(string v) { Wall = v; Did("wall " + v); }
        public void SetFloor(string v) { Floor = v; Did("floor " + v); }
        public void SetTheme(string v) { Theme = v; Did("theme " + v); }
        public bool RefuseWallpaper;
        public void SetRoomWallpaper(bool on) { if (!RefuseWallpaper) RoomWallpaper = on; Did("wallpaper " + on); }
        public void SetLampAtDusk(bool on) { LampAtDusk = on; Did("dusk " + on); }
        public void SetLocked(bool on) { Locked = on; Did("lock " + on); }
        public void SetReminders(bool on) { Reminders = on; Did("reminders " + on); }
        public void Add(string kind) => Did("add " + kind);
        public void CallMiri() => Did("call");
        public void ClearRoom() => Did("clear");
        public void Raise() => Changed?.Invoke();
    }

    private static void Sta(Action a)
    {
        ExceptionDispatchInfo? error = null;
        var t = new Thread(() => { try { a(); } catch (Exception ex) { error = ExceptionDispatchInfo.Capture(ex); } });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        error?.Throw();
    }

    private static DecoratePanel Panel(FakeHost host, int k = 3)
    {
        var p = new DecoratePanel(host, k);
        p.Measure(new Size(300 * k, 238 * k));
        p.Arrange(new Rect(0, 0, 300 * k, 238 * k));
        p.UpdateLayout();
        return p;
    }

    private static IEnumerable<DependencyObject> Tree(DependencyObject d)
    {
        yield return d;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            foreach (var c in Tree(VisualTreeHelper.GetChild(d, i))) yield return c;
    }

    private static ButtonBase Button(DecoratePanel p, string id) =>
        Assert.Single(Tree(p).OfType<ButtonBase>(), b => AutomationProperties.GetAutomationId(b) == id);

    private static void Click(DecoratePanel p, string id) => Button(p, id).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    [Fact]
    public void EveryButtonTellsTheHost() => Sta(() =>
    {
        var host = new FakeHost();
        var p = Panel(host);
        foreach (var k in Catalog.All) Click(p, "add:" + k.Kind);
        Assert.Equal(Catalog.All.Select(k => "add " + k.Kind), host.Log);
        host.Log.Clear();
        foreach (var id in new[] { "wall:night", "floor:rose", "theme:tet", "wallpaper", "dusk", "lock", "lock", "reminders", "call" }) Click(p, id);
        Assert.Equal(["wall night", "floor rose", "theme tet", "wallpaper False", "dusk False", "lock True", "lock False", "reminders False", "call"], host.Log);
        foreach (var w in RoomArt.Walls) Button(p, "wall:" + w);
        foreach (var f in RoomArt.Floors) Button(p, "floor:" + f);
        foreach (var t in new[] { "auto", "everyday", "tet" }) Button(p, "theme:" + t);
        Assert.All(Tree(p).OfType<ButtonBase>(), b => Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetName(b))));
    });

    [Fact]
    public void TheMouseHitsEveryButtonAnywhereOnIt() => Sta(() =>
    {
        var p = Panel(new FakeHost());
        foreach (var b in Tree(p).OfType<ButtonBase>())
            foreach (var (fx, fy) in new[] { (.5, .5), (.1, .15), (.9, .85) })
            {
                var at = b.TranslatePoint(new Point(b.ActualWidth * fx, b.ActualHeight * fy), p);
                // InputHitTest needs a window; this applies the same IsHitTestVisible rule without one
                DependencyObject? hit = null;
                VisualTreeHelper.HitTest(p,
                    v => v is UIElement { IsHitTestVisible: false } ? HitTestFilterBehavior.ContinueSkipSelfAndChildren : HitTestFilterBehavior.Continue,
                    r => { hit = r.VisualHit; return HitTestResultBehavior.Stop; },
                    new PointHitTestParameters(at));
                while (hit != null && hit != b) hit = VisualTreeHelper.GetParent(hit);
                Assert.True(hit == b, $"{AutomationProperties.GetAutomationId(b)} at {fx},{fy}");
            }
    });

    [Fact]
    public void TetThingsHaveTheirOwnPageOnlyDuringTet() => Sta(() =>
    {
        var host = new FakeHost();
        var p = Panel(host);
        Assert.DoesNotContain(Tree(p).OfType<ButtonBase>(), b => AutomationProperties.GetAutomationId(b) == "page:tet" && b.Visibility == Visibility.Visible);
        host.Tet = true;
        host.Raise();
        p.UpdateLayout();
        Assert.False(Button(p, "wall:pink").IsEnabled);      // Tết has its own walls
        Assert.False(Button(p, "floor:tile").IsEnabled);
        Click(p, "page:tet");
        p.UpdateLayout();
        foreach (var k in Catalog.Tet) Click(p, "add:" + k.Kind);
        Assert.Equal(Catalog.Tet.Select(k => "add " + k.Kind), host.Log);
        Assert.DoesNotContain(Tree(p).OfType<ButtonBase>(), b => AutomationProperties.GetAutomationId(b) == "add:bed" && b.Visibility == Visibility.Visible);
        host.Tet = false;                                    // Tết ends while the page is open
        host.Raise();
        p.UpdateLayout();
        Assert.Equal(Visibility.Visible, Button(p, "add:bed").Visibility);
        Assert.True(Button(p, "wall:pink").IsEnabled);
    });

    [Fact]
    public void ClearNeedsASecondClick() => Sta(() =>
    {
        var host = new FakeHost();
        var p = Panel(host);
        Click(p, "clear");
        Assert.Empty(host.Log);
        Click(p, "clear");
        Assert.Equal(["clear"], host.Log);
        Click(p, "clear");
        Click(p, "add:bed");      // doing something else takes the question back
        Click(p, "clear");
        Assert.Equal(["clear", "add bed"], host.Log);
    });

    [Fact]
    public void CallIsOffWithoutMiri() => Sta(() =>
    {
        var host = new FakeHost { MiriHere = false };
        var p = Panel(host);
        Assert.False(Button(p, "call").IsEnabled);
        host.MiriHere = true;
        host.Raise();
        Assert.True(Button(p, "call").IsEnabled);
    });

    [Fact]
    public void TicksShowWhatTheHostSaysNotWhatWasClicked() => Sta(() =>
    {
        var host = new FakeHost { RefuseWallpaper = true };   // slideshow: the user said no
        var p = Panel(host);
        var before = Pixels(p, 3);
        Click(p, "wallpaper");
        p.UpdateLayout();
        Assert.Equal(["wallpaper False"], host.Log);
        Assert.True(before.SequenceEqual(Pixels(p, 3)));
    });

    private static uint[] Pixels(FrameworkElement e, int k)
    {
        var bmp = new RenderTargetBitmap(300 * k, 238 * k, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(e);
        if (Environment.GetEnvironmentVariable("MIRI_PANEL_OUT") is { } dir)
        {
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using var f = File.Create(Path.Combine(dir, $"panel-{k}.png"));
            enc.Save(f);
        }
        var px = new uint[bmp.PixelWidth * bmp.PixelHeight];
        bmp.CopyPixels(px, bmp.PixelWidth * 4, 0);
        return px;
    }

    /// <summary>Everything except the letters, the added Theme row and the added switch must be the drawing, pixel for pixel (a few may differ).</summary>
    [Fact]
    public void MatchesTheDrawing() => Sta(() =>
    {
        var p = Panel(new FakeHost());
        p.Highlight = "bed";          // the drawing shows the mouse over the bed
        p.UpdateLayout();
        var mine = Pixels(p, 3);
        using var s = File.OpenRead(Path.Combine(RepoRoot(), "docs", "house", "4-decorate-panel.png"));
        var png = new FormatConvertedBitmap(BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad), PixelFormats.Pbgra32, null, 0);
        Assert.Equal((900, 714), (png.PixelWidth, png.PixelHeight));
        var want = new uint[900 * 714];
        png.CopyPixels(want, 900 * 4, 0);

        var text = new List<Int32Rect>
        {
            new(20, 14, 320, 40), new(845, 14, 35, 40), new(20, 76, 340, 28), new(625, 76, 70, 28), new(625, 181, 70, 28),
            new(668, 300, 160, 120), new(690, 480, 120, 32), new(675, 553, 150, 28), new(624, 603, 250, 96), new(630, 429, 240, 30),
        };
        for (int n = 0; n < 16; n++) text.Add(new(24 + n % 4 * 144 + 8, 114 + n / 4 * 144 + 109, 114, 17));
        int bad = 0;
        var first = "";
        for (int y = 0; y < 714; y++)
            for (int x = 0; x < 900; x++)
            {
                if (mine[y * 900 + x] == want[y * 900 + x] || text.Any(r => x >= r.X && x < r.X + r.Width && y >= r.Y && y < r.Y + r.Height)) continue;
                if (bad++ < 12) first += $" ({x},{y}) {mine[y * 900 + x]:X8} not {want[y * 900 + x]:X8}";
            }
        Assert.True(bad <= 200, $"{bad} pixels differ:{first}");
    });

    [Fact]
    public void OtherSizesDrawToo() => Sta(() => { foreach (int k in new[] { 2, 4, 5 }) Pixels(Panel(new FakeHost(), k), k); });

    [Theory]
    [InlineData(1920, 1030, 1.25, 4)]
    [InlineData(1920, 1040, 1.0, 3)]
    [InlineData(1366, 728, 1.0, 3)]
    [InlineData(1280, 680, 1.0, 2)]
    [InlineData(3840, 2100, 2.0, 6)]
    [InlineData(800, 400, 1.0, 2)]
    public void PixelSizeFitsTheScreen(int workW, int workH, double dpi, int k) => Assert.Equal(k, DecoratePanel.PixelSize(workW, workH, dpi));

    [Fact]
    public void AddPutsANewThingInsideTheRoom()
    {
        var props = new List<PropState>();
        foreach (var k in Catalog.All)
            for (int i = 1; i <= Layout.MaxOfAKind; i++)
            {
                var p = Layout.Add(k.Kind, props, Room);
                Assert.NotNull(p);
                Assert.Same(p, props.Single(x => x.Id == p.Id));
                Assert.Equal(k.Kind, p.Kind);
                var at = (p.X, p.Y);
                Layout.Drop(p, props, Room);
                Assert.Equal(at, (p.X, p.Y));
                Assert.DoesNotContain(props, o => o != p && o.Kind == p.Kind && Math.Abs(o.X - p.X) < 9 && Math.Abs(o.Y - p.Y) < 9);   // not hidden exactly behind the last one
            }
        Assert.Null(Layout.Add("bed", props, Room));
        Assert.Null(Layout.Add("dragon", props, Room));
        props.RemoveAll(p => p.Id == "bed-2");
        Assert.Equal("bed-2", Layout.Add("bed", props, Room)!.Id);
    }

    [Fact]
    public void APutAwayThingComesBackToItsUsualPlace()
    {
        var props = Layout.Default(Room);
        var old = props.Single(p => p.Kind == "picture");
        props.Remove(old);
        var back = Layout.Add("picture", props, Room)!;
        Assert.Equal((old.Id, old.X, old.Y), (back.Id, back.X, back.Y));
        Assert.Equal(1, Layout.Add("plant", props, Room)!.Stage);
        Assert.True(props.FindIndex(p => p.Kind == "rug") < props.IndexOf(back));
        props.RemoveAll(p => p.Kind == "rug");
        Layout.Add("rug", props, Room);
        Assert.Equal("rug", props[0].Kind);   // rugs lie behind everything
    }

    [Fact]
    public void NewSettingsAreKeptAndCleaned()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var path = Path.Combine(dir, "house.json");
            var s = new HouseSettings();
            Assert.Equal((true, false, "auto"), (s.RoomWallpaper, s.Locked, s.Theme));
            (s.RoomWallpaper, s.Locked, s.Theme, s.Wall, s.Floor) = (false, true, "tet", "night", "rose");
            s.Save(path);
            var b = HouseSettings.Load(path);
            Assert.Equal((false, true, "tet", "night", "rose"), (b.RoomWallpaper, b.Locked, b.Theme, b.Wall, b.Floor));
            File.WriteAllText(path, """{"Wall":"plaid","Floor":null,"Theme":"halloween","Props":[null,{"Id":"bed-1","Kind":"bed"}]}""");
            b = HouseSettings.Load(path);
            Assert.Equal(("cream", "oak", "auto"), (b.Wall, b.Floor, b.Theme));
            Assert.Equal("bed-1", Assert.Single(b.Props!).Id);
        }
        finally { Directory.Delete(dir, true); }
    }

    private static string RepoRoot([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));
}
