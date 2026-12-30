using System.Globalization;
using System.Text;
using Miri.Core;

namespace Miri.App;

/// <summary>Something she says at one place, between these hours, on these days (1-7).</summary>
internal sealed record ExtrasTip(string Kind, int Level, int FromHour, int ToHour, List<int> Days, ExtrasText Text);

/// <summary>Now and then, when nothing moves on: a line, or without words at one of these places (Dark: only at night).</summary>
internal sealed record ExtrasNudge(List<ExtrasText> Lines, List<string> Places, string? Dark = null);

/// <summary>For a few seconds on some nights: one of these views, and maybe a line afterwards.</summary>
internal sealed record ExtrasPeek(List<HouseView> Views, List<ExtrasText> After);

/// <summary>Fixed answers to messages about these things; Stop: she stops nudging.</summary>
internal sealed record ExtrasChat(List<string> About, List<string> Unless, List<ExtrasText> Answers, List<string> Stop, ExtrasText Stopped);

/// <summary>What she adds about where, or when, the next tip waits. When: by the hour it starts.</summary>
internal sealed record ExtrasNext(Dictionary<string, ExtrasText> Where, Dictionary<int, ExtrasText> When);

internal sealed record ExtrasHeard(int Step, int Level, string Kind);

/// <param name="Calm">Nobody talks with her, carries her or teases, and she isn't cross.</param>
/// <param name="ViewFree">The place for a peek can be seen.</param>
/// <param name="Near">She is close to it.</param>
/// <param name="CanGo">She has nothing to do, so she may walk somewhere or start talking.</param>
internal readonly record struct ExtrasMoment(uint IdleMs, bool Calm, bool Asleep = false, bool ViewFree = false, bool Near = false, bool CanGo = false);

/// <summary>Which tip now, a nudge today, a peek tonight: plain functions of the time and a random source.</summary>
internal static class ExtrasRules
{
    public const int WeekDays = 7, QuietDays = 14;

    /// <summary>A day begins at 5: an early morning still belongs to the night before.</summary>
    public static DateOnly Day(DateTime t) => DateOnly.FromDateTime(t.AddHours(-5));

    /// <summary>1 to 7 and round again, from the first day.</summary>
    public static int DayOfSeven(ExtrasState s, DateTime now)
    {
        int days = Day(now).DayNumber - (s.FirstDay ?? Day(now)).DayNumber;
        return (days % WeekDays + WeekDays) % WeekDays + 1;
    }

    public static bool InHours(int from, int to, int hour) => from <= to ? hour >= from && hour < to : hour >= from || hour < to;

    /// <summary>A week on the same part: its tips work at any time.</summary>
    public static bool Stuck(ExtrasState s, DateTime now) => s.Since is { } t && now - t >= TimeSpan.FromDays(WeekDays);

    // ------------------------------------------------------------------ tips

    private static bool Heard(ExtrasState s, ExtrasTip t) => s.Heard.Exists(h => h.Step == s.Step && h.Level == t.Level);

    /// <summary>What this tip's place and time give: itself, or for the last one the first that wasn't heard yet.</summary>
    private static ExtrasTip? Gives(IReadOnlyList<ExtrasTip> tips, ExtrasState s, ExtrasTip slot) =>
        slot.Level == tips.Max(t => t.Level) ? tips.Where(t => !Heard(s, t)).MinBy(t => t.Level) : Heard(s, slot) ? null : slot;

    private static bool IsTime(ExtrasTip t, ExtrasState s, DateTime now) =>
        InHours(t.FromHour, t.ToHour, now.Hour) && t.Days.Contains(DayOfSeven(s, now));

    /// <summary>The new tip she gives at this place now.</summary>
    public static ExtrasTip? Tip(IReadOnlyList<ExtrasTip> tips, ExtrasState s, string kind, DateTime now) =>
        s.LastTip == Day(now) ? null
        : tips.Where(t => t.Kind == kind && (Stuck(s, now) || IsTime(t, s, now))).Select(t => Gives(tips, s, t)).FirstOrDefault(t => t != null);

