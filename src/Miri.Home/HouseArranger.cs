using Miri.Core;

namespace Miri.Home;

internal sealed record HousePlace(string Id, double X, double Y);

/// <summary>How the room was, for putting it back.</summary>
internal sealed record HouseMemory(string Wall, string Floor, string Theme, Dictionary<string, string>? Colors, List<HousePlace> Places);

/// <summary>
/// New places for the furniture. Pure: takes a layout, returns another one with the same pieces in the same order.
/// Nothing is put over an icon if there is any other place for it.
/// </summary>
internal static class HouseArranger
{
    public const int MaxUndo = 10;

    private readonly record struct Box(double L, double T, double R, double B)
    {
        public bool Hits(Box o) => L < o.R && o.L < R && T < o.B && o.T < B;
    }

    public static List<PropState> Copy(IEnumerable<PropState> props) => [.. props.Select(p => new PropState
    {
        Id = p.Id, Kind = p.Kind, X = p.X, Y = p.Y, On = p.On, Stage = p.Stage, Watered = p.Watered,
    })];

    /// <summary>The ids that have a new place.</summary>
    public static List<string> Moved(IReadOnlyList<PropState> from, IReadOnlyList<PropState> to) =>
        [.. to.Where(n => from.FirstOrDefault(p => p.Id == n.Id) is { } p && (Math.Abs(p.X - n.X) >= 1 || Math.Abs(p.Y - n.Y) >= 1)).Select(n => n.Id)];

    // ------------------------------------------------------------------ undo

    public static void Remember(HouseSettings s, IEnumerable<PropState> props)
    {
        s.Undo.Add(new HouseMemory(s.Wall, s.Floor, s.Theme, s.Colors, [.. props.Select(p => new HousePlace(p.Id, p.X, p.Y))]));
        if (s.Undo.Count > MaxUndo) s.Undo.RemoveRange(0, s.Undo.Count - MaxUndo);
    }

    /// <summary>
    /// Pieces that came later stay where they are; ones that were put away stay away. On another screen, or without the shelf
    /// they stood on, they settle where they can; otherwise that changes nothing.
    /// </summary>
    public static List<PropState> Before(IEnumerable<PropState> props, HouseMemory memory, Room room)
    {
        var next = Copy(props);
        foreach (var p in next)
            if (memory.Places.Find(x => x.Id == p.Id) is { } old) (p.X, p.Y) = (old.X, old.Y);
        Layout.DropAll(next, room);
        return next;
    }

    // ------------------------------------------------------------------ whole room

    /// <summary>The floor in a row with even gaps, in the order it stands now; the wall only where it covers an icon.</summary>
    public static List<PropState> Tidy(IEnumerable<PropState> props, Room room, IReadOnlyList<(int Left, int Top, int Right, int Bottom)> icons)
    {
        var next = Copy(props);
        var blocked = Boxes(icons);
        Row(next, room, blocked, [.. next.Where(p => Stands(p, room)).OrderBy(p => p.X)]);
        Clear(next, room, blocked);
        return next;
    }

    /// <param name="order">Kinds from left to right, one entry per piece; the rest comes after them. "rug": under the next one.</param>
    public static List<PropState> Look(IEnumerable<PropState> props, Room room, IReadOnlyList<(int Left, int Top, int Right, int Bottom)> icons, IReadOnlyList<string> order)
    {
        var next = Copy(props);
        var blocked = Boxes(icons);
        foreach (var p in next)   // pieces the look shows come down from the shelf
            if (order.Contains(p.Kind) && Def(p).On is not (Place.Wall or Place.Floor)) p.Y = Math.Max(0, room.Floor - Def(p).H * room.Scale);

        var left = next.Where(p => Stands(p, room)).OrderBy(p => p.X).ToList();
        var rugs = next.Where(p => p.Kind == "rug").ToList();
        var row = new List<PropState>();
        var under = new List<(PropState Rug, int On)>();
        foreach (string kind in order)
        {
            if (kind == "rug")
            {
                if (rugs.FirstOrDefault() is not { } rug) continue;
                rugs.Remove(rug);
                under.Add((rug, row.Count));
            }
            else if (left.Find(p => p.Kind == kind) is { } p)
            {
                left.Remove(p);
                row.Add(p);
            }
        }
        row.AddRange(left);
        Row(next, room, blocked, row);
        foreach (var (rug, on) in under)
            if (on < row.Count) Under(rug, row[on], room);
        Clear(next, room, blocked);
        return next;
    }

