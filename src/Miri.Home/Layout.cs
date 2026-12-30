using System.Globalization;
using Miri.Core;

namespace Miri.Home;

internal readonly record struct Room(int W, int H, int Floor, int Scale);

internal sealed class PropState
{
    public string Id { get; set; } = "";
    public string Kind { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
    public bool On { get; set; }
    public int Stage { get; set; } = 1;
    public string? Watered { get; set; }
    /// <summary>Set while a smaller screen keeps it away from the user's own place.</summary>
    public PropHome? Home { get; set; }
}

/// <summary>The user's place, and where the piece was put instead: if it isn't there any more, somebody moved it.</summary>
internal sealed record PropHome(double X, double Y, double ShownX, double ShownY);

internal static class Layout
{
    public const int MaxOfAKind = 4;

    private const double ArtW = 640.0;
    private const double ArtFloor = 344.0;

    public static PropState? Add(string kind, List<PropState> props, Room room)
    {
        var def = Catalog.Find(kind);
        if (def == null) return null;

        var same = props.Where(p => p.Kind == kind).ToList();
        if (same.Count >= MaxOfAKind) return null;

        int n = 1;
        while (props.Any(p => p.Id == $"{kind}-{n}")) n++;

        double baseX, baseY;
        if (Catalog.IsTet(kind))
        {
            (baseX, baseY) = TetBasePosition(kind, props, room);
        }
        else
        {
            var basePos = Default(room).First(x => x.Kind == kind);
            (baseX, baseY) = (basePos.X, basePos.Y);
        }
        var p = new PropState
        {
            Id = $"{kind}-{n}",
            Kind = kind,
            X = baseX,
            Y = baseY,
            On = kind is "bowl" or "tv" or "lights",
            Stage = 1,
        };

        bool Fits(double x, double y)
        {
            p.X = x;
            p.Y = y;
            Drop(p, props, room);
            return same.All(o => Math.Abs(o.X - p.X) >= 9 || Math.Abs(o.Y - p.Y) >= 9);
        }

        if (same.Count > 0 && !Fits(baseX, baseY))
        {
            int s = Math.Max(1, room.Scale);
            double stepX = Math.Max(12, 16 * s);
            double stepY = Math.Max(12, 12 * s);
            bool placed = false;

            for (int i = 1; i <= 8 && !placed; i++)
            {
                if (Fits(baseX + i * stepX, baseY) || Fits(baseX - i * stepX, baseY))
                    placed = true;
                else if (def.On == Place.Wall && (
                    Fits(baseX, baseY + i * stepY) ||
                    Fits(baseX, baseY - i * stepY) ||
                    Fits(baseX + i * stepX, baseY + i * stepY) ||
                    Fits(baseX - i * stepX, baseY + i * stepY)))
                    placed = true;
            }

            if (!placed)
            {
                double maxX = Math.Max(0, room.W - def.W * s);
                double maxY = def.On == Place.Wall ? Math.Max(0, room.Floor - def.H * s) : baseY;
                double minY = def.On == Place.Wall ? 0 : baseY;
                double bestX = baseX, bestY = baseY;
                double bestDist = double.MaxValue;

                for (double y = minY; y <= maxY; y += 10)
                {
                    for (double x = 0; x <= maxX; x += 10)
                    {
                        if (!Fits(x, y)) continue;
                        double d = (p.X - baseX) * (p.X - baseX) + (p.Y - baseY) * (p.Y - baseY);
                        if (d < bestDist)
                        {
                            bestDist = d;
                            bestX = p.X;
                            bestY = p.Y;
                        }
                    }
                }

                p.X = bestX;
                p.Y = bestY;
            }
        }

        Drop(p, props, room);
        if (kind == "rug") props.Insert(0, p);
        else props.Add(p);
        return p;
    }

    public static bool IsNight(DateTime now) => now.Hour < 6 || now.Hour >= 18;

    public static string Sprite(PropState prop, DateTime now, int lightTick, bool tet = false, int fireTick = 0) => prop.Kind switch
    {
        "tv" => prop.On ? "tv_on" : "tv_off",
        "bowl" => prop.On ? "bowl_full" : "bowl_empty",
        "lamp" => prop.On ? "lamp_on" : "lamp_off",
        "plant" => "plant_" + Math.Clamp(prop.Stage, 1, 3),
        "window" => IsNight(now) ? (tet ? "window_night_" + (1 + (fireTick & 3)) : "window_night") : "window_day",
        "lights" => !prop.On ? "lights_off" : ((lightTick & 1) == 0 ? "lights_a" : "lights_b"),
        "tank" => tet ? ((lightTick & 1) == 0 ? "tank_a" : "tank_b") : "tank",
        "lixi" => prop.On ? "lixi_open" : "lixi",
        _ => prop.Kind,
    };