    /// <summary>Here, but not now.</summary>
    public static bool Later(IReadOnlyList<ExtrasTip> tips, ExtrasState s, string kind, DateTime now) =>
        Tip(tips, s, kind, now) == null && tips.Any(t => t.Kind == kind && Gives(tips, s, t) != null);

    /// <summary>Where and when the next new one waits, from tomorrow on.</summary>
    public static ExtrasTip? Next(IReadOnlyList<ExtrasTip> tips, ExtrasState s, DateTime now)
    {
        for (int d = 1; d <= WeekDays; d++)
            if (tips.FirstOrDefault(t => t.Days.Contains(DayOfSeven(s, now.AddDays(d))) && Gives(tips, s, t) != null) is { } next) return next;
        return null;
    }

    // ------------------------------------------------------------------ nudges

    /// <summary>May she nudge now? The caller looks for a calm moment.</summary>
    public static bool NudgeDue(ExtrasState s, DateTime now)
    {
        if (s.Since is not { } since || s.LastTip == Day(now)) return false;
        if (now - since < TimeSpan.FromDays(2)) return false;
        if (s.Step == 0 && Day(now).DayNumber - (s.FirstDay ?? Day(now)).DayNumber < 2) return false;
        if (s.QuietUntil is { } quiet && now < quiet && quiet <= now.AddDays(QuietDays)) return false;   // further away: the clock was set back
        if (s.NextNudge is { } next && now < next && next <= now.AddDays(4)) return false;
        return !Close(s.LastPeek, now) && !Close(s.PeekAt, now);
    }

    private static bool Close(DateTime? a, DateTime now) => a is { } t && (t - now).Duration() < TimeSpan.FromHours(1);

    public static void Nudged(ExtrasState s, DateTime now, Random rng)
    {
        s.LastNudge = now;
        s.NextNudge = now.AddDays(2 + rng.NextDouble() * 1.75);   // the rest until day 4 is for finding a calm moment
    }

    /// <summary>One of count, never the same twice in a row.</summary>
    public static int Other(int count, int last, Random rng)
    {
        if (count < 2 || last < 0 || last >= count) return rng.Next(count);
        int n = rng.Next(count - 1);
        return n >= last ? n + 1 : n;
    }

    // ------------------------------------------------------------------ peeks

    /// <summary>Decides once a night: 1 in 3, but never more than 3 nights in a row without, and never the first night.</summary>
    public static void PlanNight(ExtrasState s, DateTime now, Random rng)
    {
        var night = Day(now);
        if (s.Night == night) return;
        s.Night = night;
        s.PeekAt = null;   // a night that found no moment doesn't count
        if (s.FirstDay is not { } first || night <= first) return;
        if (s.Blank < 3 && rng.NextDouble() >= 1 / 3.0)
        {
            s.Blank++;
            return;
        }
        var from = night.ToDateTime(new TimeOnly(19, 0));
        var to = night.AddDays(1).ToDateTime(new TimeOnly(4, 59));
        if (from < now) from = now;
        s.PeekAt = from < to ? from + rng.NextDouble() * (to - from) : now;
    }

    public static bool PeekDue(ExtrasState s, DateTime now) =>
        s.PeekAt is { } at && now >= at && s.Night == Day(now) && (now.Hour >= 19 || now.Hour < 5) && !Close(s.LastNudge, now);

    // ------------------------------------------------------------------ chat

    /// <summary>Lower case words without accents or punctuation, with one space around each.</summary>
    public static string Words(string text) => Apart(text.ToLowerInvariant().Replace('đ', 'd').Normalize(NormalizationForm.FormD));

    /// <summary>The same with the accents.</summary>
    public static string Accented(string text) => Apart(text.ToLowerInvariant().Normalize(NormalizationForm.FormC));

    private static string Apart(string text)
    {
        var sb = new StringBuilder(" ");
        foreach (char c in text)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark || c is '\'' or '’') continue;
            if (char.IsLetterOrDigit(c)) sb.Append(c);
            else if (sb[^1] != ' ') sb.Append(' ');
        }
        if (sb[^1] != ' ') sb.Append(' ');
        return sb.ToString();
    }

    public static bool Has(string words, List<string> any) => any.Exists(a => words.Contains(Words(a)));
}

// What she says and does around the parts, once a second.
internal sealed partial class Extras
{
    private const double InPlace = 10, Again = 8;   // seconds

