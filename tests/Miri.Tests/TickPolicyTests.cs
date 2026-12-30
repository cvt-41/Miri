using Miri.Core;
using Miri.Pet;

namespace Miri.Tests;

// Contract (Design.md, Cycle 2 tasks 1+2):
//   public static class TickPolicy {
//     int FrameTicks(double durationMs, double tickMs);   // max(1, round(duration / tick)), no carry
//     int FastIntervalMs(double avgTickMs);               // 33 when the measured average tick < 25 ms, else 20
//     int IntervalMs(in TickInputs i);                    // 500 screen away; 250 asleep+idle mood+not playing/dragging; else i.FastIntervalMs
//     double MaxDt(bool slow);                            // 0.1 fast, 0.6 slow
//   }
//   public readonly record struct TickInputs(bool ScreenAway, PetState State, PetMood Mood, bool Playing, bool Dragging, int FastIntervalMs);
public class TickPolicyTests
{
    [Theory]
    [InlineData(67, 31.25, 2)]
    [InlineData(100, 31.25, 3)]
    [InlineData(750, 250, 3)]
    [InlineData(500, 250, 2)]
    [InlineData(10, 31.25, 1)]   // never zero ticks
    [InlineData(0, 31.25, 1)]
    public void FrameTicksRoundsToWholeTicks(double durationMs, double tickMs, int expected) =>
        Assert.Equal(expected, TickPolicy.FrameTicks(durationMs, tickMs));

    [Theory]
    [InlineData(31.25, 20)]
    [InlineData(46.9, 20)]
    [InlineData(16.0, 33)]   // the process already runs a finer timer: 33 ms is steady there
    public void FastIntervalDependsOnMeasuredTick(double avgTickMs, int expected) =>
        Assert.Equal(expected, TickPolicy.FastIntervalMs(avgTickMs));

    private static TickInputs In(bool away = false, PetState state = PetState.Sitting, PetMood mood = PetMood.Idle,
                                 bool playing = false, bool dragging = false) =>
        new(away, state, mood, playing, dragging, 20);

    [Fact] public void AsleepIsFourPerSecond() => Assert.Equal(250, TickPolicy.IntervalMs(In(state: PetState.Sleeping)));
    [Fact] public void ScreenAwayIsTwoPerSecond() => Assert.Equal(500, TickPolicy.IntervalMs(In(away: true)));
    [Fact] public void ScreenAwayWinsOverAsleep() => Assert.Equal(500, TickPolicy.IntervalMs(In(away: true, state: PetState.Sleeping)));
    [Fact] public void AwakeIsFast() => Assert.Equal(20, TickPolicy.IntervalMs(In(state: PetState.Sitting)));
    [Fact] public void WalkingIsFast() => Assert.Equal(20, TickPolicy.IntervalMs(In(state: PetState.Walking)));
    [Fact] public void PlayingIsFastEvenIfSleeping() => Assert.Equal(20, TickPolicy.IntervalMs(In(state: PetState.Sleeping, playing: true)));
    [Fact] public void DraggingIsFastEvenIfSleeping() => Assert.Equal(20, TickPolicy.IntervalMs(In(state: PetState.Sleeping, dragging: true)));
    [Fact] public void BusyMoodIsFastEvenIfSleeping() => Assert.Equal(20, TickPolicy.IntervalMs(In(state: PetState.Sleeping, mood: PetMood.Thinking)));

    [Fact]
    public void NeverSlowerThanOneTickPerSecond()
    {
        foreach (var away in new[] { false, true })
        foreach (PetState s in Enum.GetValues<PetState>())
        foreach (PetMood m in Enum.GetValues<PetMood>())
        foreach (var playing in new[] { false, true })
        foreach (var dragging in new[] { false, true })
            Assert.InRange(TickPolicy.IntervalMs(new TickInputs(away, s, m, playing, dragging, 20)), 1, 1000);
    }

    [Fact] public void MaxDtFast() => Assert.Equal(0.1, TickPolicy.MaxDt(slow: false), 6);
    [Fact] public void MaxDtSlow() => Assert.Equal(0.6, TickPolicy.MaxDt(slow: true), 6);
}