    public static bool IsLight(string spriteName) =>
        spriteName.StartsWith("window_", StringComparison.Ordinal) ||
        spriteName.StartsWith("tank", StringComparison.Ordinal) ||
        spriteName is "lamp_on" or "tv_on" or "lights_a" or "lights_b";

    public static bool CanStandOn(Place riderPlace, string supportKind) => riderPlace switch
    {
        Place.FloorOrShelf => supportKind == "shelf",
        Place.FloorShelfOrBookcase => supportKind is "shelf" or "bookcase",
        _ => false,
    };

    public static List<PropState> Riders(PropState support, IReadOnlyList<PropState> all, Room room)
    {
        var riders = new List<PropState>();
        var sk = Catalog.Find(support.Kind);
        if (sk == null) return riders;
        double s = room.Scale;
        double sw = sk.W * s;
        foreach (var other in all)
        {
            if (ReferenceEquals(other, support)) continue;
            var ok = Catalog.Find(other.Kind);
            if (ok == null || !CanStandOn(ok.On, support.Kind)) continue;
            double ow = ok.W * s;
            double oh = ok.H * s;
            double cx = other.X + ow / 2.0;
            if (Math.Abs((other.Y + oh) - support.Y) <= 1.5 && cx >= support.X && cx <= support.X + sw)
                riders.Add(other);
        }
        return riders;
    }

    private static double PropX(string kind, double artX, Room room)
    {
        int s = Math.Max(1, room.Scale);
        var k = Catalog.Find(kind)!;
        return Math.Round((artX + k.W / 2.0) / ArtW * room.W - k.W * s / 2.0);
    }

    private static double WallY(double artY, Room room) => Math.Round(artY / ArtFloor * room.Floor);

    public static void PlaceTet(List<PropState> props, Room room)
    {
        var all = new List<PropState>(props);
        var added = new List<PropState>(6);
        string[] order = ["banner", "kumquat", "peach", "banhchung", "lixi", "goat"];
        foreach (var kind in order)
        {
            var (x, y) = TetBasePosition(kind, all, room);
            var p = new PropState { Id = kind + "-1", Kind = kind, X = x, Y = y };
            Drop(p, all, room);
            added.Add(p);
            all.Add(p);
        }
        int insertAt = props.FindLastIndex(p => p.Kind == "rug") + 1;
        props.InsertRange(insertAt, added);
    }

    private static (double X, double Y) TetBasePosition(string kind, IReadOnlyList<PropState> existing, Room room)
    {
        int s = Math.Max(1, room.Scale);
        switch (kind)
        {
            case "banner":
                return (
                    Math.Clamp(PropX("banner", 243, room), 0, Math.Max(0, room.W - 118 * s)),
                    Math.Clamp(WallY(40, room), 0, Math.Max(0, room.Floor - 21 * s)));

            case "lixi":
            {
                var shelf = existing.FirstOrDefault(p => p.Kind == "shelf");
                if (shelf != null && shelf.Y >= 22 * s && shelf.X + 43 * s >= 0 && shelf.X + (43 + 15) * s <= room.W)
                    return (shelf.X + 43 * s, shelf.Y - 22 * s);
                return FindFreeFloorX("lixi", 438, existing, room);
            }

            case "goat":
            {
                var bc = existing.FirstOrDefault(p => p.Kind == "bookcase");
                if (bc != null && bc.Y >= 31 * s && bc.X + 14 * s >= 0 && bc.X + (14 + 28) * s <= room.W)
                    return (bc.X + 14 * s, bc.Y - 31 * s);
                return FindFreeFloorX("goat", 126, existing, room);
            }

            case "kumquat":
                return FindFreeFloorX("kumquat", 208, existing, room);

            case "peach":
                return FindFreeFloorX("peach", 547, existing, room);

            case "banhchung":
                return FindFreeFloorX("banhchung", 590, existing, room);

            default:
                return FindFreeFloorX(kind, 320, existing, room);
        }
    }

