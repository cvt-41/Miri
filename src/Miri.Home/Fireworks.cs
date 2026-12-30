using Miri.Core;

namespace Miri.Home;

internal sealed class FireworkShow(Room room, Random rng)
{
    public const int Max = 6;
    public const int Size = 23;
    private const double DurationMs = 60_000;
    private const double FrameMs = 250;

    private sealed class Burst(int x, int y)
    {
        public int X { get; } = x;
        public int Y { get; } = y;
        public double AgeMs { get; set; }
    }

    private readonly Room _room = room;
    private readonly Random _rng = rng;
    private readonly List<Burst> _bursts = new(Max);
    private double _elapsed;
    private double _nextSpawnMs;

    public bool Done => _elapsed >= DurationMs && _bursts.Count == 0;

    public List<(int X, int Y, int Frame)> Step(double ms)
    {
        if (Done) return [];
        if (ms < 0) ms = 0;

        _elapsed += ms;
        for (int i = _bursts.Count - 1; i >= 0; i--)
        {
            _bursts[i].AgeMs += ms;
            if (_bursts[i].AgeMs >= 4 * FrameMs) _bursts.RemoveAt(i);
        }

        _nextSpawnMs -= ms;
        int scale = Math.Max(1, _room.Scale);
        int sizePx = Size * scale;
        int maxX = _room.W - sizePx;
        int maxY = _room.Floor - 81 * scale - sizePx;

        while (_elapsed < DurationMs && _bursts.Count < Max && _nextSpawnMs <= 0 && maxX >= 0 && maxY >= 0)
        {
            int bx = 0, by = 0;
            for (int attempt = 0; attempt < 6; attempt++)
            {
                bx = _rng.Next(0, maxX + 1);
                by = _rng.Next(0, maxY + 1);
                bool clear = true;
                foreach (var b in _bursts)
                {
                    if (Math.Abs(bx - b.X) < sizePx && Math.Abs(by - b.Y) < sizePx)
                    {
                        clear = false;
                        break;
                    }
                }
                if (clear) break;
            }

            _bursts.Add(new Burst(bx, by));
            int interval = _bursts.Count < 3 ? _rng.Next(80, 180) : _rng.Next(130, 280);
            _nextSpawnMs = _nextSpawnMs < -500 ? interval : _nextSpawnMs + interval;
        }

        if (Done) return [];
        var list = new List<(int X, int Y, int Frame)>(_bursts.Count);
        foreach (var b in _bursts)
            list.Add((b.X, b.Y, Math.Clamp((int)(b.AgeMs / FrameMs), 0, 3)));
        return list;
    }

    public static TimeSpan? Wait(DateTime now)
    {
        if (SeasonCalendar.IsGiaoThua(now)) return TimeSpan.Zero;
        var nextMidnight = now.Date.AddDays(1);
        return SeasonCalendar.IsGiaoThua(nextMidnight) ? nextMidnight - now : null;
    }
}
