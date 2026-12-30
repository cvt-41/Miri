using Miri.Core;

namespace Miri.Pet;

/// <summary>What the tick rate depends on.</summary>
public readonly record struct TickInputs(bool ScreenAway, PetState State, PetMood Mood, bool Playing, bool Dragging, int FastIntervalMs);

/// <summary>
/// How often the kitten ticks and how many ticks a frame stays up. Dispatcher timers end on the 15.6 ms
/// system tick, so a 20 ms interval is a steady 31.25 ms (32/s).
/// </summary>
public static class TickPolicy
{
    private const int AsleepIntervalMs = 250;
    private const int AwayIntervalMs = 500;   // locked or display off: nobody sees her

    /// <summary>Whole ticks a frame is shown for: the nearest count, no remainder carry.</summary>
    public static int FrameTicks(double durationMs, double tickMs) =>
        Math.Max(1, (int)Math.Round(durationMs / tickMs, MidpointRounding.AwayFromZero));

    /// <summary>A measured tick under 25 ms means this process runs a finer timer, where 33 ms is the steady choice.</summary>
    public static int FastIntervalMs(double avgTickMs) => avgTickMs < 25 ? 33 : 20;

    public static int IntervalMs(in TickInputs i)
    {
        if (i.ScreenAway) return AwayIntervalMs;
        if (i.State == PetState.Sleeping && i.Mood == PetMood.Idle && !i.Playing && !i.Dragging) return AsleepIntervalMs;
        return i.FastIntervalMs;
    }

    /// <summary>Largest time step: short after a stall while moving, long enough to keep time on the slow tick.</summary>
    public static double MaxDt(bool slow) => slow ? 0.6 : 0.1;
}
