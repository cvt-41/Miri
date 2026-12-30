using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Windows;
using Miri.App;
using Miri.Brain;
using Miri.Core;
using Miri.Home;
using Miri.Pet;
using Rectangle = System.Drawing.Rectangle;

namespace Miri.Tests;

/// <summary>A made-up pack entry with names and pictures.</summary>
public class VisitorTests
{
    private const double Dt = 1 / 32.0, S = 76.8;
    private static readonly Rect Work = new(0, 0, 1536, 824);

    // ------------------------------------------------------------------ coming in

    [Fact]
    public void ClimbsUpWhereTheWindowIsThenHopsDown()
    {
        var b = new PetBehaviour { Size = S };
        var log = new List<string>();
        b.Arrived += id => log.Add("+" + id);
        b.Left += id => log.Add("-" + id);
        b.Appear(new Visit("w", 600, 400, null, PetAnimation.Climb, PetAnimation.Sit, 1.05, 4));
        var seen = new List<PetAnimation>();
        for (double t = 0; t < 12; t += Dt)
        {
            var a = b.Tick(Dt, [new Floor(IntPtr.Zero, 824, 0, 1536)], Work, 5000, new Point(-999, -999)).Anim;
            if (seen.LastOrDefault((PetAnimation)(-1)) != a) seen.Add(a);
            if (t < 5) Assert.Equal((600, 400), (b.X, b.FeetY));
        }
        Assert.Equal([PetAnimation.Climb, PetAnimation.Sit, PetAnimation.Fall, PetAnimation.Crouch, PetAnimation.Sit], seen.Take(5));
        Assert.Equal(824, b.FeetY);
        Assert.Equal(["+w", "-w"], log);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WalksInFromTheSide(bool right)
    {
        var b = new PetBehaviour { Size = S };
        b.WalkIn(Work, right);
        Assert.True(right ? b.X >= Work.Right : b.X <= Work.Left - S);
        double last = b.X;
        for (double t = 0; t < 1; t += Dt)
        {
            var (a, mirrored) = b.Tick(Dt, [new Floor(IntPtr.Zero, 824, 0, 1536)], Work, 5000, new Point(-999, -999));
            Assert.Equal((PetAnimation.Walk, right), (a, mirrored));
            Assert.InRange(Math.Abs(b.X - last), 0.1, 10);   // no jump at the edge
            last = b.X;
        }
        for (double t = 0; t < 2; t += Dt) b.Tick(Dt, [new Floor(IntPtr.Zero, 824, 0, 1536)], Work, 5000, new Point(-999, -999));
        Assert.Equal((PetState.Sitting, 824), (b.State, b.FeetY));
        Assert.InRange(b.X, 0, 1536 - S);
    }

    [Fact]
    public void ComesFromASideWithoutAnotherScreen()
    {
        var main = new Rectangle(0, 0, 1920, 1080);
        Rectangle left = new(-1920, 0, 1920, 1080), right = new(1920, 200, 1280, 1024), above = new(0, -1080, 1920, 1080);
        Assert.False(Visitor.Side([], main));
        Assert.False(Visitor.Side([right, above], main));
        Assert.True(Visitor.Side([left], main));
        Assert.Null(Visitor.Side([left, right], main));
    }

    [Fact]
    public void AnOpenWindowHasNoBarInItsLowerHalf()
    {
        foreach (var tet in new[] { false, true })
        {
            var shut = PropSprite.Load(tet ? "window_night_1" : "window_day", tet);
            var open = SceneRules.Opened(shut.Pixels, shut.W);
            for (int y = 36; y < 60; y++)
                for (int x = 37; x <= 41; x++) Assert.NotEqual(0xFFD9A877u, open[y * shut.W + x]);
            Assert.Equal(shut.Pixels[..(36 * shut.W)], open[..(36 * shut.W)]);
            Assert.Equal(shut.Pixels[(60 * shut.W)..], open[(60 * shut.W)..]);
        }
        Assert.True(HouseProtocol.TryRead(HouseProtocol.Write(new HouseMessage(HouseProtocol.Opening, Id: "window-1")), out var m));
        Assert.Equal("window-1", m.Id);
    }

    // ------------------------------------------------------------------ a scene

    [Fact]
    public void BeatsComeOneAfterTheOther()
    {
        double now = 0;
        var log = new List<string>();
        bool there = false;
        var scene = new ExtrasScene(
        [
            new("her", Pose: "a", Wait: 2),
            new("him", Go: "other", Side: 1, Pose: "b", Wait: 1),
            new("him", Go: "window", Pose: "c"),       // can't: goes on at once
            new("her", Go: "other", Side: 2, Pose: "d"),   // never gets there
        ], b => { log.Add($"{now} go"); return b.Go != "window"; }, _ => there, b => log.Add($"{now} {b.Pose}"), () => now);
        for (; now < 40; now++)
        {
            there = now is >= 5 and < 6;
            if (!scene.Tick()) break;
        }
        Assert.Equal(["0 a", "2 go", "5 b", "6 go", "6 c", "6 go", "18 d"], log);
        Assert.Equal(18, now);
    }

    // ------------------------------------------------------------------ messages that begin with a name

    private static readonly ExtrasVisitor Someone = new("Đốm", ["đốm", "anh đốm"], "Bạn là Đốm.", "You are Đốm.", "{}", [], [], [new("him", Go: "arrive")]);
    private static byte[] Layer(ExtrasLayer l) => JsonSerializer.SerializeToUtf8Bytes(l);
    private static readonly byte[] Pack = ExtrasPack.Write(
    [
        ([""], Layer(new([new(new(), Rule: new("lamp"))]))),
        (["red"], Layer(new([new(new())], Visitor: Someone))),
    ], 1000);

    private static Extras New(ExtrasState state) => new(ExtrasPack.Read(Pack)!, state, () => { }, () => new DateTime(2027, 5, 1, 12, 0, 0));

    [Fact]
    public async Task IsThereOnlyAfterTheLastPart()
    {
        var state = new ExtrasState();
        var e = New(state);
        await e.SetActive(false);
        Assert.Null(e.Visitor);
        await e.SetActive(true);
        Assert.Null(e.Visitor);
        await e.OnTry("lamp", "blue");
        Assert.Null(e.Visitor);
        ExtrasVisitor? atOnce = null;
        e.Advanced += _ => atOnce = e.Visitor;
        await e.OnTry("lamp", "red");
        Assert.Equal("Đốm", atOnce?.Name);
        await e.SetActive(false);
        Assert.NotNull(e.Visitor);
    }

    [Fact]
    public async Task IsThereInAnyRoomAfterARestart()
    {
        var e = New(new ExtrasState { Step = 1, Words = ["red"] });
        await e.SetActive(false);
        Assert.Equal("Đốm", e.Visitor?.Name);
        Assert.False(e.Open);          // nothing else of it shows
        Assert.Null(e.Scene);

        var cheat = New(new ExtrasState { Step = 1, Words = ["wrong"] });
        await cheat.SetActive(false);
        Assert.Null(cheat.Visitor);
    }

    [Theory]
    [InlineData("Đốm ơi, mấy giờ rồi?", true)]
    [InlineData("dom: hello", true)]
    [InlineData("Anh Đốm, giúp mình với", true)]
    [InlineData("đốm", true)]
    [InlineData("Miri, Đốm đâu?", false)]
    [InlineData("domain names", false)]
    [InlineData("", false)]
    public void OnlyAMessageThatBeginsWithTheName(string text, bool meant) =>
        Assert.Equal(meant, new Guest(null!, Someone).IsMeant(text));

    [Theory]
    [InlineData("Spot, hello", true, "hello")]
    [InlineData("spot", true, "spot")]
    [InlineData("Spot: what's 2+2?", true, "what's 2+2?")]
    [InlineData("Hey Spot what's up", true, "what's up")]
    [InlineData("spot the difference", false, null)]
    [InlineData("Spot ơi, mấy giờ rồi?", true, "ơi, mấy giờ rồi?")]
    [InlineData("Đốm ơi", true, "ơi")]
    public void TheEnglishNameWorksTooButNotAsAnEverydayWord(string text, bool meant, string? rest)
    {
        var guest = new Guest(null!, Someone with { Names = ["đốm", "hey spot"], NameEn = "Spot" });
        Assert.Equal(meant, guest.IsMeant(text));
        if (rest != null) Assert.Equal(rest, guest.Without(text));
        Assert.Equal(("Spot", "Đốm"), (guest.Who.NameIn(true), guest.Who.NameIn(false)));
        Assert.Equal("Đốm", Someone.NameIn(true));   // no other name
    }

    [Theory]
    [InlineData("Đốm, open Notepad please", "open Notepad please")]
    [InlineData("anh Đốm: what's 2+2?", "what's 2+2?")]
    [InlineData("Đốm", "Đốm")]
    [InlineData("hello there", "hello there")]
    public void TheNameIsNotPartOfTheQuestion(string text, string rest) => Assert.Equal(rest, new Guest(null!, Someone).Without(text));

    // ------------------------------------------------------------------ chat

    private sealed class Events : IMiriEvents
    {
        public readonly StringBuilder Said = new();
        public void OnToken(string text) { lock (Said) Said.Append(text); }
        public void OnMood(PetMood mood) { }
        public void OnPointAt(Rectangle screenBounds) { }
        public void OnStatus(string text) { }
    }

    [Fact]
    public async Task AnswersAsSomeoneElseFromTheSameModel()
    {
        var asked = new ConcurrentQueue<JsonElement>();
        int port = Random.Shared.Next(20000, 40000);
        using var web = new HttpListener();
        web.Prefixes.Add($"http://127.0.0.1:{port}/");
        web.Start();
        _ = Task.Run(async () =>
        {
            while (true)
            {
                HttpListenerContext c;
                try { c = await web.GetContextAsync(); } catch { return; }
                string body = await new StreamReader(c.Request.InputStream).ReadToEndAsync();
                string answer = c.Request.Url!.AbsolutePath switch
                {
                    "/api/tags" => """{"models":[{"name":"one"},{"name":"two"}]}""",
                    "/api/chat" => """{"model":"one","message":{"content":"Dạ."},"done":true}""" + "\n",
                    _ => """{"models":[]}""",
                };
                if (c.Request.Url.AbsolutePath == "/api/chat") asked.Enqueue(JsonDocument.Parse(body).RootElement);
                c.Response.OutputStream.Write(Encoding.UTF8.GetBytes(answer));
                c.Response.Close();
            }
        });
        var events = new Events();
        using var brain = new MiriBrain(new MiriSettings { OllamaUrl = $"http://127.0.0.1:{port}", ChatModel = "one" }, null!, null!, null!, events, Path.GetTempPath());

        await brain.HandleAsync("Đốm ơi, chào anh", "You are Đốm.", CancellationToken.None);
        await brain.HandleAsync("Đốm, open Notepad", "You are Đốm.", CancellationToken.None);

        Assert.Equal("Dạ.Dạ.", events.Said.ToString().Replace("\n", ""));
        Assert.Equal(2, asked.Count);          // one question each: nothing is routed to a tool or another model
        Assert.All(asked, a => Assert.Equal("one", a.GetProperty("model").GetString()));
        string Text(int n, int m) => asked.ElementAt(n).GetProperty("messages")[m].GetProperty("content").GetString()!;
        Assert.StartsWith("You are Đốm.", Text(0, 0));
        Assert.DoesNotContain("You are Miri", asked.ElementAt(0).ToString());
        Assert.Equal("Dạ.", Text(1, 2));       // remembers what was said before
        Assert.Equal(OllamaChatOptions.SharedNumCtx, asked.ElementAt(0).GetProperty("options").GetProperty("num_ctx").GetInt32());   // or Ollama loads it again
    }

    // ------------------------------------------------------------------ half an hour in the room

    private sealed class Pet
    {
        public readonly PetBehaviour B = new() { Size = S, FeetY = 824 };
        public readonly HouseMind Mind;
        public readonly Dictionary<string, int> Used = [];
        public double Still, LongestStill, LastX;

        public Pet(double x, Rect work, Func<double> clock, int seed)
        {
            B.X = x;
            Mind = new HouseMind(s => B.Visit(Visit.From(s, work, S, 1.25), work), B.EndVisit, (dx, dy) => B.CarryVisit(dx / 1.25, dy / 1.25), clock, new Random(seed));
            B.Arrived += id => { Used[id] = Used.GetValueOrDefault(id) + 1; Mind.OnArrived(id); };
            B.Left += Mind.OnLeft;
        }
    }

    /// <summary>Everything in the default room, for 30 minutes: nobody stands still for long, and no piece is used twice at a time.</summary>
    [Theory]
    [InlineData(1920, 0)]
    [InlineData(1920, 1)]      // a window to climb over, and it moves away
    [InlineData(2560, 0)]
    public void BothWalkAroundForHalfAnHour(int screen, int windows)
    {
        double now = 0, right = screen / 1.25;
        var work = new Rect(0, 0, right, 824);
        var room = new Room(screen, 1080, 1030, 3);
        var spots = Layout.Spots(Layout.Default(room), room, _ => true);
        Assert.True(spots.Count > 8);
        Pet her = new(300, work, () => now, 1), him = new(900, work, () => now, 2);
        her.Mind.OnSpots(spots);
        him.Mind.OnSpots(spots);
        int next = 1;
        for (; now < 30 * 60; now += Dt)
        {
            List<Floor> floors = [new(IntPtr.Zero, 824, 0, right)];
            if (windows > 0 && now % 600 < 400) floors.Add(new Floor(7, 500, 200, 1000));
            foreach (var c in new[] { her, him })
            {
                c.B.Tick(Dt, floors, work, 5000, new Point(-999, -999));
                Assert.InRange(c.B.X, -1, right - S + 1);
                Assert.InRange(c.B.FeetY, 0, 825);
                c.Still = Math.Abs(c.B.X - c.LastX) > 0.1 ? 0 : c.Still + Dt;
                c.LongestStill = Math.Max(c.LongestStill, c.Still);
                c.LastX = c.B.X;
            }
            if (now < next) continue;
            next++;
            foreach (var (c, other) in new[] { (her, him), (him, her) })
            {
                c.Mind.Taken = other.Mind.Prop;
                bool free = c.B.State is PetState.Sitting or PetState.Walking;
                c.Mind.Tick(new PetNow(c.B.Visiting, free, free || c.B.Visiting != null, true, 5000));
            }
            Assert.True(her.Mind.Prop == null || her.Mind.Prop != him.Mind.Prop, $"both at {her.Mind.Prop} after {now:0} s");
        }
        foreach (var c in new[] { her, him })
        {
            Assert.True(c.Used.Values.Sum() >= 15, $"only {c.Used.Values.Sum()} visits");
            Assert.True(c.Used.Count >= 6, "only " + string.Join(", ", c.Used.Keys));
            Assert.True(c.LongestStill < 150, $"{c.LongestStill:0} s in one place");
        }
    }

    [Fact]
    public void NobodyIsSentToFurnitureThatIsTaken()
    {
        double now = 0;
        var went = new List<string>();
        HouseSpot bed = new("bed", "bed", "bed", 100, 1000, null, "Sleep", null, 40, 0, true, false), box = bed with { Id = "box", Prop = "box", Kind = "box" };
        var mind = new HouseMind(s => { went.Add(s.Id); return true; }, _ => { }, (_, _) => { }, () => now, new Random(3)) { Taken = "bed" };
        mind.OnSpots([bed, box]);
        for (; now < 100 && went.Count == 0; now++) mind.Tick(new PetNow(null, true, true, true, 5000));
        Assert.Equal(["box"], went);
        mind.OnLeft("box");
        for (int i = 0; i < 100; i++, now++) mind.Tick(new PetNow(null, true, true, true, 95_000));
        Assert.Equal(["box"], went);                                  // not even at night
        Assert.Null(mind.DroppedOn(100 + 48, 1000, 96));
        mind.Taken = null;
        mind.Tick(new PetNow(null, true, true, true, 95_000));
        Assert.Equal(["box", "bed"], went);
    }

    // ------------------------------------------------------------------ pictures

    [Fact]
    public void ASheetFromMemoryIsTheSameAsFromAFile()
    {
        string dir = SpriteFactory.FindRepoSpriteDir(AppContext.BaseDirectory)!, png = Path.Combine(dir, "miri.png"), json = Path.Combine(dir, "miri.json");
        using var ms = new MemoryStream(File.ReadAllBytes(png));
        var a = SpriteFactory.Load(png, json);
        var b = SpriteFactory.Load(ms, File.ReadAllText(json), "x");
        foreach (var (kind, anim) in a.Animations)
            for (int f = 0; f < anim.Frames.Count; f++) Assert.Equal(anim.Frames[f].Pixels, b[kind].Frames[f].Pixels);

        // a pose shows its own picture, a normal animation ends it
        var pet = new PetController(a, 3);
        var pose = new SpriteAnimation("", [a[PetAnimation.Smug].Frames[0]], [400]);
        pet.Pose(pose, 5, left: true);
        typeof(PetController).GetMethod("Tick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(pet, [false]);
        // she starts in the air: whatever she shows then, it's a frame that exists
        Assert.NotNull(pet.CurrentFrame);
        pet.Play(PetAnimation.Happy, 1);
        pet.Sheet = b;
        Assert.Contains(pet.CurrentFrame, b.Animations.Values.SelectMany(x => x.Frames.Concat(x.MirroredFrames)));
    }
}
