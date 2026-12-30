using System.Runtime.CompilerServices;
using Miri.Core;

namespace Miri.Tests;

internal static class TestData
{
    public static readonly string Dir = Path.Combine(Path.GetTempPath(), "miri-tests-data");

    /// <summary>Before any test: Miri's data folder is a temp folder, so tests never touch the real logs.</summary>
    [ModuleInitializer]
    internal static void UseTempDataDir() => Environment.SetEnvironmentVariable("MIRI_DATA_DIR", Dir);
}

public class HouseTests
{
    private static readonly HouseSpot Bed = new("bed-1", "bed", "bed", 100.5, 900, 896, "Sleep", null, 40, 0, true, false);

    [Fact]
    public void MessageSurvivesWriteAndRead()
    {
        var line = HouseProtocol.Write(new HouseMessage(HouseProtocol.Spots, [Bed, Bed with { Id = "Tết", Clip = null, Then = "Happy" }]));
        Assert.DoesNotContain('\n', line);
        Assert.True(HouseProtocol.TryRead(line, out var m));
        Assert.Equal("spots", m.Type);
        Assert.Equal([Bed, Bed with { Id = "Tết", Clip = null, Then = "Happy" }], m.Spots!);
    }

    [Theory]
    [InlineData("call")]
    [InlineData("use")]
    [InlineData("leave")]
    [InlineData("quit")]
    [InlineData("theme")]
    public void KnownTypesAreRead(string type)
    {
        Assert.True(HouseProtocol.TryRead(HouseProtocol.Write(new HouseMessage(type, Id: "tet")), out var m));
        Assert.Equal((type, "tet"), (m.Type, m.Id));
    }

    [Theory]
    [InlineData("""{"Type":"from-the-future","Id":"x"}""")]
    [InlineData("""{"Id":"x"}""")]
    [InlineData("""{"Type":"spots","Spots":"oops"}""")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("not json")]
    [InlineData("")]
    [InlineData(null)]
    public void OtherLinesAreSkipped(string? line) => Assert.False(HouseProtocol.TryRead(line, out _));

    [Fact]
    public void UnknownFieldsAreIgnored() =>
        Assert.True(HouseProtocol.TryRead("""{"Type":"call","Id":"bed-1","New":1}""", out _));

#if DEBUG
    [Fact]
    public void DevDataDirMovesDataAndRenamesPipe()
    {
        Assert.Equal(TestData.Dir, MiriSettings.DataDir);
        Assert.Equal("Miri.House.Dev", HouseProtocol.PipeName);
    }

    [Fact]
    public void ClockCanBeMovedSpedUpAndReset()
    {
        int changed = 0;
        void Count() => changed++;
        HouseClock.Changed += Count;
        try
        {
            HouseClock.Set(TimeSpan.FromDays(3), 0);
            var stopped = HouseClock.Now;
            Assert.InRange(stopped - DateTime.Now, TimeSpan.FromDays(3) - TimeSpan.FromSeconds(5), TimeSpan.FromDays(3));
            Thread.Sleep(30);
            Assert.Equal(stopped, HouseClock.Now);

            HouseClock.Set(TimeSpan.Zero, 36_000);   // 100 ms = one hour
            Thread.Sleep(100);
            Assert.True(HouseClock.Now - DateTime.Now > TimeSpan.FromMinutes(50));

            HouseClock.Reset();
            Assert.InRange(HouseClock.Now - DateTime.Now, TimeSpan.FromSeconds(-1), TimeSpan.FromSeconds(1));
            Assert.Equal(3, changed);
        }
        finally { HouseClock.Changed -= Count; HouseClock.Reset(); }
    }
#endif
}
