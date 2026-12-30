using Miri.Core;

namespace Miri.Tests;

// Contract (Design.md, Cycle 2 task 5):
//   public sealed class LogFile {
//     LogFile(string path, long maxBytes, TimeSpan perKeyWindow, int maxLinesPerMinute, Func<DateTime> clock);
//     void Write(string key, string text);   // one line per call that passes the limits; never throws
//   }
//   Same key again inside perKeyWindow: dropped and counted; the next allowed line for that key contains "(repeated N×)".
//   At most maxLinesPerMinute lines per clock minute. Over maxBytes: the file is moved to path + ".1" and a new file starts.
public sealed class LogFileTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "miri-tests-" + Guid.NewGuid().ToString("N"));
    private DateTime _now = new(2026, 12, 5, 10, 0, 0);

    public LogFileTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private string P => Path.Combine(_dir, "errors.log");
    private LogFile Make(long max = 1_000_000, int perMinute = 20, int windowSec = 60) =>
        new(P, max, TimeSpan.FromSeconds(windowSec), perMinute, () => _now);
    private string[] Lines(string? path = null) =>
        File.Exists(path ?? P) ? File.ReadAllLines(path ?? P).Where(l => l.Length > 0).ToArray() : Array.Empty<string>();

    [Fact]
    public void SameKeyTwiceInWindowWritesOnce()
    {
        var log = Make();
        log.Write("Tick: NullReferenceException", "boom");
        _now = _now.AddSeconds(1);
        log.Write("Tick: NullReferenceException", "boom");
        Assert.Single(Lines());
    }

    [Fact]
    public void NextLineAfterWindowSaysHowManyWereDropped()
    {
        var log = Make();
        log.Write("k", "boom");
        _now = _now.AddSeconds(1);
        log.Write("k", "boom");
        _now = _now.AddSeconds(61);
        log.Write("k", "boom");
        var lines = Lines();
        Assert.Equal(2, lines.Length);
        Assert.Contains("(repeated 1×)", lines[1]);
    }

    [Fact]
    public void AClockSetBackDoesNotSilenceTheLog()
    {
        var log = Make(windowSec: 0);
        log.Write("", "one");
        _now = _now.AddHours(-1);
        log.Write("", "two");
        Assert.Equal(2, Lines().Length);
    }

    [Fact]
    public void DifferentKeysBothWritten()
    {
        var log = Make();
        log.Write("a", "one");
        log.Write("b", "two");
        Assert.Equal(2, Lines().Length);
    }

    [Fact]
    public void GlobalCapPerMinute()
    {
        var log = Make(perMinute: 20);
        for (int i = 0; i < 25; i++) log.Write("key" + i, "line " + i);
        Assert.Equal(20, Lines().Length);
    }

    [Fact]
    public void RotatesWhenOverCap()
    {
        var log = Make(max: 2_000, perMinute: int.MaxValue, windowSec: 0);
        for (int i = 0; i < 100; i++) log.Write("k" + i, new string('x', 100));
        Assert.True(File.Exists(P + ".1"));
        Assert.True(new FileInfo(P).Length <= 2_000 + 400);
    }

    [Fact]
    public async Task ParallelWritersDontThrowOrTear()
    {
        var log = Make(perMinute: int.MaxValue, windowSec: 0);
        await Task.WhenAll(Enumerable.Range(0, 4).Select(t => Task.Run(() =>
        {
            for (int i = 0; i < 50; i++) log.Write($"t{t}-{i}", $"writer {t} line {i}");
        })));
        var lines = Lines();
        Assert.Equal(200, lines.Length);
        Assert.All(lines, l => Assert.Matches(@"writer \d line \d+", l));
    }

    // Review fix 1: a flood of changing first lines must not grow the key table without bound.
    // Contract: internal int TrackedKeys { get; } (keys currently remembered), never above 1000.
    [Fact]
    public void FloodOfChangingKeysStaysBounded()
    {
        var log = Make(perMinute: 20);
        for (int i = 0; i < 5000; i++)
        {
            log.Write("Tick: error #" + i, "boom " + i);
            if (i % 32 == 0) _now = _now.AddSeconds(1);
        }
        Assert.InRange(log.TrackedKeys, 0, 1000);
        Assert.InRange(Lines().Length, 1, 20 * 4);   // ~157 s of flood: at most 20 lines per minute
    }
}