    private readonly Func<double> _seconds = seconds ?? (() => Environment.TickCount64 / 1000.0);   // real ones: a test clock may run faster
    private readonly Random _rng = rng ?? Random.Shared;
    private ExtrasChat? _chat;
    private ExtrasNext? _more;
    private double _atSince, _saidAt = double.NegativeInfinity, _peekUntil;
    private bool _done;             // said or shown something on this visit
    private string? _wordless;      // where she goes only for a nudge
    private ExtrasMoment _moment;
    private HouseView? _peek;
    private bool _nearPeek, _look;
    private int _blankBefore;

    /// <summary>She says it by herself, in a bubble that closes again.</summary>
    public event Action<ExtrasText>? Said;
    /// <summary>A sign without words: here, but not now.</summary>
    public event Action? Sign;
    /// <summary>She goes to this kind of furniture and says nothing.</summary>
    public event Action<string>? Goes;
    /// <summary>Someone she heard: she looks up.</summary>
    public event Action? Looks;

    /// <summary>The user wants no nudges (a switch in the house).</summary>
    public bool NoNudges { get; set; }

    /// <summary>Furniture where she may have something to say.</summary>
    private IEnumerable<string> TipPlaces => (Now?.Tips ?? []).Select(t => t.Kind);

    /// <summary>The furniture a peek is at.</summary>
    public string? PeekPlace => Now?.Peek?.Views.FirstOrDefault()?.Kind;

    /// <summary>What was heard, for the back of each paper.</summary>
    public List<List<ExtrasText>> Backs
    {
        get
        {
            var backs = Papers.Select(_ => new List<ExtrasText>()).ToList();
            if (backs.Count == 0) return backs;
            foreach (var h in state.Heard.OrderBy(h => h.Step).ThenBy(h => h.Level))
            {
                if (h.Step > state.Step || h.Step >= _steps.Count || _steps[h.Step].Tips?.Find(t => t.Level == h.Level) is not { } tip) continue;
                int papers = _steps.Take(h.Step + 1).Count(s => s.Paper != null);
                backs[Math.Clamp(papers - 1, 0, backs.Count - 1)].Add(tip.Text);
            }
            return backs;
        }
    }

    private string? Place => _at == "seat" ? Now?.Scene.Seat?.Kind : _at;

    /// <summary>Once a second, after <see cref="Tick"/>.</summary>
    public void Talk(ExtrasMoment m)
    {
        _moment = m;
        if (Now is not { } s) return;
        var now = clock();
        if (state.Since is not { } since || since > now) { state.Since = now; save(); }   // new, or the clock was set back
        bool here = m.IdleMs < 60_000;

        if (_peek != null && _seconds() >= _peekUntil) EndPeek();
        else if (_peek != null && _look)   // a second later: it did start
        {
            _look = false;
            if (m is { Asleep: false, CanGo: true }) Looks?.Invoke();
        }
        if (s.Peek is { Views.Count: > 0 } peek && _peek == null)
        {
            var night = state.Night;
            int blank = state.Blank;
            ExtrasRules.PlanNight(state, now, _rng);
            if (state.Night != night)
            {
                _blankBefore = blank;
                save();
            }
            if (here && m.ViewFree && ExtrasRules.PeekDue(state, now)) StartPeek(peek, now, m);
        }

        if (here && m.Calm && s.Tips is { Count: > 0 } tips && Place is { } place && !_done && _seconds() - _atSince >= InPlace)
        {
            if (ExtrasRules.Tip(tips, state, place, now) is { } tip)
            {
                _done = true;
                state.Heard.Add(new ExtrasHeard(state.Step, tip.Level, place));
                state.LastTip = ExtrasRules.Day(now);
                save();
                Say(WithNext(tip.Text, ExtrasRules.Next(tips, state, now)));
            }
            else if (ExtrasRules.Later(tips, state, place, now))
            {
                _done = true;
                Sign?.Invoke();
            }
        }

        // 30 s without the mouse or a key: nobody is typing, but they were just here
        if (s.Nudge is { } nudge && !NoNudges && m is { Calm: true, CanGo: true, Asleep: false, IdleMs: >= 30_000 and < 90_000 } &&
            _peek == null && !_seat && !_view && ExtrasRules.NudgeDue(state, now)) Nudge(nudge, now);
    }

