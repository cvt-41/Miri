using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using Miri.Core;

namespace Miri.App;

/// <summary>One part of the extras, as it stands in the pack.</summary>
/// <param name="Paper">Found when this part begins.</param>
/// <param name="Note">What she says when it begins.</param>
internal sealed record ExtrasStep(HouseScene Scene, ExtrasSit? Sit = null, ExtrasRule? Rule = null, ExtrasWait? Wait = null,
    ExtrasText? Paper = null, ExtrasText? Note = null, List<ExtrasTip>? Tips = null, ExtrasNudge? Nudge = null, ExtrasPeek? Peek = null);

internal sealed record ExtrasText(List<string> Vi, List<string> En);

/// <summary>She keeps to her seat: once a day on the first days, then again and again. Going to Lead from there ends it.</summary>
internal sealed record ExtrasSit(string Lead, double Minutes, int Days);

/// <summary>The last things reported by From must be right. With: ones that count only while she is at that furniture.</summary>
/// <param name="Quiet">Not even she reacts when it's not right yet.</param>
internal sealed record ExtrasRule(string From, int Last = 1, bool Quiet = false, Dictionary<string, string>? With = null);

/// <summary>Between these hours the seat and the view are there for some minutes, again after Every minutes.</summary>
internal sealed record ExtrasWait(int FromHour, int ToHour, double Minutes, double Every);

internal sealed record ExtrasLayer(List<ExtrasStep> Steps, ExtrasChat? Chat = null, ExtrasNext? Next = null, ExtrasVisitor? Visitor = null);

/// <summary>How far it is; no year in it, so it goes on next time.</summary>
internal sealed class ExtrasState
{
    public int Step { get; set; }
    /// <summary>The words that worked. The keys are made from them again, so a new pack doesn't lose anything.</summary>
    public List<string> Words { get; set; } = [];
    public DateOnly? FirstDay { get; set; }
    public DateOnly? LastSit { get; set; }
    /// <summary>When this part began.</summary>
    public DateTime? Since { get; set; }

    public List<ExtrasHeard> Heard { get; set; } = [];
    public DateOnly? LastTip { get; set; }

    public DateTime? LastNudge { get; set; }
    public DateTime? NextNudge { get; set; }
    public DateTime? QuietUntil { get; set; }
    public int NudgeLine { get; set; } = -1;

    /// <summary>The night that was decided on, and when in it.</summary>
    public DateOnly? Night { get; set; }
    public DateTime? PeekAt { get; set; }
    public DateTime? LastPeek { get; set; }
    /// <summary>Nights in a row without.</summary>
    public int Blank { get; set; }

    /// <summary>The opening scene has been shown.</summary>
    public bool Welcomed { get; set; }
    /// <summary>The day of the last finished small task.</summary>
    public DateOnly? LastHelp { get; set; }

    public static string DefaultPath => Path.Combine(MiriSettings.DataDir, "extras.json");