    /// <summary>Another order on the floor and other places on the wall; what hangs from the ceiling stays.</summary>
    public static List<PropState> Surprise(IEnumerable<PropState> props, Room room, IReadOnlyList<(int Left, int Top, int Right, int Bottom)> icons, Random rng)
    {
        var next = Copy(props);
        var blocked = Boxes(icons);
        var row = next.Where(p => Stands(p, room)).OrderBy(p => p.X).ToList();
        if (row.Count > 1)
        {
            var before = row.Select(p => p.Kind).ToList();
            for (int n = 0; n < 10 && row.Select(p => p.Kind).SequenceEqual(before); n++)
                row = [.. row.OrderBy(_ => rng.Next())];
            Row(next, room, blocked, row);
        }
        else if (row.Count == 1) Put(next, row[0], Other(row[0], room, rng), room, blocked, []);

        var hung = next.Where(p => Def(p).On == Place.Wall).ToList();
        var taken = hung.Where(p => p.Kind is "lights" or "banner").SelectMany(p => Unit(p, p.X, p.Y, next, room)).ToList();
        foreach (var p in hung.Where(p => p.Kind is not ("lights" or "banner")))
        {
            Put(next, p, Other(p, room, rng), room, blocked, taken);
            taken.AddRange(Unit(p, p.X, p.Y, next, room));
        }
        foreach (var rug in next.Where(p => p.Kind == "rug"))
        {
            if (row.Count > 0) Under(rug, row[rng.Next(row.Count)], room);
            else rug.X = Other(rug, room, rng);
        }
        Clear(next, room, blocked);
        return next;
    }

    // ------------------------------------------------------------------ one piece

    /// <param name="way">"left", "right", "up" or "down".</param>
    /// <returns>Null: there's no such piece. The same places: it can't go further that way.</returns>
    public static List<PropState>? MoveOne(IEnumerable<PropState> props, Room room, IReadOnlyList<(int Left, int Top, int Right, int Bottom)> icons, string kind, string way)
    {
        var next = Copy(props);
        if (next.Find(p => p.Kind == kind) is not { } p) return null;
        var blocked = Boxes(icons);
        var k = Def(p);
        double w = k.W * room.Scale, h = k.H * room.Scale, x = p.X, y = p.Y;
        int side = way switch { "left" or "up" => -1, "right" or "down" => 1, _ => 0 };
        if (side == 0) return next;
        bool wall = k.On == Place.Wall, sideways = way is "left" or "right";

        if (Support(p, next, room) is { } on)   // from the shelf: along it, or down
        {
            if (sideways)
            {
                double half = w / 2, sw = Def(on).W * room.Scale;
                p.X = Math.Clamp(x + side * w / 2, on.X - half, on.X + sw - half);
            }
            else if (side > 0) p.Y = room.Floor - h;
            if (sideways || side > 0) Layout.Drop(p, next, room);
            if (Covers(p, next, room, blocked)) (p.X, p.Y) = (x, y);
            return next;
        }
        if (!sideways && !wall)
        {
            if (side < 0 && next.Where(s => Layout.CanStandOn(k.On, s.Kind) && s.Y >= h).MinBy(s => Math.Abs(s.X - x)) is { } shelf)
            {
                (p.X, p.Y) = (shelf.X + (Def(shelf).W * room.Scale - w) / 2, shelf.Y - h);
                Layout.Drop(p, next, room);
                if (Covers(p, next, room, blocked)) (p.X, p.Y) = (x, y);
            }
            return next;
        }

        double step = sideways ? Math.Max(w * 1.2, room.W / 6.0) : room.Floor / 8.0;
        List<Box> taken = p.Kind == "rug" ? [] : [.. next.Where(o => o != p && o.Kind != "rug" && (wall ? Def(o).On == Place.Wall : Stands(o, room)))
            .SelectMany(o => Unit(o, o.X, o.Y, next, room))];
        if (Find(next, p, sideways ? x + side * step : x, sideways ? y : y + side * step, room, blocked, taken, (nx, ny) =>
                sideways ? side * (nx - x) >= 8 && Math.Abs(ny - y) < 1 : side * (ny - y) >= 8 && Math.Abs(nx - x) < 1) is { } to)
            Layout.MoveBy(p, to.X - x, to.Y - y, next, room);
        return next;
    }

    // ------------------------------------------------------------------ helpers

    private static readonly PropKind Unknown = new("", 0, 0, Place.Wall, []);
    private static PropKind Def(PropState p) => Catalog.Find(p.Kind) ?? Unknown;

    private static List<Box> Boxes(IReadOnlyList<(int Left, int Top, int Right, int Bottom)> icons) => [.. icons.Select(i => new Box(i.Left, i.Top, i.Right, i.Bottom))];

    /// <summary>On the floor, and in nobody's way like a rug would be.</summary>
    private static bool Stands(PropState p, Room room) =>
        p.Kind != "rug" && Def(p).On != Place.Wall && Math.Abs(p.Y + Def(p).H * room.Scale - room.Floor) <= 1.5;

    private static PropState? Support(PropState p, List<PropState> all, Room room) => all.Find(s => s != p && Layout.Riders(s, all, room).Contains(p));

    /// <summary>What a piece and everything on it would cover at this place.</summary>
    private static List<Box> Unit(PropState p, double x, double y, List<PropState> all, Room room)
    {
        Box At(PropState o) => new(o.X + x - p.X, o.Y + y - p.Y, o.X + x - p.X + Def(o).W * room.Scale, o.Y + y - p.Y + Def(o).H * room.Scale);
        return [At(p), .. Layout.Riders(p, all, room).Select(At)];
    }

