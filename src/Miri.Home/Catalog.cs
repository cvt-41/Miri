namespace Miri.Home;

internal enum Place { Floor, Wall, FloorOrShelf, FloorShelfOrBookcase }

internal sealed record SpotDef(
    string? Suffix,
    int X,
    int Feet,
    int? Clip,
    string Anim,
    string? Then,
    double Seconds,
    double ThenSeconds,
    bool Chase = false);

internal sealed record PropKind(string Kind, int W, int H, Place On, SpotDef[] Spots);

internal static class Catalog
{
    // Back-to-front default order (rug first, yarn last).
    public static readonly PropKind[] All =
    [
        new("rug", 112, 7, Place.Floor, [new(null, 40, 5, null, "Purr", null, 8, 0)]),
        new("window", 78, 72, Place.Wall, [new(null, 22, 63, null, "Sit", null, 25, 0)]),
        new("lights", 150, 20, Place.Wall, []),
        new("picture", 32, 32, Place.Wall, []),
        new("shelf", 58, 11, Place.Wall, [new(null, 12, 0, null, "Sit", null, 20, 0)]),
        new("bookcase", 56, 78, Place.Floor, [new(null, 12, 0, null, "Smug", null, 15, 0)]),
        new("tv", 46, 44, Place.Floor, [new(null, 44, 44, null, "Think", null, 15, 0)]),
        new("scratcher", 28, 48, Place.Floor, [new(null, -17, 48, null, "ReachUp", null, 4, 0)]),
        new("bowl", 16, 8, Place.Floor, [new(null, -5, 8, null, "Eat", "Happy", 4.5, 2)]),
        new("bed", 46, 18, Place.Floor, [new(null, 6, 13, 9, "Sleep", null, 40, 0)]),
        new("tank", 48, 46, Place.Floor, [new(null, -26, 46, null, "Point", null, 6, 0)]),
        new("lamp", 28, 70, Place.Floor, [new(null, -5, 70, null, "ReachUp", null, 1.2, 0)]),
        new("plant", 34, 48, Place.FloorOrShelf, [new(null, -16, 48, null, "Nudge", null, 2, 0)]),
        new("tree", 74, 98, Place.Floor,
        [
            new("mid", 5, 40, null, "Sit", null, 25, 0),
            new("top", 37, 5, null, "Smug", null, 25, 0),
        ]),
        new("box", 42, 26, Place.Floor, [new(null, 7, 24, 8, "Sit", null, 15, 0)]),
        new("yarn", 18, 13, Place.Floor, [new(null, -36, 13, null, "Nudge", null, 0.8, 0, Chase: true)]),
    ];

    public static readonly PropKind[] Tet =
    [
        new("kumquat", 44, 64, Place.Floor, [new(null, -19, 64, null, "Nudge", null, 2, 0)]),
        new("peach", 44, 56, Place.Floor, [new(null, -13, 56, null, "Point", null, 4, 0)]),
        new("banhchung", 46, 44, Place.Floor, [new(null, 8, 0, null, "Smug", null, 15, 0)]),
        new("goat", 28, 31, Place.FloorShelfOrBookcase, [new(null, -25, 31, null, "Purr", null, 8, 0)]),
        new("lixi", 15, 22, Place.FloorOrShelf, [new(null, -30, 22, null, "ReachDown", null, 4, 0)]),
        new("banner", 118, 21, Place.Wall, []),
    ];

    private static readonly Dictionary<string, PropKind> ByKind = All.Concat(Tet).ToDictionary(k => k.Kind, StringComparer.Ordinal);
    private static readonly HashSet<string> TetKinds = Tet.Select(k => k.Kind).ToHashSet(StringComparer.Ordinal);

    public static PropKind? Find(string? kind) =>
        kind != null && ByKind.TryGetValue(kind, out var k) ? k : null;

    public static bool IsTet(string? kind) => kind != null && TetKinds.Contains(kind);
}
