namespace Miri.Core;

/// <summary>
/// The one place both apps ask for the time, so days and nights can be tested in minutes.
/// Each process has its own. In Release it is always the real time: the test part isn't compiled in.
/// </summary>
public static class HouseClock
{
#if DEBUG
    private sealed record Test(DateTime From, TimeSpan Offset, double Speed);
    private static volatile Test? _test;

    /// <summary>The test clock was set or reset (raised on the caller's thread).</summary>
    public static event Action? Changed;

    public static DateTime Now
    {
        get
        {
            var real = DateTime.Now;
            return _test is { } t ? t.From + t.Offset + (real - t.From) * t.Speed : real;
        }
    }

    /// <summary>Starts at the real time plus <paramref name="offset"/> and runs <paramref name="speed"/> times as fast (0 = stopped).</summary>
    public static void Set(TimeSpan offset, double speed = 1)
    {
        if (!double.IsFinite(speed) || speed < 0) throw new ArgumentOutOfRangeException(nameof(speed));
        _test = new Test(DateTime.Now, offset, speed);
        Changed?.Invoke();
    }

    /// <summary>Back to the real time.</summary>
    public static void Reset()
    {
        _test = null;
        Changed?.Invoke();
    }
#else
    /// <summary>Never raised in Release.</summary>
    public static event Action? Changed { add { } remove { } }

    public static DateTime Now => DateTime.Now;
#endif
}
