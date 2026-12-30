using System.Globalization;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Miri.Core;

namespace Miri.Home;

/// <summary>Other colours for the everyday sprites and the room picture.</summary>
internal static class Tint
{
    /// <summary>Anything that isn't "#RRGGBB" is left out; null = the normal colours.</summary>
    public static Dictionary<uint, uint>? Parse(Dictionary<string, string>? colors)
    {
        var map = new Dictionary<uint, uint>();
        foreach (var (from, to) in colors ?? [])
            if (One(from) is { } a && One(to) is { } b) map[a] = b;
        return map.Count == 0 ? null : map;
    }

    private static uint? One(string? s) =>
        s is { Length: 7 } && s[0] == '#' && uint.TryParse(s.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint c) ? 0xFF000000u | c : null;

    public static uint[] Apply(uint[] px, Dictionary<uint, uint>? map)
    {
        if (map == null) return px;
        for (int i = 0; i < px.Length; i++)
            if (map.TryGetValue(px[i], out uint c)) px[i] = c;
        return px;
    }
}

/// <summary>
/// A change is asked for: it's shown first (pale, with a white frame), and nothing moves until the answer is yes.
/// Then one piece after the other slides to its new place.
/// </summary>
internal sealed partial class House
{
    private const double SlideMs = 900;

    /// <summary>What was asked for and where everything would be; null places = nothing moves.</summary>
    private sealed record Change(HouseArrange What, string? Question, List<PropState>? To, HouseMemory? Room);

    private Change? _change;
    private bool _changing;                                        // there was a yes
    private int _asked;                                            // only the newest question counts
    private readonly List<OverlayWindow> _pale = [];
    private readonly Dictionary<PropState, (double X, double Y, double ToX, double ToY, long From)> _slides = [];
    private DispatcherTimer? _slideTimer;
    private PropState? _tilted;                                    // a picture that hangs askew; never saved

    /// <summary>Other colours, another wall or theme.</summary>
    public event Action? LookChanged;

    private async void OnArrange(HouseArrange? what, string? question)
    {
        if (what == null) return;
        int asked = ++_asked;
        Settle();
        if (what.Do != "straighten") Straighten();
        try
        {
            // reading the icons asks Explorer: not on this thread
            var icons = what.Do is "tidy" or "look" or "surprise" or "move" ? await Task.Run(() => DesktopLayer.Icons()) : [];
            if (_disposed != 0 || asked != _asked) return;
            Settle();   // something may have been moved meanwhile
            Preview(what, question, icons);
        }
        catch (Exception ex)
        {
            Logs.Error("House: arrange: " + ex);
            _pipe.Send(new HouseMessage(HouseProtocol.Preview, Id: question, Text: "none"));
        }
    }

    private void Preview(HouseArrange what, string? question, List<(int Left, int Top, int Right, int Bottom)> icons)
    {
        void Say(string text, List<HouseSpot>? spots = null) => _pipe.Send(new HouseMessage(HouseProtocol.Preview, Spots: spots, Id: question, Text: text));

        if (_settings.Locked && what.Do is not ("lamp-on" or "lamp-off" or "straighten")) { Say("locked"); return; }
        if (what.Do is not ("tidy" or "look" or "surprise" or "move" or "undo"))
        {
            if (ForSmall(what.Do) is not { } one) { Say("none"); return; }
            _change = new Change(what, question, null, null);
            Say("ok", [SpotOf(one)]);
            return;
        }

        if (what.Look?.Theme == "tet") PlaceTetOnce();   // so that they are part of the plan
        bool tet = what.Do == "look" ? what.Look?.Theme == "tet" : _tet;
        var now = _props.Where(p => Catalog.Find(p.Kind) != null && (tet || !Catalog.IsTet(p.Kind))).ToList();   // what's hidden stays where it is
        HouseMemory? room = null;
        List<PropState>? to;
        switch (what.Do)
        {
            case "tidy": to = HouseArranger.Tidy(now, _room, icons); break;
            case "surprise": to = HouseArranger.Surprise(now, _room, icons, Random.Shared); break;
            case "move": to = HouseArranger.MoveOne(now, _room, icons, what.Kind ?? "", what.Way ?? ""); break;
            case "look" when what.Look is { } look:
                to = HouseArranger.Look(now, _room, icons, look.Order ?? []);
                // the everyday colours only show in the everyday room; "auto" goes on with the seasons
                string theme = _settings.IsTet == (look.Theme == "tet") ? _settings.Theme
                    : look.Theme != "tet" ? "everyday" : _settings.LastTheme == "tet" ? "auto" : "tet";
                room = look.Theme == "tet" ? new(_settings.Wall, _settings.Floor, theme, _settings.Colors, [])
                    : new("cream", "oak", theme, look.Colors, []);
                break;
            case "undo" when _settings.Undo is [.., var last]:
                to = HouseArranger.Before(_props, last, _room);
                room = last;
                break;
            default: to = null; break;
        }
        if (to == null) { Say("none"); return; }

        var moved = HouseArranger.Moved(_props, to);
        bool looks = room != null && !(room.Wall == _settings.Wall && room.Floor == _settings.Floor && room.Theme == _settings.Theme && Same(room.Colors, _settings.Colors));
        if (moved.Count == 0 && !looks)
        {
            if (what.Do != "undo") { Say("same"); return; }
            _settings.Undo.RemoveAt(_settings.Undo.Count - 1);   // it is like that already: the one before
            SaveSettings();
            Preview(what, question, icons);
            return;
        }

        _change = new Change(what, question, to, room);
        bool tetThen = room == null ? _tet : room.Theme == "tet" || room.Theme == "auto" && _settings.LastTheme == "tet";
        var tint = tetThen ? null : Tint.Parse(room != null ? room.Colors : _settings.Colors);
        // back to the everyday room: the Tết pieces go away, there is nothing to show of them
        var seen = _props.Where(p => moved.Contains(p.Id) && _windows.ContainsKey(p) && (tetThen || !Catalog.IsTet(p.Kind))).ToList();
        foreach (var p in seen)
        {
            var target = to.Find(x => x.Id == p.Id)!;
            var win = new OverlayWindow(Pale(PropSprite.Load(Layout.Sprite(p, HouseClock.Now, _lightTick, tetThen, _fireTick), tetThen, plain: true), tint), (int)Math.Round(target.X) - _room.Scale, (int)Math.Round(target.Y) - _room.Scale, _room.Scale);
            _pale.Add(win);
            win.Show();
        }
        _layer.ApplyOrder();
        Say("ok", [.. seen.Where(p => !RidesAlong(p, to)).Select(SpotOf)]);
    }

