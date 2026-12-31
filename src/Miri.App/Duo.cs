using Miri.Core;

namespace Miri.App;

/// <summary>When: null, "tet", "plain" (not Tet look), "night", "sulk", "fireworks". Kinds: furniture kinds, one of them must be visible (first match wins).</summary>
internal sealed record ExtrasPlay(string Id, List<ExtrasBeat> Beats, List<string>? Kinds = null, string? When = null, List<ExtrasBeat>? Again = null, int Times = 1, List<ExtrasBeat>? After = null);

/// <summary>Lines: by the moment they are for. Things: name -> frames (base64 PNG).</summary>
internal sealed record ExtrasDuo(List<ExtrasPlay> Plays, Dictionary<string, ExtrasText> Lines, Dictionary<string, List<string>> Things);

/// <summary>Do: "tidy","look","surprise","move","undo","calm","play","go","come","sit","sleep","wake","eat","tea","scene". Words: phrases; with "=" in front, the whole message. Verbs: if set, one of them stands right before the phrase.</summary>
internal sealed record ExtrasCommand(string Do, List<string> Words, List<string>? Verbs = null, string? Look = null);

/// <summary>Lines keys: "ask","ask-undo","done","no","locked","same","none","nothing" (nothing to undo),"where","tilted","calm","play","not-now","not-season","full", and the wishes from "go" on. Yes/No: button texts. Chat: a message with one of these is talk, not a command, unless the whole message is one.</summary>
internal sealed record ExtrasDecor(List<ExtrasCommand> Commands, Dictionary<string, List<string>> Kinds, Dictionary<string, List<string>> Ways, Dictionary<string, HouseLook> Looks, Dictionary<string, ExtrasText> Lines, ExtrasText Yes, ExtrasText No, List<string>? Chat = null);

/// <summary>Pure scheduling and choice logic for scenes. No WPF dependencies.</summary>
internal sealed class DuoDirector(Random rng, Func<double> clock)
{
    private const double CalmSeconds = 60 * 60;
    private const double SideCooldownSeconds = 60;

    private double _since = clock();
    private double _livelyWait = LivelyDelay(rng);
    private double _lastSide = double.NegativeInfinity;
    private int _count;

    public string? Last { get; private set; }

    public bool Due(string pace)
    {
        double elapsed = clock() - _since;
        return pace switch
        {
            "off" => false,
            "calm" => elapsed >= CalmSeconds,
            _ => elapsed >= _livelyWait,
        };
    }

    public ExtrasPlay? Pick(IReadOnlyList<ExtrasPlay> plays, Func<ExtrasPlay, bool> ready)
    {
        var choices = plays.Where(p => p.When is not ("sulk" or "fireworks") && p.Id != Last && ready(p)).ToList();
        return choices.Count == 0 ? null : choices[rng.Next(choices.Count)];
    }

    public bool Started(ExtrasPlay play)
    {
        _since = clock();
        _livelyWait = LivelyDelay(rng);
        Last = play.Id;
        _count++;
        return (_count & 1) == 1;
    }

    public bool SideBySide()
    {
        double now = clock();
        if (now - _lastSide < SideCooldownSeconds) return false;
        _lastSide = now;
        return true;
    }

    public static List<ExtrasBeat> Beats(ExtrasPlay play, Random rng, bool lines, ExtrasBeat? first = null)
    {
        var result = new List<ExtrasBeat>();
        if (first != null) result.Add(first);
        Add(result, play.Beats, lines);
        if (play.Again is { Count: > 0 } again && play.Times > 0)
        {
            int reps = rng.Next(1, play.Times + 1);
            for (int i = 0; i < reps; i++) Add(result, again, lines);
        }
        if (play.After is { Count: > 0 } after) Add(result, after, lines);
        return result;
    }

    private static void Add(List<ExtrasBeat> dst, List<ExtrasBeat> src, bool lines)
    {
        foreach (var beat in src)
            dst.Add(lines ? beat : beat with { Say = null });
    }

    private static double LivelyDelay(Random rng) => (10 + rng.NextDouble() * 15) * 60;
}

/// <summary>
/// Finds a command by its phrases. In a message with accents they must be right (lên isn't len); in one without any,
/// the phrases lose theirs too.
/// </summary>
internal static class DuoCommands
{
    private const int LongestGo = 8;
    private const int LongestWithoutWay = 5;   // words: more than that is talk about moving, not a wish without a direction

    public static (HouseArrange? What, string? Do, string? Line)? Read(ExtrasDecor decor, string text)
    {
        string words = ExtrasRules.Accented(text);
        Func<string, string> norm = words == ExtrasRules.Words(text) ? ExtrasRules.Words : ExtrasRules.Accented;
        bool Has(string phrase) => norm(phrase) is { Length: > 1 } p && (phrase[0] == '=' ? words == p : words.Contains(p, StringComparison.Ordinal));
        string? Longest(Dictionary<string, List<string>> map) =>
            map.SelectMany(m => m.Value.Where(Has).Select(p => (m.Key, norm(p).Length))).OrderByDescending(m => m.Length).FirstOrDefault().Key;

        if (decor.Chat?.Exists(Has) == true && !decor.Commands.Exists(c => c.Words.Exists(w => w.StartsWith('=') && Has(w)))) return null;
        foreach (var cmd in decor.Commands)
        {
            if (!(cmd.Verbs is { } verbs ? verbs.Exists(v => cmd.Words.Exists(w => Has(v + " " + w))) : cmd.Words.Exists(Has))) continue;
            switch (cmd.Do)
            {
                case "calm" or "play" or "come" or "sit" or "sleep" or "wake" or "eat" or "tea" or "scene":
                    return (null, cmd.Do, null);
                case "tidy" or "surprise" or "undo":
                    return (new HouseArrange(cmd.Do), null, null);
                case "look" when cmd.Look != null && decor.Looks.TryGetValue(cmd.Look, out var look):
                    return (new HouseArrange("look", Look: look), null, null);
                case "go" when words.Count(c => c == ' ') - 1 <= LongestGo && Longest(decor.Kinds) is { } place:
                    return (new HouseArrange("go", Kind: place), null, null);
                case "move" when Longest(decor.Kinds) is { } kind:
                    if (Longest(decor.Ways) is { } way) return (new HouseArrange("move", Kind: kind, Way: way), null, null);
                    if (words.Count(c => c == ' ') - 1 <= LongestWithoutWay) return (null, null, "where");
                    break;
            }
        }
        return null;
    }
}