    private static (double X, double Y) FindFreeFloorX(string kind, double artX, IReadOnlyList<PropState> existing, Room room)
    {
        int s = Math.Max(1, room.Scale);
        var k = Catalog.Find(kind)!;
        double w = k.W * s;
        double h = k.H * s;
        double y = Math.Max(0, room.Floor - h);

        var occupied = new List<(double Left, double Right)>();
        foreach (var o in existing)
        {
            if (o.Kind is "rug" or "yarn") continue;
            var ok = Catalog.Find(o.Kind);
            if (ok == null || ok.On == Place.Wall) continue;
            if (ok.On == Place.Floor || Math.Abs((o.Y + ok.H * s) - room.Floor) <= 1.5)
                occupied.Add((o.X, o.X + ok.W * s));
        }

        int maxX = Math.Max(0, (int)Math.Floor(room.W - w));
        double targetX = Math.Clamp(PropX(kind, artX, room), 0, maxX);
        int bestX = (int)Math.Round(targetX);
        double bestOverlap = double.MaxValue;
        double bestDist = double.MaxValue;

        for (int x = 0; x <= maxX; x++)
        {
            double overlap = 0;
            double right = x + w;
            foreach (var (ol, or) in occupied)
                overlap += Math.Max(0, Math.Min(right, or) - Math.Max(x, ol));

            double dist = Math.Abs(x - targetX);
            if (overlap < bestOverlap - 1e-6 || (Math.Abs(overlap - bestOverlap) <= 1e-6 && dist < bestDist))
            {
                bestOverlap = overlap;
                bestDist = dist;
                bestX = x;
            }
        }

        return (bestX, y);
    }

    public static List<PropState> Default(Room room)
    {
        int s = Math.Max(1, room.Scale);

        double lightsW = 150 * s;
        double lightsMidX = Math.Clamp(Math.Round(376.0 / ArtW * room.W), lightsW, Math.Max(lightsW, room.W - lightsW));
        double lightsY = WallY(62, room);

        double minShelfY = Math.Min(48 * s, Math.Max(0, room.Floor - 11 * s));
        double shelfY = Math.Clamp(WallY(176, room), minShelfY, Math.Max(minShelfY, room.Floor - 11 * s));
        var shelf = new PropState
        {
            Id = "shelf-1",
            Kind = "shelf",
            X = Math.Clamp(PropX("shelf", 430, room), 0, Math.Max(0, room.W - 58 * s)),
            Y = shelfY,
        };

        // Back-to-front order matches Catalog.All (rug first, yarn last).
        var list = new List<PropState>
        {
            new() { Id = "rug-1", Kind = "rug", X = PropX("rug", 262, room), Y = room.Floor - 7 * s },
            new() { Id = "window-1", Kind = "window", X = PropX("window", 262, room), Y = WallY(112, room) },
            new() { Id = "lights-1", Kind = "lights", X = lightsMidX - lightsW, Y = lightsY, On = true },
            new() { Id = "lights-2", Kind = "lights", X = lightsMidX, Y = lightsY, On = true },
            new() { Id = "picture-1", Kind = "picture", X = PropX("picture", 198, room), Y = WallY(148, room) },
            shelf,
            new() { Id = "bookcase-1", Kind = "bookcase", X = PropX("bookcase", 120, room), Y = room.Floor - 78 * s },
            new() { Id = "tv-1", Kind = "tv", X = PropX("tv", 62, room), Y = room.Floor - 44 * s, On = true },
            new() { Id = "scratcher-1", Kind = "scratcher", X = PropX("scratcher", 190, room), Y = room.Floor - 48 * s },
            new() { Id = "bowl-1", Kind = "bowl", X = PropX("bowl", 236, room), Y = room.Floor - 8 * s, On = true },
            new() { Id = "bed-1", Kind = "bed", X = PropX("bed", 292, room), Y = room.Floor - 18 * s },
            new() { Id = "tank-1", Kind = "tank", X = PropX("tank", 384, room), Y = room.Floor - 46 * s },
            new() { Id = "lamp-1", Kind = "lamp", X = PropX("lamp", 442, room), Y = room.Floor - 70 * s },
            new() { Id = "plant-1", Kind = "plant", X = shelf.X + 16 * s, Y = shelf.Y - 48 * s, Stage = 3 },
            new() { Id = "tree-1", Kind = "tree", X = PropX("tree", 484, room), Y = room.Floor - 98 * s },
            new() { Id = "box-1", Kind = "box", X = PropX("box", 572, room), Y = room.Floor - 26 * s },
            new() { Id = "yarn-1", Kind = "yarn", X = PropX("yarn", 350, room), Y = room.Floor - 13 * s },
        };

        // Drop wall props before floor/shelf props so shelf riders settle onto the final shelf position.
        foreach (var p in list)
            if (Catalog.Find(p.Kind)?.On == Place.Wall)
                Drop(p, list, room);
        foreach (var p in list)
            if (Catalog.Find(p.Kind)?.On != Place.Wall)
                Drop(p, list, room);

        return list;
    }