    private void Nudge(ExtrasNudge n, DateTime now)
    {
        bool dark = now.Hour is >= 19 or < 5;
        List<string> places = [.. n.Places, .. dark && n.Dark != null ? [n.Dark] : Array.Empty<string>()];
        ExtrasRules.Nudged(state, now, _rng);
        if (places.Count > 0 && (n.Lines.Count == 0 || _rng.Next(2) == 0))
        {
            save();
            _wordless = places[_rng.Next(places.Count)];
            Goes?.Invoke(_wordless);
            return;
        }
        if (n.Lines.Count == 0) return;
        state.NudgeLine = ExtrasRules.Other(n.Lines.Count, state.NudgeLine, _rng);
        save();
        Say(n.Lines[state.NudgeLine]);
    }

    private void Say(ExtrasText text)
    {
        _saidAt = _seconds();
        Said?.Invoke(text);
    }

    /// <summary>Where or when, never both.</summary>
    private ExtrasText WithNext(ExtrasText text, ExtrasTip? next)
    {
        if (next == null || _more == null) return text;
        var where = _more.Where.GetValueOrDefault(next.Kind);
        var when = _more.When.GetValueOrDefault(next.FromHour);
        var add = _rng.Next(2) == 0 ? where ?? when : when ?? where;
        return add == null ? text : new([.. text.Vi, .. add.Vi], [.. text.En, .. add.En]);
    }

    /// <summary>Stroked: at a place where she said something, she says it again.</summary>
    public void OnPetted()
    {
        if (Now?.Tips is not { } tips || Place is not { } place || !_moment.Calm || _seconds() - _saidAt < Again) return;
        if (state.Heard.FindLast(h => h.Step == state.Step && h.Kind == place) is { } h && tips.Find(t => t.Level == h.Level) is { } tip) Say(tip.Text);
    }

    /// <summary>A fixed answer, before anything else reads the message; null = nothing special.</summary>
    public ExtrasText? Answer(string text)
    {
        if (!Open || _chat is not { } chat || state.Step >= _steps.Count - 1 && Now?.Tips == null) return null;
        string words = ExtrasRules.Words(text);
        if (ExtrasRules.Has(words, chat.Stop))
        {
            state.QuietUntil = clock().AddDays(ExtrasRules.QuietDays);
            save();
            return chat.Stopped;
        }
        if (words.Length > 80 || chat.Answers.Count == 0 || !ExtrasRules.Has(words, chat.About) || ExtrasRules.Has(words, chat.Unless)) return null;
        return chat.Answers[_answer = ExtrasRules.Other(chat.Answers.Count, _answer, _rng)];
    }

    private int _answer = -1;

    // ------------------------------------------------------------------ peeks

    private void StartPeek(ExtrasPeek peek, DateTime now, ExtrasMoment m)
    {
        double seconds = 6.5 + _rng.NextDouble() * 3;   // 6 to 10 with the second between two ticks
        var view = peek.Views[_rng.Next(peek.Views.Count)];
        _peek = view with { StaySeconds = seconds / Math.Max(1, view.Stay.Count), Which = _rng.Next(1, 1000) };
        _peekUntil = _seconds() + seconds;
        _nearPeek = m.Near;
        _blankBefore = state.Blank;
        state.PeekAt = null;
        state.Blank = 0;
        state.LastPeek = now;
        save();
        _look = m.Near;
        Changed?.Invoke();
    }

    private void EndPeek()
    {
        _peek = null;
        Changed?.Invoke();
        if (_nearPeek && _moment is { Calm: true, Asleep: false } && Now?.Peek?.After is { Count: > 0 } lines && _rng.Next(2) == 0) Say(lines[_rng.Next(lines.Count)]);
    }

    /// <summary>The mouse was already there, or nothing could be seen: another moment tonight.</summary>
    private void NoPeek()
    {
        _peek = null;
        state.PeekAt = clock().AddMinutes(1);
        state.Blank = _blankBefore;
        state.LastPeek = null;
        save();
        Changed?.Invoke();
    }
}
