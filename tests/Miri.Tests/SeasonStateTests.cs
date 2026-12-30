using Miri.Core;

namespace Miri.Tests;

// Contract (Design.md, Cycle 5), Miri.Core:
//   public sealed class SeasonState   // season.json; same safe write and .bak fallback as FileShelf (shared SafeFile helper)
//     static SeasonState Load(string path)            never throws
//     bool Open(int tetYear, int number, int ready)   true when envelope 1..ready is opened for the first time; saves
//     IReadOnlyList<int> Opened(int tetYear)          ascending
//     bool Once(int tetYear, string key)              true only the first time per year; saves
//   A newer year drops the older year's data; an older year than the stored one is refused (false / empty).
public sealed class SeasonStateTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "miri-season-" + Guid.NewGuid().ToString("N"));
    public SeasonStateTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }
    private string P => Path.Combine(_dir, "season.json");

    [Fact]
    public void OpensEachReadyEnvelopeOnceAndLate()
    {
        var s = SeasonState.Load(P);
        Assert.True(s.Open(2027, 3, 5));
        Assert.False(s.Open(2027, 3, 5));
        Assert.True(s.Open(2027, 1, 5));    // a missed one, later
        Assert.False(s.Open(2027, 6, 5));   // not ready yet
        Assert.False(s.Open(2027, 0, 5));
        Assert.False(s.Open(2027, -1, 5));
        Assert.Equal(new[] { 1, 3 }, s.Opened(2027));
        Assert.Equal(new[] { 1, 3 }, SeasonState.Load(P).Opened(2027));
    }

    [Fact]
    public void OnceIsOncePerYearAcrossRestarts()
    {
        var s = SeasonState.Load(P);
        Assert.True(s.Once(2027, "carp"));
        Assert.False(s.Once(2027, "carp"));
        Assert.True(s.Once(2027, "greeting"));
        Assert.False(SeasonState.Load(P).Once(2027, "carp"));
        Assert.True(s.Once(2028, "carp"));
    }

    [Fact]
    public void NewYearStartsFreshAndOldYearIsRefused()
    {
        var s = SeasonState.Load(P);
        s.Open(2027, 1, 14);
        Assert.True(s.Open(2028, 1, 1));
        Assert.Empty(s.Opened(2027));
        Assert.False(s.Open(2027, 2, 14));
        Assert.False(s.Once(2027, "x"));
        Assert.Equal(new[] { 1 }, s.Opened(2028));
    }

    [Fact]
    public void CorruptFileFallsBackToBakThenEmpty()
    {
        var s = SeasonState.Load(P);
        s.Open(2027, 1, 14);
        s.Open(2027, 2, 14);   // .bak = [1]
        File.WriteAllText(P, "{ nope");
        Assert.Equal(new[] { 1 }, SeasonState.Load(P).Opened(2027));
        File.WriteAllText(P, "x"); File.WriteAllText(P + ".bak", "x");
        Assert.Empty(SeasonState.Load(P).Opened(2027));
    }
}
