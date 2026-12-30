namespace Miri.Core;

public sealed record TetInfo(
    DateOnly Mung1,
    DateOnly OngTao,
    int DaysLeft,
    int SundaysLeft,
    bool Countdown,
    bool Outfit,
    int EnvelopesReady,
    bool CalmDays,
    bool OngTaoDay,
    bool Greeting);

/// <summary>Vietnamese Tết calendar helpers for 2027–2036. All methods are pure.</summary>
public static class SeasonCalendar
{
    // Literal table from Ho Ngoc Duc's algorithm at UTC+7: .NET only has the Chinese calendar, which is a day late for Vietnam in 2030.
    private static readonly (DateOnly Mung1, DateOnly OngTao)[] Table =
    {
        (new(2027, 2, 6),  new(2027, 1, 30)),
        (new(2028, 1, 26), new(2028, 1, 19)),
        (new(2029, 2, 13), new(2029, 2, 6)),
        (new(2030, 2, 2),  new(2030, 1, 26)),
        (new(2031, 1, 23), new(2031, 1, 16)),
        (new(2032, 2, 11), new(2032, 2, 4)),
        (new(2033, 1, 31), new(2033, 1, 23)),
        (new(2034, 2, 19), new(2034, 2, 11)),
        (new(2035, 2, 8),  new(2035, 1, 31)),
        (new(2036, 1, 28), new(2036, 1, 20)),
    };

    /// <summary>Returns Tết info for <paramref name="local"/> when inside mùng 1 − 60 .. mùng 1 + 14; otherwise null.</summary>
    public static TetInfo? Tet(DateTime local)
    {
        var today = DateOnly.FromDateTime(local);
        foreach (var (mung1, ongTao) in Table)
        {
            int offset = today.DayNumber - mung1.DayNumber;
            if (offset is < -60 or > 14) continue;
            return new TetInfo(
                Mung1: mung1,
                OngTao: ongTao,
                DaysLeft: Math.Max(0, -offset),
                SundaysLeft: SundaysBetween(today, mung1),
                Countdown: offset < 0,
                Outfit: today >= ongTao && offset <= 6,
                // Envelopes always start on T-7, even when tháng Chạp has 30 days (ông Táo is T-8).
                EnvelopesReady: Math.Clamp(offset + 8, 0, 14),
                CalmDays: offset is >= 0 and <= 2,
                OngTaoDay: today == ongTao,
                Greeting: offset is >= 0 and <= 6);
        }
        return null;
    }

    /// <summary>Returns true during the first minute (00:00:00–00:00:59) of mùng 1.</summary>
    public static bool IsGiaoThua(DateTime local)
    {
        if (local.Hour != 0 || local.Minute != 0) return false;
        var today = DateOnly.FromDateTime(local);
        foreach (var (mung1, _) in Table)
            if (mung1 == today) return true;
        return false;
    }

    /// <summary>Returns the next mùng 1 on or after <paramref name="local"/>, or null past the table.</summary>
    public static DateOnly? NextTet(DateTime local)
    {
        var today = DateOnly.FromDateTime(local);
        foreach (var (mung1, _) in Table)
            if (mung1 >= today) return mung1;
        return null;
    }

    /// <summary>Counts Sundays strictly after <paramref name="from"/> and strictly before <paramref name="to"/>.</summary>
    public static int SundaysBetween(DateOnly from, DateOnly to)
    {
        if (to.DayNumber - from.DayNumber <= 1) return 0;
        var first = from.AddDays(1);
        var last = to.AddDays(-1);
        int offset = (7 - (int)first.DayOfWeek) % 7;
        int firstSunday = first.DayNumber + offset;
        return firstSunday > last.DayNumber ? 0 : (last.DayNumber - firstSunday) / 7 + 1;
    }

    public static bool DefaultOn(string culture, string uiCulture, string timeZoneId) =>
        culture?.StartsWith("vi", StringComparison.OrdinalIgnoreCase) == true ||
        uiCulture?.StartsWith("vi", StringComparison.OrdinalIgnoreCase) == true ||
        string.Equals(timeZoneId, "SE Asia Standard Time", StringComparison.OrdinalIgnoreCase);
}
