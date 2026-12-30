using Miri.Core;

namespace Miri.Tests;

// Contract (Design.md, Cycle 2 task 8):
//   static MiriSettings Load(string path); void Save(string path);
//   Save: write a temp file, then replace (old file kept as path + ".bak"). Thread-safe.
//   Load: on a parse error, copy the bad file to "settings.corrupt-yyyyMMdd-HHmmss.json" in the same folder,
//   then try path + ".bak", then defaults. Never throws.
public sealed class SettingsFileTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "miri-tests-" + Guid.NewGuid().ToString("N"));
    public SettingsFileTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }
    private string P => Path.Combine(_dir, "settings.json");

    [Fact]
    public void RoundTrip()
    {
        new MiriSettings { Scale = 5, Mischief = false }.Save(P);
        var s = MiriSettings.Load(P);
        Assert.Equal(5, s.Scale);
        Assert.False(s.Mischief);
    }

    [Fact]
    public void CorruptFileGivesDefaultsAndKeepsACopy()
    {
        File.WriteAllText(P, "{ \"Scale\": 5, oops");
        var s = MiriSettings.Load(P);
        Assert.Equal(new MiriSettings().Scale, s.Scale);
        Assert.NotEmpty(Directory.GetFiles(_dir, "settings.corrupt-*.json"));
    }

    [Fact]
    public void CorruptFileFallsBackToBackup()
    {
        new MiriSettings { Scale = 4 }.Save(P);
        new MiriSettings { Scale = 5 }.Save(P);   // the Scale=4 file becomes .bak
        Assert.True(File.Exists(P + ".bak"));
        File.WriteAllText(P, "not json");
        Assert.Equal(4, MiriSettings.Load(P).Scale);
    }

    [Fact]
    public void MissingFileGivesDefaults() => Assert.Equal(new MiriSettings().Scale, MiriSettings.Load(P).Scale);

    [Fact]
    public async Task ParallelSavesAlwaysLeaveAValidFile()
    {
        await Task.WhenAll(Enumerable.Range(0, 2).Select(t => Task.Run(() =>
        {
            for (int i = 0; i < 50; i++) new MiriSettings { Scale = 2 + t }.Save(P);
        })));
        Assert.Empty(Directory.GetFiles(_dir, "settings.corrupt-*.json"));
        Assert.InRange(MiriSettings.Load(P).Scale, 2, 3);
    }
}