    /// <summary>What others stand on first.</summary>
    /// <summary>For a new screen size: everything goes to the user's own place, or as near to it as fits.</summary>
    public static void Fit(IReadOnlyList<PropState> props, Room room)
    {
        foreach (var p in props)
            if (p.Home is { } h && p.X == h.ShownX && p.Y == h.ShownY) (p.X, p.Y) = (h.X, h.Y);
        var own = props.Select(p => (p.X, p.Y)).ToList();
        DropAll(props, room);
        for (int i = 0; i < props.Count; i++)
        {
            var (p, (x, y)) = (props[i], own[i]);
            p.Home = p.X == x && p.Y == y ? null : new PropHome(x, y, p.X, p.Y);
        }
    }

    public static void DropAll(IReadOnlyList<PropState> props, Room room)
    {
        foreach (var p in props)
            if (Catalog.Find(p.Kind)?.On is Place.Wall or Place.Floor) Drop(p, props, room);
        foreach (var p in props)
            if (Catalog.Find(p.Kind)?.On is Place.FloorOrShelf or Place.FloorShelfOrBookcase) Drop(p, props, room);
    }

    public static void Drop(PropState prop, IReadOnlyList<PropState> all, Room room)
    {
        var k = Catalog.Find(prop.Kind);
        if (k == null) return;

        double s = room.Scale;
        double w = k.W * s;
        double h = k.H * s;
        prop.X = Math.Clamp(prop.X, 0, Math.Max(0, room.W - w));

        switch (k.On)
        {
            case Place.Floor:
                prop.Y = Math.Max(0, room.Floor - h);
                break;

            case Place.Wall:
                prop.Y = Math.Clamp(prop.Y, 0, Math.Max(0, room.Floor - h));
                break;

            case Place.FloorOrShelf:
            case Place.FloorShelfOrBookcase:
            {
                double cx = prop.X + w / 2.0;
                double bottom = prop.Y + h;
                double? bestY = null;

                foreach (var other in all)
                {
                    if (ReferenceEquals(other, prop) || !CanStandOn(k.On, other.Kind)) continue;
                    var sk = Catalog.Find(other.Kind);
                    if (sk == null) continue;
                    double shelfW = sk.W * s;
                    double shelfH = sk.H * s;
                    if (other.Y < h) continue;
                    if (cx < other.X || cx > other.X + shelfW) continue;
                    if (bottom > other.Y + shelfH) continue;
                    if (bestY == null || other.Y < bestY.Value)
                        bestY = other.Y;
                }

                prop.Y = bestY is { } sy ? sy - h : Math.Max(0, room.Floor - h);
                break;
            }
        }
    }

    public static void MoveBy(PropState prop, double dx, double dy, IReadOnlyList<PropState> all, Room room)
    {
        var k = Catalog.Find(prop.Kind);
        if (k == null) return;

        double s = room.Scale;
        double w = k.W * s;
        double h = k.H * s;
        double oldX = prop.X;
        double oldY = prop.Y;

        var riders = Riders(prop, all, room);

        prop.X = Math.Clamp(oldX + dx, 0, Math.Max(0, room.W - w));
        prop.Y = Math.Clamp(oldY + dy, 0, Math.Max(0, room.Floor - h));

        if (riders.Count > 0)
        {
            double adx = prop.X - oldX;
            double ady = prop.Y - oldY;
            foreach (var rider in riders)
            {
                var rk = Catalog.Find(rider.Kind)!;
                rider.X = Math.Clamp(rider.X + adx, 0, Math.Max(0, room.W - rk.W * s));
                rider.Y = Math.Clamp(rider.Y + ady, 0, Math.Max(0, room.Floor - rk.H * s));
            }
        }
    }

    public static bool Water(PropState prop, DateTime now)
    {
        if (prop.Kind != "plant") return false;
        string today = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (prop.Watered == today) return false;
        prop.Watered = today;
        prop.Stage = Math.Min(3, Math.Max(1, prop.Stage) + 1);
        return true;
    }