    private static bool Same(Dictionary<string, string>? a, Dictionary<string, string>? b) =>
        (a?.Count ?? 0) == (b?.Count ?? 0) && (a ?? []).All(c => b!.GetValueOrDefault(c.Key) == c.Value);

    private HouseSpot SpotOf(PropState p)
    {
        var k = Catalog.Find(p.Kind)!;
        return new(p.Id, p.Id, p.Kind, p.X, p.Y + k.H * _room.Scale, null, "Sit", null, 0, 0, true, false);
    }

    /// <summary>It stands on something that goes the same way.</summary>
    private bool RidesAlong(PropState p, List<PropState> to)
    {
        (double, double) By(PropState s) => to.Find(t => t.Id == s.Id) is { } t ? (Math.Round(t.X - s.X), Math.Round(t.Y - s.Y)) : (0, 0);
        return _props.Exists(s => s != p && Layout.Riders(s, _props, _room).Contains(p) && By(s) == By(p) && By(s) != (0, 0));
    }

    /// <summary>The new place, seen through, in a white frame one pixel around it.</summary>
    private static BitmapSource Pale(PropSprite s, Dictionary<uint, uint>? tint)
    {
        int w = s.W + 2, h = s.H + 2;
        var from = Tint.Apply((uint[])s.Pixels.Clone(), tint);
        var px = new uint[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (x == 0 || y == 0 || x == w - 1 || y == h - 1) { px[y * w + x] = 0xFFFFFFFFu; continue; }
                uint c = from[(y - 1) * s.W + x - 1];
                if (c >> 24 != 0) px[y * w + x] = (c & 0xFFFFFFu) | 0x73000000u;
            }
        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
        bmp.Freeze();
        return bmp;
    }

    // ------------------------------------------------------------------ yes or no

    private void OnApply(string? id)
    {
        if (_change is not { } change) return;
        if (change.To is not { } to)
        {
            _change = null;
            DoSmall(change.What.Do);
            return;
        }
        if (!_changing)
        {
            _changing = true;
            ClosePale();
            if (change.What.Do == "undo") _settings.Undo.RemoveAt(_settings.Undo.Count - 1);
            else HouseArranger.Remember(_settings, _props);
            if (change.Room is { } room) SetLook(room);
            SaveSettings();
        }
        var now = _props.Where(p => id == null || p.Id == id).ToList();
        foreach (var p in now.Concat(now.SelectMany(p => Layout.Riders(p, _props, _room))).Distinct().ToList()) Slide(p, to);
        if (id != null) return;
        _change = null;
        _changing = false;
        if (_slides.Count == 0) Arrived();
    }

    private void OnCancel()
    {
        Straighten();
        if (_changing) { Settle(); return; }
        _asked++;
        _change = null;
        ClosePale();
    }

    private void ClosePale()
    {
        foreach (var win in _pale)
            try { win.Close(); } catch { }
        _pale.Clear();
    }

    private void Slide(PropState p, List<PropState> to)
    {
        if (_slides.ContainsKey(p) || to.Find(t => t.Id == p.Id) is not { } t || t.X == p.X && t.Y == p.Y) return;
        CloseLixi(p);
        _activeYarn.Remove(p);
        _slides[p] = (p.X, p.Y, t.X, t.Y, Environment.TickCount64);
        if (_slideTimer == null)
        {
            _slideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _slideTimer.Tick += (_, _) => OnSlideTick();
        }
        _slideTimer.Start();
    }