    public static ExtrasState Load(string path)
    {
        foreach (var file in new[] { path, path + ".bak" })
        {
            try
            {
                if (File.Exists(file) && JsonSerializer.Deserialize<ExtrasState>(File.ReadAllText(file)) is { Words: not null, Heard: not null } s) return s;
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { Logs.Error($"extras: {ex.GetType().Name}"); }
        }
        return new ExtrasState();
    }

    public void Save(string path)
    {
        try { SafeFile.WriteAllText(path, JsonSerializer.Serialize(this)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Logs.Error($"extras: {ex.GetType().Name}"); }
    }
}

/// <summary>Progress and checks. The rules come from the pack; this class only knows how to follow them. UI thread only.</summary>
internal sealed partial class Extras(ExtrasPack pack, ExtrasState state, Action save, Func<DateTime> clock, Func<double>? seconds = null, Random? rng = null)
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private readonly SemaphoreSlim _one = new(1, 1);   // one slow check at a time
    private readonly List<ExtrasStep> _steps = [];
    private readonly List<string> _last = [];
    private byte[]? _key;       // of the newest open layer
    private int _open;          // layers
    private bool _active, _seat, _seated, _view;
    private DateTime _until, _next;
    private string? _at;        // kind of furniture she is using

    /// <summary>Something in <see cref="Scene"/> changed.</summary>
    public event Action? Changed;
    /// <summary>A new part began.</summary>
    public event Action<ExtrasStep>? Advanced;
    /// <summary>That wasn't it.</summary>
    public event Action? Missed;
    /// <summary>She took her seat and is cross for this long.</summary>
    public event Action<TimeSpan>? Cross;

    private ExtrasVisitor? _visitor;
    /// <summary>The entry that belongs to the last part, in any room; null until then.</summary>
    public ExtrasVisitor? Visitor => _visitor != null && _open == pack.Count && state.Step >= _steps.Count - 1 ? _visitor : null;
    public bool Welcomed
    {
        get => state.Welcomed;
        set { state.Welcomed = value; save(); }
    }
    public DateOnly? LastHelp
    {
        get => state.LastHelp;
        set { state.LastHelp = value; save(); }
    }

    private ExtrasStep? Now => _active && state.Step < _steps.Count ? _steps[state.Step] : null;
    public bool Open => Now != null;
    public int Step => state.Step;

    public HouseScene? Scene => Now is not { } s ? null : s.Scene with
    {
        Seat = _seat ? s.Scene.Seat : null,
        View = _view ? s.Scene.View : _peek,
        Papers = Papers.Count,
    };

    /// <summary>The only furniture she can be called to from her seat ("" = none); null = no seat now.</summary>
    public string? Lead => _seat ? Now?.Sit?.Lead ?? "" : null;
    /// <summary>Furniture she can be put beside, and where she stays a little longer.</summary>
    public IReadOnlyCollection<string> Beside => [.. (Now?.Rule?.With?.Values ?? Enumerable.Empty<string>()).Concat(TipPlaces).Distinct()];
    public List<ExtrasText> Papers => _active ? [.. _steps.Take(state.Step + 1).Select(s => s.Paper).OfType<ExtrasText>()] : [];
    /// <summary>Something she is told now may matter.</summary>
    public bool Listening => _view && Now?.Wait != null;

    /// <summary>The room fits, or not any more.</summary>
    public async Task SetActive(bool on)
    {
        _active = on;
        Rest();
        if (on || (state.Words.Count > 0 && _open == 0))
        {
            await _one.WaitAsync();
            try { await OpenKnown(); }
            finally { _one.Release(); }
            if (_active != on) return;
            if (on && state.FirstDay == null)
            {
                state.FirstDay = ExtrasRules.Day(clock());
                save();
            }
        }
        Changed?.Invoke();
    }

    private async Task OpenKnown()
    {
        while (_open <= state.Words.Count && _open < pack.Count)
            if (!await OpenNext(_open == 0 ? "" : state.Words[_open - 1])) break;   // a pack with other words: go on from what still fits
        if (_open == 0) return;
        if (state.Words.Count > _open - 1) state.Words.RemoveRange(_open - 1, state.Words.Count - _open + 1);
        // a step beyond the words can't be; before the newest layer neither
        int least = _steps.Count - _newest;
        state.Step = Math.Clamp(state.Step, Math.Max(0, least), Math.Max(0, _steps.Count - 1));
    }

    private int _newest;   // steps in the newest layer

    private async Task<bool> OpenNext(string words)
    {
        int n = _open;
        var before = _key;
        var found = await Task.Run(() =>
        {
            if (pack.TryKey(n, before, words) is not { } key || pack.Open(n, key) is not { } data) return default;
            try { return (key, layer: JsonSerializer.Deserialize<ExtrasLayer>(data, Json)); }
            catch (JsonException) { return default; }
        });
        if (found.layer?.Steps is not { Count: > 0 } steps) return false;
        _key = found.key;
        _open = n + 1;
        _newest = steps.Count;
        _steps.AddRange(steps);
        _chat ??= found.layer.Chat;
        _more ??= found.layer.Next;
        _visitor ??= found.layer.Visitor;
        return true;
    }

    private void Rest()
    {
        _seat = _seated = _view = false;
        _until = _next = default;
        _peek = null;
        _done = false;
        _wordless = null;
        _last.Clear();
    }

    private void Next()
    {
        state.Step++;
        state.Since = clock();
        Rest();
        save();
        Changed?.Invoke();
        if (Now is { } s) Advanced?.Invoke(s);
    }

    /// <returns>True when these were the right words.</returns>
    private async Task<bool> Check(string words)
    {
        int step = state.Step;
        await _one.WaitAsync();
        try
        {
            if (state.Step != step || Now == null || step != _steps.Count - 1 || !await OpenNext(words)) return false;
        }
        finally { _one.Release(); }
        state.Words.Add(words);
        Next();
        return true;
    }

    /// <summary>The house reports what the user did.</summary>
    public async Task OnTry(string? from, string? value)
    {
        if (Now?.Rule is not { } r || r.From != from || string.IsNullOrEmpty(value) || value.Length > 200) return;
        if (r.With != null && r.With.TryGetValue(value, out var kind) && _at != kind) return;
        if (r.Last > 1 && _last.Count > 0 && _last[^1] == value) return;   // still the same one
        _last.Add(value);
        if (_last.Count > r.Last) _last.RemoveAt(0);
        if (_last.Count < r.Last) return;
        if (!await Check(string.Join(',', _last)) && !r.Quiet && Now?.Rule == r) Missed?.Invoke();
    }

    /// <summary>What the user told her. Never says why not.</summary>
    public async Task<bool> OnWords(string text) =>
        Listening && Plain(text) is { Length: > 0 and <= 100 } words && await Check(words);

    /// <summary>Lower case letters and digits only: no accents, spaces or punctuation.</summary>
    internal static string Plain(string text)
    {
        var sb = new StringBuilder();
        foreach (char c in text.ToLowerInvariant().Replace('đ', 'd').Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && char.IsLetterOrDigit(c)) sb.Append(c);
        return sb.ToString();
    }

    public void OnArrived(string? kind)
    {
        _at = kind;
        _atSince = _seconds();
        _done = kind != null && kind == _wordless;
        _wordless = null;
        if (Now is not { } s) return;
        if (kind == "seat" && _seat)
        {
            if (_seated) return;
            _seated = true;
            if (s.Sit is { } sit)
            {
                _until = clock().AddMinutes(sit.Minutes);
                state.LastSit = ExtrasRules.Day(clock());
                save();
            }
            else if (s.Wait is { } wait)
            {
                _until = clock().AddMinutes(wait.Minutes);
                _view = true;
                Cross?.Invoke(TimeSpan.FromMinutes(wait.Minutes));
                Changed?.Invoke();
            }
        }
        else if (_seated && kind != null && kind == s.Sit?.Lead) Next();
    }

    public void OnLeft() => _at = null;

    /// <summary>The user came too close to what is in the view: gone until next time. <paramref name="seen"/>: false = it didn't even start.</summary>
    public void Shoo(bool seen = true)
    {
        if (_peek != null && seen) EndPeek();
        else if (_peek != null) NoPeek();
        else if (_view && seen) EndWait();
    }

    private void EndWait()
    {
        _seat = _seated = _view = false;
        _next = clock().AddMinutes(Now?.Wait?.Every ?? 0);
        Changed?.Invoke();
    }

    /// <summary>Once a second.</summary>
    /// <param name="userHere">Someone is at the PC to see it.</param>
    /// <param name="chatting">Nothing ends in the middle of a sentence.</param>
    public void Tick(bool userHere, bool chatting)
    {
        if (Now is not { } s) return;
        var now = clock();
        if (s.Sit is { } sit)
        {
            if (!_seat)
            {
                var today = ExtrasRules.Day(now);
                bool early = today.DayNumber - (state.FirstDay ?? today).DayNumber < sit.Days;
                if (userHere && (early ? state.LastSit != today : now >= _next || _next > now.AddMinutes(1))) Take();
            }
            else if (_seated && Over(now, sit.Minutes))
            {
                _seat = _seated = false;
                _next = now.AddSeconds(30);
                Changed?.Invoke();
            }
        }
        else if (s.Wait is { } wait)
        {
            bool time = ExtrasRules.InHours(wait.FromHour, wait.ToHour, now.Hour);
            if (!_seat)
            {
                if (time && userHere && (now >= _next || _next > now.AddMinutes(wait.Every))) Take();
            }
            else if (!chatting && (!time || (_seated && Over(now, wait.Minutes)))) EndWait();
        }
    }

    private void Take()
    {
        _seat = true;
        _seated = false;
        Changed?.Invoke();
    }

    /// <summary>Also when the PC's clock was set back.</summary>
    private bool Over(DateTime now, double minutes) => now >= _until || _until > now.AddMinutes(minutes);
}
