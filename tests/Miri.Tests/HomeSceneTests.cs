using Miri.Core;
using Miri.Home;

namespace Miri.Tests;

public class HomeSceneTests
{
    private static readonly Room Big = new(1920, 1080, 1030, 3);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(8, 0)]
    [InlineData(16.4, 0)]
    [InlineData(16.6, 1)]
    [InlineData(93, 5)]
    [InlineData(144, 8)]
    [InlineData(149.9, 8)]
    [InlineData(-5, 0)]
    [InlineData(400, 8)]
    public void TheNearestLamp(double x, int lamp) => Assert.Equal(lamp, SceneRules.LampAt(x));

    [Theory]
    [InlineData(50, 50, 0)]
    [InlineData(0, 50, 10)]
    [InlineData(113, 124, 5)]
    public void FromTheMouseToAWindow(double x, double y, double want) => Assert.Equal(want, SceneRules.Distance(x, y, 10, 20, 100, 100), 3);

    [Fact]
    public void StringsCountFromTheLeftOrFromTheTop()
    {
        PropState S(string id, double x, double y) => new() { Id = id, Kind = "lights", X = x, Y = y };
        Assert.Equal(["a", "b"], SceneRules.InOrder([S("b", 1100, 190), S("a", 650, 200)], Big).Select(p => p.Id));
        Assert.Equal(["a", "b"], SceneRules.InOrder([S("b", 640, 320), S("a", 660, 200)], Big).Select(p => p.Id));   // below, a little to the left
        var on = new bool[9];
        var off = new bool[9];
        on[1] = true;
        Assert.Equal("2", SceneRules.Lit([on, off]));
        Assert.Equal("11", SceneRules.Lit([off, on]));
        Assert.Equal("2,11", SceneRules.Lit([on, on]));
        Assert.Equal("", SceneRules.Lit([off, off]));
    }

    [Fact]
    public void ThePicturesGoRound()
    {
        var seen = new List<int> { 3 };
        for (int i = 0; i < 4; i++) seen.Add(SceneRules.Turn(seen[^1], 4));
        Assert.Equal([3, 4, 1, 2, 3], seen);
    }

    [Fact]
    public void ClicksAreCountedInOrder()
    {
        var taps = new List<(string, int)>();
        foreach (var k in "lamp lamp box lamp".Split(' ')) SceneRules.Tap(taps, k);
        Assert.Equal("lamp2,box1,lamp1", SceneRules.Taps(taps));
        for (int i = 0; i < 500; i++) SceneRules.Tap(taps, i % 2 == 0 ? "box" : "lamp");
        for (int i = 0; i < 500; i++) SceneRules.Tap(taps, taps[^1].Item1);
        Assert.Equal((20, 99), (taps.Count, taps[^1].Item2));   // never without end
        Assert.True(SceneRules.Taps(taps).Length < 200);
    }

    [Fact]
    public void ASceneSurvivesThePipe()
    {
        var scene = new HouseScene(["tv", "tv"], new("tv", 1, 2, "Sit"), "lights", new("tv", 7, 14, 2, 3, ["a", "b"], new() { [2] = "c" }),
            new(["lamp"], 10), new("window", ["x"], ["y"], 2), 2, "box");
        Assert.True(HouseProtocol.TryRead(HouseProtocol.Write(new HouseMessage(HouseProtocol.Progress, Scene: scene)), out var m));
        Assert.Equal(("c", "lamp", 2, "y"), (m.Scene!.Dial!.WithHer![2], m.Scene.Taps!.Kinds[0], m.Scene.Papers, m.Scene.View!.Stay[0]));
        Assert.True(HouseProtocol.TryRead(HouseProtocol.Write(new HouseMessage(HouseProtocol.Try, Id: "tv", Text: "3")), out m));
        Assert.Equal(("tv", "3"), (m.Id, m.Text));
        Assert.True(HouseProtocol.TryRead("{\"Type\":\"progress\"}", out m));
        Assert.Null(m.Scene);
    }

    [Fact]
    public void WhatHappensOutsideGoesOnBehindAView()
    {
        Assert.Equal([9u, 5u, 3u], SceneRules.Through([1, 5, 3], [1, 2, 3], [9, 8, 3]));
        Assert.Equal([1u, 5u], SceneRules.Through([1, 5], [1, 2, 3], [9, 8, 3]));   // another size: as it is
    }

    [Fact]
    public void TheChimeIsAShortWave()
    {
        var wave = Chime.Wave(440);
        Assert.Equal(44 + 22050, wave.Length);
        Assert.Equal(wave.Length - 8, BitConverter.ToInt32(wave, 4));
    }
}
