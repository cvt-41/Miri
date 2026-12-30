using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Miri.Core;

public sealed record ScrollChoice(string Phrase, string? For);

/// <summary>Tết envelope wishes, notes and can-chi year names backed by embedded tet-text.json.</summary>
public static class TetText
{
    private static readonly string[] Stems = ["Giáp", "Ất", "Bính", "Đinh", "Mậu", "Kỷ", "Canh", "Tân", "Nhâm", "Quý"];
    private static readonly string[] Branches = ["Tý", "Sửu", "Dần", "Mão", "Thìn", "Tỵ", "Ngọ", "Mùi", "Thân", "Dậu", "Tuất", "Hợi"];

    internal static readonly Lazy<TextData> Data = new(Load);

    /// <summary>Returns the wish text and optional sticker key for envelope 1..14.</summary>
    public static (string Wish, string? Sticker) Envelope(int number, int tetYear, bool vietnamese)
    {
        var envelopes = Data.Value.Envelopes;
        if (number < 1 || number > envelopes.Length)
            throw new ArgumentOutOfRangeException(nameof(number), $"Envelope must be between 1 and {envelopes.Length}.");

        var entry = envelopes[number - 1];
        var template = vietnamese ? entry.Vi : entry.En;
        var wish = template.Replace("{year}", YearName(tetYear), StringComparison.Ordinal);
        return (wish, entry.Sticker);
    }

    public static string Note(string key, bool vietnamese)
    {
        var entry = Data.Value.Notes[key];
        return vietnamese ? entry.Vi : entry.En;
    }

    /// <summary>Computes the Vietnamese can-chi name for a year (e.g. 2027 -&gt; "Đinh Mùi").</summary>
    public static string YearName(int year)
    {
        var stem = ((year - 4) % 10 + 10) % 10;
        var branch = ((year - 4) % 12 + 12) % 12;
        return $"{Stems[stem]} {Branches[branch]}";
    }

    private static TextData Load()
    {
        using var stream = typeof(TetText).Assembly.GetManifestResourceStream("tet-text.json")
            ?? throw new InvalidOperationException("Missing embedded resource: tet-text.json");
        var json = JsonSerializer.Deserialize<TextJson>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidOperationException("Invalid tet-text.json");

        var names = new Dictionary<string, string>(json.Names.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in json.Names)
            names[key.Normalize(NormalizationForm.FormC)] = value;

        var notes = new Dictionary<string, LocalizedEntry>(json.Notes, StringComparer.OrdinalIgnoreCase);
        return new TextData(json.Envelopes, notes, names, json.Phrases);
    }

    internal sealed record TextData(
        EnvelopeEntry[] Envelopes,
        Dictionary<string, LocalizedEntry> Notes,
        Dictionary<string, string> Names,
        string[] Phrases);

    internal sealed class EnvelopeEntry
    {
        public string Vi { get; set; } = "";
        public string En { get; set; } = "";
        public string? Sticker { get; set; }
    }

    internal sealed class LocalizedEntry
    {
        public string Vi { get; set; } = "";
        public string En { get; set; } = "";
    }

    private sealed class TextJson
    {
        public EnvelopeEntry[] Envelopes { get; set; } = [];
        public Dictionary<string, LocalizedEntry> Notes { get; set; } = new();
        public Dictionary<string, string> Names { get; set; } = new();
        public string[] Phrases { get; set; } = [];
    }
}

/// <summary>Parses "xin chữ" commands and selects calligraphy phrases for names or wishes.</summary>
public static class ScrollText
{
    public const int MaxLength = 40;

    private static readonly Regex CommandPrefix = new(
        @"^(?:miri\s+oi[\s,!:;-]+)?(?:cho\s+(?:minh|em)\s+)?xin\s+chu(?:$|[\s:,\-–—]+)",
        RegexOptions.Compiled);

    private static readonly Regex NonCommandRest = new(
        @"^(?:la\s+gi\b|tai\s+sao\b|vi\s+sao\b|de\s+lam\s+gi\b|nhu\s+the\s+nao\b|o\s+dau\b|khi\s+nao\b|nghia\s+la\b)|\b(?:la\s+gi|tai\s+sao|vi\s+sao|de\s+lam\s+gi|nhu\s+the\s+nao)\b",
        RegexOptions.Compiled);

