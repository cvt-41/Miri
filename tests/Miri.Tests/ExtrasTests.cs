using System.Text;
using System.Text.Json;
using Miri.App;
using Miri.Core;

namespace Miri.Tests;

/// <summary>The locked file and the steps, with a made-up pack (few rounds, or the tests would take minutes).</summary>
public class ExtrasTests
{
    private const int Fast = 1000;

    private static ExtrasText Text(string s) => new([s + " vi"], [s + " en"]);
    private static byte[] Layer(params ExtrasStep[] steps) => JsonSerializer.SerializeToUtf8Bytes(new ExtrasLayer([.. steps]));

    private static readonly HouseSeat Seat = new("box", 1, 2, "Sit");

    private static byte[] MadeUp(string second = "red") => ExtrasPack.Write(
    [
        ([""], Layer(new ExtrasStep(new(Seat: Seat), Sit: new("bowl", 10, 3)),
                     new ExtrasStep(new(Switches: "lamp"), Rule: new("lamp", Quiet: true), Paper: Text("one")))),
        ([second], Layer(new ExtrasStep(new(), Rule: new("tv", 3, With: new() { ["2"] = "tv" }), Paper: Text("two")))),
        (["1,2,3"], Layer(new ExtrasStep(new(Seat: Seat, View: new("window", [], ["x"], 1)), Wait: new(18, 5, 3, 20)))),
        (["helloyou", "xinchaodo"], Layer(new ExtrasStep(new(), Note: Text("end")))),
    ], Fast);

    private sealed class Sim
    {
        public DateTime Now = new(2027, 2, 6, 14, 0, 0);
        public readonly ExtrasState State;
        public readonly Extras E;
        public readonly List<string> Log = [];
        public int Saves;

        public Sim(ExtrasState? state = null, byte[]? pack = null)
        {
            State = state ?? new();
            E = new Extras(ExtrasPack.Read(pack ?? MadeUp())!, State, () => Saves++, () => Now);
            E.Missed += () => Log.Add("missed");
            E.Advanced += s => Log.Add("step" + State.Step + (s.Note == null ? "" : " note"));
            E.Cross += t => Log.Add("cross " + t.TotalMinutes);
        }

        public async Task<Sim> On() { await E.SetActive(true); return this; }
        public void Tick(bool here = true, bool chat = false) => E.Tick(here, chat);
        public void Pass(double minutes, bool chat = false) { Now = Now.AddMinutes(minutes); Tick(chat: chat); }
    }

    private static async Task<Sim> At(int step)
    {
        string[] words = ["red", "1,2,3", "helloyou"];
        return await new Sim(new ExtrasState { Step = step, Words = [.. words.Take(Math.Max(0, step - 1))], FirstDay = new(2027, 2, 6) }).On();
    }

    // ------------------------------------------------------------------ the file

    [Fact]
    public void OnlyTheRightWordsInTheRightOrderOpenALayer()
    {
        var p = ExtrasPack.Read(MadeUp())!;
        var k0 = p.TryKey(0, null, "")!;
        Assert.NotNull(p.Open(0, k0));
        Assert.Null(p.TryKey(1, k0, "Red"));
        Assert.Null(p.TryKey(1, null, "red"));   // the key before it is part of the lock
        var k1 = p.TryKey(1, k0, "red")!;
        Assert.Null(p.Open(1, k0));
        var k2 = p.TryKey(2, k1, "1,2,3")!;
        Assert.Equal(p.TryKey(3, k2, "helloyou"), p.TryKey(3, k2, "xinchaodo"));
        Assert.Null(p.TryKey(4, k2, "x"));
    }

    [Fact]
    public void ADamagedFileIsJustNotThere()
    {
        Assert.Null(ExtrasPack.Read(null));
        Assert.Null(ExtrasPack.Read([]));
        Assert.Null(ExtrasPack.Read(Encoding.UTF8.GetBytes("[]")));
        Assert.Null(ExtrasPack.Read(Encoding.UTF8.GetBytes("[null]")));
        Assert.Null(ExtrasPack.Read(Encoding.UTF8.GetBytes("[{\"Locks\":[null],\"Data\":\"\"}]")));
        Assert.Null(ExtrasPack.Read(MadeUp()[..200]));
    }

