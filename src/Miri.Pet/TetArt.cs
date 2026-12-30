using System.Globalization;
using System.Text.Json;

namespace Miri.Pet;

public enum Outfit { None, TetMai, TetDao }

/// <summary>Tết outfit stamps, props and stickers loaded lazily from the embedded tet-art.json resource.</summary>
public static class TetArt
{
    private static readonly Lazy<ArtData> Data = new(Load);

    public static IReadOnlyList<SpriteFrame> Prop(string name) => Data.Value.Props[name];

    public static IReadOnlyList<int> PropDurationsMs(string name) => Data.Value.PropDurations[name];

    public static SpriteFrame Sticker(string name) => Data.Value.Stickers[name];

    /// <summary>Returns a new BGRA pixel array with the outfit's scarf and hat drawn over the right-facing frame.</summary>
    public static uint[] Dress(uint[] pixels, int width, int height, PetAnimation anim, int frameIndex, Outfit outfit)
    {
        var result = (uint[])pixels.Clone();
        if (frameIndex < 0 || outfit is not (Outfit.TetMai or Outfit.TetDao))
            return result;

        var data = Data.Value;
        var stamps = outfit == Outfit.TetMai ? data.MaiStamps : data.DaoStamps;
        Apply(result, width, height, data.Scarf, stamps, anim, frameIndex);
        Apply(result, width, height, data.Hat, stamps, anim, frameIndex);
        return result;
    }

    private static void Apply(uint[] dst, int width, int height,
        Dictionary<PetAnimation, Placement?[]> layer, Dictionary<string, Stamp> stamps,
        PetAnimation anim, int frameIndex)
    {
        if (!layer.TryGetValue(anim, out var row) || row.Length == 0) return;
        if (row[Math.Min(frameIndex, row.Length - 1)] is not { } p) return;
        if (!stamps.TryGetValue(p.Stamp, out var s)) return;
        Bundle.StampOver(dst, width, height, s.Pixels, s.Width, s.Height, p.X, p.Y);
    }

    private static ArtData Load()
    {
        using var stream = typeof(TetArt).Assembly.GetManifestResourceStream("tet-art.json")
            ?? throw new InvalidOperationException("Missing embedded resource: tet-art.json");
        var json = JsonSerializer.Deserialize<ArtJson>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidOperationException("Invalid tet-art.json");

        var maiPalette = BuildPalette(json.Legend, json.Variants.GetValueOrDefault("mai"));
        var daoPalette = BuildPalette(json.Legend, json.Variants.GetValueOrDefault("dao"));

        var maiStamps = new Dictionary<string, Stamp>(json.Stamps.Count);
        var daoStamps = new Dictionary<string, Stamp>(json.Stamps.Count);
        foreach (var (name, rows) in json.Stamps)
        {
            maiStamps[name] = Rasterize(rows, maiPalette);
            daoStamps[name] = Rasterize(rows, daoPalette);
        }

        var props = new Dictionary<string, IReadOnlyList<SpriteFrame>>(json.Props.Count);
        var propDurations = new Dictionary<string, IReadOnlyList<int>>(json.Props.Count);
        foreach (var (name, prop) in json.Props)
        {
            var frames = new SpriteFrame[prop.Frames.Length];
            for (int i = 0; i < prop.Frames.Length; i++)
            {
                var s = Rasterize(prop.Frames[i], maiPalette);
                frames[i] = new SpriteFrame(s.Pixels, s.Width, s.Height);
            }
            props[name] = frames;
            propDurations[name] = prop.DurationsMs ?? Array.Empty<int>();
        }

        var stickers = new Dictionary<string, SpriteFrame>(json.Stickers.Count);
        foreach (var (name, rows) in json.Stickers)
        {
            var s = Rasterize(rows, maiPalette);
            stickers[name] = new SpriteFrame(s.Pixels, s.Width, s.Height);
        }

        return new ArtData(
            maiStamps,
            daoStamps,
            ParseLayer(json.Outfit.Hat),
            ParseLayer(json.Outfit.Scarf),
            props,
            propDurations,
            stickers);
    }

    private static uint ParseColor(string hex) =>
        uint.Parse(hex.AsSpan(hex.StartsWith('#') ? 1 : 0), NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    private static Dictionary<char, uint> BuildPalette(Dictionary<string, string> legend, Dictionary<string, string>? variant)
    {
        var palette = new Dictionary<char, uint>(legend.Count + (variant?.Count ?? 0));
        foreach (var (key, hex) in legend)
            if (key.Length > 0) palette[key[0]] = ParseColor(hex);
        if (variant != null)
            foreach (var (key, hex) in variant)
                if (key.Length > 0) palette[key[0]] = ParseColor(hex);
        return palette;
    }

    private static Stamp Rasterize(string[] rows, Dictionary<char, uint> palette)
    {
        int h = rows.Length, w = h > 0 ? rows[0].Length : 0;
        var pixels = new uint[w * h];
        for (int y = 0; y < h; y++)
        {
            var row = rows[y];
            for (int x = 0; x < w; x++)
                pixels[y * w + x] = palette.GetValueOrDefault(row[x]);
        }
        return new Stamp(pixels, w, h);
    }

    private static Dictionary<PetAnimation, Placement?[]> ParseLayer(Dictionary<string, TrackJson> src)
    {
        var layer = new Dictionary<PetAnimation, Placement?[]>(src.Count);
        foreach (var (key, track) in src)
        {
            if (!Enum.TryParse<PetAnimation>(key, out var anim)) continue;
            int n = Math.Min(track.Stamps.Length, track.Anchors.Length);
            var arr = new Placement?[n];
            for (int i = 0; i < n; i++)
                arr[i] = track.Stamps[i] is { } s && track.Anchors[i] is { Length: >= 2 } a
                    ? new Placement(s, a[0], a[1])
                    : null;
            layer[anim] = arr;
        }
        return layer;
    }

    private readonly record struct Stamp(uint[] Pixels, int Width, int Height);
    private readonly record struct Placement(string Stamp, int X, int Y);

    private sealed record ArtData(
        Dictionary<string, Stamp> MaiStamps,
        Dictionary<string, Stamp> DaoStamps,
        Dictionary<PetAnimation, Placement?[]> Hat,
        Dictionary<PetAnimation, Placement?[]> Scarf,
        Dictionary<string, IReadOnlyList<SpriteFrame>> Props,
        Dictionary<string, IReadOnlyList<int>> PropDurations,
        Dictionary<string, SpriteFrame> Stickers);

    private sealed class ArtJson
    {
        public Dictionary<string, string> Legend { get; set; } = new();
        public Dictionary<string, Dictionary<string, string>> Variants { get; set; } = new();
        public Dictionary<string, string[]> Stamps { get; set; } = new();
        public OutfitJson Outfit { get; set; } = new();
        public Dictionary<string, PropJson> Props { get; set; } = new();
        public Dictionary<string, string[]> Stickers { get; set; } = new();
    }

    private sealed class OutfitJson
    {
        public Dictionary<string, TrackJson> Hat { get; set; } = new();
        public Dictionary<string, TrackJson> Scarf { get; set; } = new();
    }

    private sealed class TrackJson
    {
        public string?[] Stamps { get; set; } = Array.Empty<string?>();
        public int[]?[] Anchors { get; set; } = Array.Empty<int[]?>();
    }

    private sealed class PropJson
    {
        public string[][] Frames { get; set; } = Array.Empty<string[]>();
        public int[]? DurationsMs { get; set; }
    }
}