    // "xin chữ ký" asks for a signature. Checked with its accent, so the names Kỳ and Kỷ still get a scroll.
    private static readonly Regex Signature = new(@"^k[yiýí](?:$|[\s.,!?])", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>Matches a "xin chữ" request (with optional greeting/prefix and diacritics) and extracts the wish.</summary>
    public static bool TryCommand(string text, out string wish)
    {
        wish = "";
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var trimmed = text.Trim();
        var (folded, origPos) = FoldWithMap(trimmed);
        var match = CommandPrefix.Match(folded);
        if (!match.Success)
            return false;

        var rest = folded[match.Length..];
        if (rest.Length > 0 && (rest.EndsWith('?') || NonCommandRest.IsMatch(rest)))
            return false;

        var asked = match.Length == folded.Length ? "" : trimmed[origPos[match.Length]..].Trim();
        if (Signature.IsMatch(asked.Normalize(NormalizationForm.FormC))) return false;
        wish = asked;
        return true;
    }

    /// <summary>Picks the scroll phrase and recipient label for a name, wish, or empty input.</summary>
    public static ScrollChoice Choose(string input, int index)
    {
        var data = TetText.Data.Value;
        var trimmed = (input ?? "").Trim();
        if (trimmed.Length == 0)
            return new ScrollChoice(data.Phrases[Wrap(index, data.Phrases.Length)], null);

        var words = trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (IsName(words))
        {
            var lastWord = words[^1].Normalize(NormalizationForm.FormC);
            string phrase;
            if (data.Names.TryGetValue(lastWord, out var namePhrase))
            {
                var candidates = new List<string>(data.Phrases.Length + 1) { namePhrase };
                foreach (var p in data.Phrases)
                {
                    if (!string.Equals(p, namePhrase, StringComparison.Ordinal))
                        candidates.Add(p);
                }
                phrase = candidates[Wrap(index, candidates.Count)];
            }
            else
            {
                phrase = data.Phrases[Wrap(index, data.Phrases.Length)];
            }
            return new ScrollChoice(phrase, trimmed);
        }

        return new ScrollChoice(Truncate(trimmed), null);
    }

    private static bool IsName(string[] words)
    {
        if (words.Length == 1)
            return IsLettersOnly(words[0], out _);
        if (words.Length is >= 2 and <= 4)
        {
            foreach (var w in words)
            {
                if (!IsLettersOnly(w, out var nfc) || !char.IsUpper(nfc[0]))
                    return false;
            }
            return true;
        }
        return false;
    }

    private static bool IsLettersOnly(string word, out string nfc)
    {
        nfc = word.Normalize(NormalizationForm.FormC);
        if (nfc.Length == 0)
            return false;
        foreach (var ch in nfc)
        {
            if (!char.IsLetter(ch))
                return false;
        }
        return true;
    }

    private static string Truncate(string text)
    {
        if (text.Length <= MaxLength)
            return text;
        var len = MaxLength;
        // Avoid splitting a UTF-16 surrogate pair.
        if (char.IsHighSurrogate(text[len - 1]))
            len--;
        return text[..len].TrimEnd();
    }

    private static (string Folded, int[] OrigPos) FoldWithMap(string text)
    {
        var sb = new StringBuilder(text.Length);
        var map = new List<int>(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
                continue;

            var decomposed = ch.ToString().Normalize(NormalizationForm.FormD);
            foreach (var dc in decomposed)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(dc) == UnicodeCategory.NonSpacingMark)
                    continue;
                // Đ/đ does not decompose in FormD.
                var mapped = dc is 'đ' or 'Đ' ? 'd' : char.ToLowerInvariant(dc);
                sb.Append(mapped);
                map.Add(i);
            }
        }
        return (sb.ToString(), map.ToArray());
    }

    private static int Wrap(int index, int count) => ((index % count) + count) % count;
}