    private void OnSlideTick()
    {
        long now = Environment.TickCount64;
        foreach (var (p, s) in _slides.ToList())
        {
            double t = (now - s.From) / SlideMs;
            if (t >= 1)
            {
                (p.X, p.Y) = (s.ToX, s.ToY);
                _slides.Remove(p);
                continue;
            }
            t = t * t * (3 - 2 * t);
            (p.X, p.Y) = (s.X + (s.ToX - s.X) * t, s.Y + (s.ToY - s.Y) * t);
        }
        SyncAllPositions();
        if (_slides.Count == 0)
        {
            _slideTimer!.Stop();
            Arrived();
        }
        else if (now - _lastDragSpotsMs >= SpotsWhileDraggingMs)   // who sits on it comes along
        {
            _lastDragSpotsMs = now;
            RefreshSpots(sendIfChanged: true);
        }
    }

    private void Arrived()
    {
        SyncAllPositions();
        SaveSettings();
        RefreshSpots(sendIfChanged: true);
    }

    /// <summary>Something else moves things now, or the house closes: a question is off, a change that began is done at once.</summary>
    private void Settle(PropState? except = null)
    {
        ClosePale();
        var change = _change;
        bool changing = _changing;
        (_change, _changing) = (null, false);
        if (change != null && !changing) _pipe.Send(new HouseMessage(HouseProtocol.Cancel, Id: change.Question));
        if (_slides.Count == 0 && !(changing && change != null)) return;
        List<PropState> held = except == null ? [] : [except, .. Layout.Riders(except, _props, _room)];
        foreach (var (p, s) in _slides)
            if (!held.Contains(p)) (p.X, p.Y) = (s.ToX, s.ToY);
        _slides.Clear();
        _slideTimer?.Stop();
        if (changing)
            foreach (var p in _props)
                if (!held.Contains(p) && change?.To?.Find(t => t.Id == p.Id) is { } t) (p.X, p.Y) = (t.X, t.Y);
        Arrived();
    }

    private void SetLook(HouseMemory room)
    {
        _settings.AutoAgain = room.Theme != "auto" && (_settings.AutoAgain || _settings.Theme == "auto");
        (_settings.Wall, _settings.Floor, _settings.Theme) = (room.Wall, room.Floor, room.Theme);
        _settings.Colors = room.Colors;
        PropSprite.Colors = Tint.Parse(room.Colors);
        var now = HouseClock.Now;
        foreach (var p in _props) RefreshSprite(p, now);
        LookChanged?.Invoke();
    }

    // ------------------------------------------------------------------ small things, nothing moves

    private PropState? ForSmall(string what)
    {
        var now = HouseClock.Now;
        PropState? First(string kind, Func<PropState, bool>? that = null) => _props.Find(p => p.Kind == kind && _windows.ContainsKey(p) && (that == null || that(p)));
        return what switch
        {
            "water" => First("plant", p => p.Watered != now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            "lamp-on" => now.Hour is >= 18 and < 21 ? First("lamp", p => !p.On) : null,
            "lamp-off" => First("lamp", p => p.On),
            "fruit" => First("kumquat") == null ? null : First("bowl", p => !p.On),
            "tilt" => _tilted == null ? First("picture") : null,
            "straighten" => _tilted is { } t && _windows.ContainsKey(t) ? t : null,
            _ => null,
        };
    }

    private void Straighten()
    {
        if (_tilted is not { } p) return;
        _tilted = null;
        RefreshSprite(p, HouseClock.Now);
    }

    private void DoSmall(string what)
    {
        if (ForSmall(what) is not { } p) return;
        var now = HouseClock.Now;
        switch (what)
        {
            case "water": Layout.Water(p, now); break;
            case "fruit": p.On = true; break;
            case "tilt": _tilted = p; break;
            case "straighten": _tilted = null; break;
            default:
                foreach (var lamp in _props.Where(x => x.Kind == "lamp"))
                {
                    lamp.On = what == "lamp-on";
                    RefreshSprite(lamp, now);
                    SyncGlow(lamp, now);
                }
                _layer.ApplyOrder();
                break;
        }
        RefreshSprite(p, now);
        SaveSettings();
        RefreshSpots(sendIfChanged: true);
    }

    /// <summary>A few degrees around its nail, on a bigger canvas so that no corner is lost.</summary>
    internal static PropSprite Askew(PropSprite s, double degrees = 9)
    {
        const int more = 6;
        int w = s.W + 2 * more, h = s.H + 2 * more;
        double a = degrees * Math.PI / 180, cos = Math.Cos(a), sin = Math.Sin(a), cx = s.W / 2.0, cy = 2;
        var px = new uint[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double dx = x + 0.5 - more - cx, dy = y + 0.5 - more - cy;
                int sx = (int)Math.Floor(cx + dx * cos + dy * sin), sy = (int)Math.Floor(cy - dx * sin + dy * cos);
                if ((uint)sx < (uint)s.W && (uint)sy < (uint)s.H) px[y * w + x] = s.Pixels[sy * s.W + sx];
            }
        var flat = Sprite(px, w, h);
        return new PropSprite(flat.Bitmap, px, w, h) { Margin = more };
    }
}