    [Fact]
    public void NothingInTheFileIsReadable()
    {
        string all = Encoding.UTF8.GetString(MadeUp());
        foreach (var w in new[] { "red", "bowl", "one", "helloyou", "Switches" }) Assert.DoesNotContain(w, all);
    }

    // ------------------------------------------------------------------ the steps

    [Fact]
    public async Task FromStartToEnd()
    {
        var s = await new Sim().On();
        Assert.Null(s.E.Scene!.Seat);
        s.Tick();
        Assert.Equal((Seat, "bowl", 0), (s.E.Scene!.Seat, s.E.Lead, s.E.Scene.Papers));
        s.E.OnArrived("seat");
        s.E.OnLeft();
        s.E.OnArrived("bowl");
        Assert.Equal((1, "lamp", 1), (s.E.Step, s.E.Scene!.Switches, s.E.Scene.Papers));
        Assert.Null(s.E.Lead);
        await s.E.OnTry("lamp", "blue");
        await s.E.OnTry("lamp", "red");
        Assert.Equal((2, 2), (s.E.Step, s.E.Papers.Count));
        await s.E.OnTry("tv", "1");
        s.E.OnArrived("tv");
        await s.E.OnTry("tv", "2");
        s.E.OnLeft();
        await s.E.OnTry("tv", "3");
        Assert.Equal(3, s.E.Step);
        s.Now = s.Now.Date.AddHours(20);
        s.Tick();
        Assert.False(s.E.Listening);
        s.E.OnArrived("seat");
        Assert.NotNull(s.E.Scene!.View);
        Assert.True(await s.E.OnWords("  Xin CHÀO, Đó! "));
        Assert.Equal(["step1", "step2", "step3", "cross 3", "step4 note"], s.Log);
        Assert.Null(s.E.Scene!.View);
        Assert.False(await s.E.OnWords("hello you"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task ARestartGoesOnWhereItWas(int step)
    {
        var s = await At(step);
        Assert.Equal((step, true), (s.E.Step, s.E.Open));
        var again = JsonSerializer.Deserialize<ExtrasState>(JsonSerializer.Serialize(s.State))!;
        Assert.Equal(step, (await new Sim(again).On()).E.Step);
    }

    [Fact]
    public async Task ANewPackWithOtherWordsGoesBackToWhatStillFits()
    {
        var s = await new Sim(new ExtrasState { Step = 3, Words = ["red", "1,2,3"] }, MadeUp("green")).On();
        Assert.Equal((1, 0), (s.E.Step, s.State.Words.Count));
        await s.E.OnTry("lamp", "green");
        Assert.Equal(2, s.E.Step);
    }

    [Fact]
    public async Task ItSleepsWhenTheRoomDoesntFit()
    {
        var s = await At(1);
        await s.E.SetActive(false);
        Assert.Null(s.E.Scene);
        Assert.Empty(s.E.Papers);
        await s.E.OnTry("lamp", "red");
        s.Tick();
        Assert.Equal(1, s.E.Step);
        await s.E.SetActive(true);
        await s.E.OnTry("lamp", "red");
        Assert.Equal(2, s.E.Step);
    }

    // ------------------------------------------------------------------ her seat

    [Fact]
    public async Task OnceADayFirstThenAgainAndAgain()
    {
        var s = await At(0);
        s.Tick(here: false);
        Assert.Null(s.E.Lead);
        s.Tick();
        s.E.OnArrived("seat");
        s.Pass(9.9);
        Assert.NotNull(s.E.Lead);
        s.Pass(0.2);
        Assert.Null(s.E.Lead);
        s.Pass(300);
        Assert.Null(s.E.Lead);              // once today
        s.Pass(24 * 60);
        Assert.NotNull(s.E.Lead);           // day 2
        s.E.OnArrived("seat");
        s.Pass(11);
        s.Pass(3 * 24 * 60);                // day 5: always
        s.E.OnArrived("seat");
        s.Pass(11);
        Assert.Null(s.E.Lead);
        s.Pass(1);
        Assert.NotNull(s.E.Lead);
        Assert.Equal(0, s.E.Step);
    }

    [Fact]
    public async Task OnlyComingFromTheSeatCounts()
    {
        var s = await At(0);
        s.E.OnArrived("bowl");
        s.Tick();
        s.E.OnArrived("bowl");
        s.E.OnArrived("seat");
        s.E.OnArrived("bed");
        Assert.Equal(0, s.E.Step);
        s.E.OnArrived("bowl");
        Assert.Equal(1, s.E.Step);
    }

    // ------------------------------------------------------------------ tries

    [Fact]
    public async Task WrongTriesCostNothing()
    {
        var s = await At(2);
        foreach (var v in new[] { "3", "1", "2", "3" }) await s.E.OnTry("tv", v);   // 2 without her doesn't count
        Assert.Equal((2, "missed"), (s.E.Step, string.Join(' ', s.Log)));
        s.E.OnArrived("tv");
        foreach (var v in new[] { "1", "2", "2", "3" }) await s.E.OnTry("tv", v);   // staying on it isn't a second one
        Assert.Equal(3, s.E.Step);
    }

    [Fact]
    public async Task TriesFromElsewhereAreIgnored()
    {
        var s = await At(1);
        await s.E.OnTry("tv", "red");
        await s.E.OnTry("lamp", null);
        await s.E.OnTry("lamp", new string('x', 5000));
        await s.E.OnTry("lamp", "blue");
        Assert.Equal(1, s.E.Step);
        Assert.Empty(s.Log);                // quiet
    }

    [Fact]
    public async Task ManyTriesAtOnceMoveOnOnlyOnce()
    {
        var s = await At(1);
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => s.E.OnTry("lamp", "red")));
        Assert.Equal((2, 1), (s.E.Step, s.State.Words.Count));
    }

    // ------------------------------------------------------------------ waiting

    [Fact]
    public async Task SomeMinutesThenAgainLater()
    {
        var s = await At(3);
        s.Tick();
        Assert.Null(s.E.Lead);              // 14:00
        Assert.False(await s.E.OnWords("hello you"));
        s.Now = s.Now.Date.AddHours(18);
        s.Tick();
        Assert.Equal("", s.E.Lead);
        s.E.OnArrived("seat");
        s.E.OnArrived("seat");              // put down elsewhere and back: she isn't cross again
        s.Pass(3.1, chat: true);
        Assert.True(s.E.Listening);         // still talking
        s.Tick();
        Assert.False(s.E.Listening);
        s.Pass(10);
        Assert.Null(s.E.Lead);
        s.Pass(11);
        Assert.NotNull(s.E.Lead);
        s.E.OnArrived("seat");
        s.E.Shoo();
        Assert.False(s.E.Listening);
        Assert.False(await s.E.OnWords("hello you"));
        Assert.Equal(["cross 3", "cross 3"], s.Log);
    }

    [Theory]
    [InlineData(4, 59, true)]
    [InlineData(5, 0, false)]
    [InlineData(17, 59, false)]
    [InlineData(0, 0, true)]
    public async Task OnlyInItsHours(int h, int m, bool there)
    {
        var s = await At(3);
        s.Now = s.Now.Date.AddHours(h).AddMinutes(m);
        s.Tick();
        Assert.Equal(there, s.E.Lead != null);
    }

    [Fact]
    public async Task AClockSetBackStopsNothing()
    {
        var s = await At(3);
        s.Now = s.Now.Date.AddHours(20);
        s.Tick();
        s.E.OnArrived("seat");
        s.Now = s.Now.AddYears(-1);
        s.Tick();
        Assert.False(s.E.Listening);
        s.Now = s.Now.AddYears(-1);
        s.Tick();
        Assert.NotNull(s.E.Lead);
        var t = await At(0);
        t.Now = t.Now.AddYears(-1);
        t.Tick();
        Assert.NotNull(t.E.Lead);
    }

    [Theory]
    [InlineData("Đi đâu đó?", "didaudo")]
    [InlineData("ĐI ĐÂU  ĐÓ", "didaudo")]
    [InlineData("...!", "")]
    public void PlainWords(string text, string plain) => Assert.Equal(plain, Extras.Plain(text));

    [Fact]
    public void ABrokenStateStartsAgainFromTheBackup()
    {
        string path = Path.Combine(Path.GetTempPath(), $"extras-{Guid.NewGuid():N}.json");
        try
        {
            new ExtrasState { Step = 1 }.Save(path);
            new ExtrasState { Step = 2 }.Save(path);
            Assert.Equal(2, ExtrasState.Load(path).Step);
            File.WriteAllText(path, "{oops");
            Assert.Equal(1, ExtrasState.Load(path).Step);
        }
        finally { foreach (var f in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(path) + "*")) File.Delete(f); }
    }
}