    /// <summary>A fallen kumquat for her to chase: she's called to it, so it never counts as visible furniture.</summary>
    public static HouseSpot FruitSpot(string id, double x, Room room) =>
        new(id, id, "fruit", x - 34 * room.Scale, room.Floor, null, "Nudge", null, 0.8, 0, false, false);

    public static List<HouseSpot> Spots(IReadOnlyList<PropState> props, Room room, Func<PropState, bool> visible)
    {
        var spots = new List<HouseSpot>();
        int s = room.Scale;
        foreach (var p in props)
        {
            var k = Catalog.Find(p.Kind);
            if (k == null || k.Spots.Length == 0) continue;
            bool vis = visible(p) && (p.Kind != "bowl" || p.On);
            foreach (var def in k.Spots)
            {
                string id = def.Suffix == null ? p.Id : $"{p.Id}:{def.Suffix}";
                spots.Add(new HouseSpot(
                    id,
                    p.Id,
                    p.Kind,
                    p.X + def.X * s,
                    p.Y + def.Feet * s,
                    def.Clip is { } c ? p.Y + c * s : null,
                    def.Anim,
                    def.Then,
                    def.Seconds,
                    def.ThenSeconds,
                    vis,
                    def.Chase));
            }
        }
        return spots;
    }
}

internal static class Cover
{
    public static bool FullScreen(IEnumerable<(int Left, int Top, int Right, int Bottom)> windows, int screenW, int screenH) =>
        windows.Any(r => r.Left <= 0 && r.Top <= 0 && r.Right >= screenW && r.Bottom >= screenH);

    public static bool Visible(double x, double y, double w, double h,
        IReadOnlyList<(int Left, int Top, int Right, int Bottom)> blockers)
    {
        if (w <= 0 || h <= 0) return false;
        if (blockers.Count == 0) return true;

        // Even grid so an exact half-cover counts as covered (18/36 uncovered -> false).
        const int n = 6;
        int uncovered = 0;
        for (int iy = 0; iy < n; iy++)
        {
            double py = y + (iy + 0.5) * h / n;
            for (int ix = 0; ix < n; ix++)
            {
                double px = x + (ix + 0.5) * w / n;
                bool covered = false;
                foreach (var b in blockers)
                {
                    if (px >= b.Left && px < b.Right && py >= b.Top && py < b.Bottom)
                    {
                        covered = true;
                        break;
                    }
                }
                if (!covered) uncovered++;
            }
        }

        return uncovered * 2 > n * n;
    }
}

internal sealed class YarnBall(double x, double y, double vx, double vy, double w = 18, double h = 13)
{
    private const double Gravity = 2600;
    private const double Bounce = 0.42;
    private const double WallBounce = 0.6;
    private const double BounceMinVy = 80;
    private const double RollFriction = 750;
    private const double MaxSubstep = 1.0 / 120.0;

    private double _vx = vx;
    private double _vy = vy;

    public double X { get; private set; } = x;
    public double Y { get; private set; } = y;
    public bool Resting { get; private set; }

    public void Step(double dt, Room room)
    {
        if (Resting || dt <= 0) return;

        double maxX = Math.Max(0, room.W - w * room.Scale);
        double floorY = Math.Max(0, room.Floor - h * room.Scale);

        int steps = Math.Max(1, (int)Math.Ceiling(dt / MaxSubstep));
        double hDt = dt / steps;

        for (int i = 0; i < steps; i++)
        {
            _vy += Gravity * hDt;
            X += _vx * hDt;
            Y += _vy * hDt;

            if (X < 0)
            {
                X = -X;
                _vx = Math.Abs(_vx) * WallBounce;
            }
            else if (X > maxX)
            {
                X = 2 * maxX - X;
                _vx = -Math.Abs(_vx) * WallBounce;
            }
            X = Math.Clamp(X, 0, maxX);

            if (Y >= floorY)
            {
                Y = floorY;
                if (Math.Abs(_vy) > BounceMinVy)
                {
                    _vy = -Math.Abs(_vy) * Bounce;
                    _vx *= 0.85;
                }
                else
                {
                    _vy = 0;
                    double decel = RollFriction * hDt;
                    if (Math.Abs(_vx) <= decel) _vx = 0;
                    else _vx -= Math.Sign(_vx) * decel;
                }
            }

            if (Y >= floorY && _vy == 0 && _vx == 0)
            {
                Y = floorY;
                Resting = true;
                break;
            }
        }
    }
}