    private static bool Covers(PropState p, List<PropState> all, Room room, List<Box> icons) => Unit(p, p.X, p.Y, all, room).Exists(b => icons.Exists(b.Hits));

    private static double Other(PropState p, Room room, Random rng)
    {
        double max = Math.Max(0, room.W - Def(p).W * room.Scale);
        double x = rng.NextDouble() * max;
        return Math.Round(Math.Abs(x - p.X) >= 60 ? x : x + max / 2 <= max ? x + max / 2 : x - max / 2);   // it should be seen
    }

    private static void Under(PropState rug, PropState on, Room room) =>
        rug.X = Math.Clamp(Math.Round(on.X + (Def(on).W - Def(rug).W) * room.Scale / 2.0), 0, Math.Max(0, room.W - Def(rug).W * room.Scale));

    private static void Row(List<PropState> all, Room room, List<Box> icons, List<PropState> row)
    {
        if (row.Count == 0) return;
        double sum = row.Sum(p => Def(p).W * room.Scale), top = room.Floor - row.Max(p => Def(p).H * room.Scale);
        var (l, r) = Free(icons, top, room);
        if (r - l < sum) (l, r) = (0, room.W);
        double gap = (r - l - sum) / (row.Count + 1), x = l + gap;
        bool tight = gap < 0;
        if (tight) (gap, x) = (row.Count > 1 ? (r - l - sum) / (row.Count - 1) : 0, l);
        if (row.Count == 1) x = row[0].X;   // nothing to line up with
        var taken = new List<Box>();
        foreach (var p in row)
        {
            Put(all, p, Math.Round(x), room, icons, tight ? [] : taken);
            taken.AddRange(Unit(p, p.X, p.Y, all, room));
            x += Def(p).W * room.Scale + gap;
        }
    }

    /// <summary>The widest part of the floor without icons.</summary>
    private static (double L, double R) Free(List<Box> icons, double top, Room room)
    {
        double at = 0;
        (double L, double R) best = (0, 0);
        foreach (var i in icons.Where(i => i.B > top && i.T < room.Floor).OrderBy(i => i.L).Append(new Box(room.W, 0, room.W, 0)))
        {
            if (i.L - at > best.R - best.L) best = (at, i.L);
            at = Math.Max(at, i.R);
        }
        return best;
    }

    /// <summary>Wall pieces and rugs go off the icons.</summary>
    private static void Clear(List<PropState> all, Room room, List<Box> icons)
    {
        foreach (var p in all.Where(p => p.Kind == "rug" || Catalog.Find(p.Kind)?.On == Place.Wall).ToList())
        {
            if (!Covers(p, all, room, icons)) continue;
            List<Box> others = p.Kind == "rug" ? [] : [.. all.Where(o => o != p && Def(o).On == Place.Wall).SelectMany(o => Unit(o, o.X, o.Y, all, room))];
            Put(all, p, p.X, room, icons, others);
        }
    }

    private static void Put(List<PropState> all, PropState p, double x, Room room, List<Box> icons, List<Box> taken)
    {
        if (Find(all, p, x, p.Y, room, icons, taken, null) is { } to) Layout.MoveBy(p, to.X - p.X, to.Y - p.Y, all, room);
    }

    /// <summary>The nearest place with no icon and nothing else there; then with no icon; null = there is none.</summary>
    private static (double X, double Y)? Find(List<PropState> all, PropState p, double x, double y, Room room, List<Box> icons, List<Box> taken, Func<double, double, bool>? ok)
    {
        var k = Def(p);
        double maxX = Math.Max(0, room.W - k.W * room.Scale), maxY = Math.Max(0, room.Floor - k.H * room.Scale);
        (x, y) = (Math.Clamp(x, 0, maxX), Math.Clamp(y, 0, maxY));
        var unit = Unit(p, 0, 0, all, room);
        double minY = Math.Min(maxY, Math.Max(0, -unit.Min(b => b.T)));   // what stands on it stays on the screen too
        const double step = 6;
        List<double> xs = [x, .. Enumerable.Range(0, (int)(maxX / step) + 1).Select(n => n * step), maxX];
        List<double> ys = k.On == Place.Wall ? [Math.Max(y, minY), .. Enumerable.Range(0, (int)((maxY - minY) / step) + 1).Select(n => minY + n * step)] : [p.Y];
        (double, double)? free = null, noIcon = null;
        double best = double.MaxValue, second = double.MaxValue;
        foreach (double ny in ys)
            foreach (double nx in xs)
            {
                double d = (nx - x) * (nx - x) + (ny - y) * (ny - y);
                if (d >= best || ok != null && !ok(nx, ny)) continue;
                bool Hit(List<Box> boxes) => unit.Exists(u => boxes.Exists(new Box(u.L + nx, u.T + ny, u.R + nx, u.B + ny).Hits));
                if (Hit(icons)) continue;
                if (!Hit(taken)) (free, best) = ((nx, ny), d);
                else if (d < second) (noIcon, second) = ((nx, ny), d);
            }
        return free ?? noIcon;
    }
}
