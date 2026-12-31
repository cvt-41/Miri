namespace Miri.Pet;

/// <summary>When a pet goes to bed although you are at the PC: at night, or for a nap you asked for.</summary>
public sealed class Rest(Func<DateTime> now, Func<double> clock)
{
    /// <summary>Seconds up after someone needed it, and after the start.</summary>
    public const double UpSeconds = 5 * 60;
    public const double NapSeconds = 30 * 60;

    private double _upUntil = clock() + UpSeconds, _napUntil = double.NegativeInfinity;

    public static bool IsNight(DateTime t) => t.Hour is >= 22 or < 6;

    /// <summary>Up now, also from a nap.</summary>
    public void StayUp()
    {
        _upUntil = clock() + UpSeconds;
        _napUntil = double.NegativeInfinity;
    }

    public void Nap()
    {
        _upUntil = double.NegativeInfinity;
        _napUntil = clock() + NapSeconds;
    }

    /// <param name="busy">Someone chats, plays or carries it: not now. A nap that was asked for starts afterwards.</param>
    public bool Due(bool busy)
    {
        bool nap = clock() < _napUntil;
        if (busy && !nap) StayUp();
        return !busy && (nap || IsNight(now()) && clock() >= _upUntil);
    }
}
