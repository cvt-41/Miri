using System.IO;
using System.Media;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Miri.Core;

namespace Miri.Home;

/// <summary>The parts of a <see cref="HouseScene"/> that need no windows.</summary>
internal static class SceneRules
{
    public const int LampsOnAString = 9;
    private const int LampStep = 17;   // they hang at x = 8 + 17n

    /// <summary>Which lamp of a string is nearest to this art pixel.</summary>
    public static int LampAt(double x) => Math.Clamp((int)Math.Floor((x + 0.5) / LampStep), 0, LampsOnAString - 1);

    /// <summary>Strings in reading order: beside each other from the left, the ones below each other from the top.</summary>
    public static List<PropState> InOrder(IEnumerable<PropState> strings, Room room) =>
        [.. strings.OrderBy(p => Math.Round(p.X / (75.0 * Math.Max(1, room.Scale)))).ThenBy(p => p.Y).ThenBy(p => p.X)];

    /// <summary>The numbers of the lit lamps, counted from 1 over all strings.</summary>
    public static string Lit(IEnumerable<bool[]> strings) =>
        string.Join(',', strings.SelectMany(s => s).Select((on, i) => on ? i + 1 : 0).Where(i => i > 0));

    /// <summary>From a point to the nearest edge of a rectangle; 0 inside.</summary>
    public static double Distance(double x, double y, double left, double top, double w, double h) =>
        Math.Sqrt(Math.Pow(Math.Max(0, Math.Max(left - x, x - left - w)), 2) + Math.Pow(Math.Max(0, Math.Max(top - y, y - top - h)), 2));

    /// <summary>Where a view is the same as the resting picture, what is there right now shows through.</summary>
    public static uint[] Through(uint[] view, uint[] resting, uint[] now) =>
        view.Length == resting.Length && view.Length == now.Length ? [.. view.Select((c, i) => c == resting[i] ? now[i] : c)] : view;

    /// <summary>The window's lower half without the bar in the middle: it stands open. All its pictures share one frame.</summary>
    public static uint[] Opened(uint[] window, int w)
    {
        var px = (uint[])window.Clone();
        for (int y = 36; y < 60; y++)
            for (int x = 37; x <= 41; x++) px[y * w + x] = window[y * w + (x < 40 ? 36 : 42)];
        return px;
    }

    /// <summary>The next picture, counted from 1.</summary>
    public static int Turn(int at, int count) => at >= count ? 1 : at + 1;

    /// <summary>One more click: "lamp2,box1" + lamp = "lamp2,box1,lamp1".</summary>
    public static void Tap(List<(string Kind, int Times)> taps, string kind)
    {
        if (taps.Count > 0 && taps[^1].Kind == kind) taps[^1] = (kind, Math.Min(99, taps[^1].Times + 1));
        else if (taps.Count < 20) taps.Add((kind, 1));
    }

    public static string Taps(List<(string Kind, int Times)> taps) => string.Join(',', taps.Select(t => t.Kind + t.Times));
}

internal sealed partial class House
{
    private HouseScene? _scene;
    private List<string>? _placed;                                  // needs that were put in the room already
    private readonly Dictionary<PropState, bool[]> _lamps = [];
    private readonly List<(string Kind, int Times)> _taps = [];
    private int _dial;                                              // picture shown, from 1; 0 = no dial
    private List<PropSprite> _dialPictures = [];
    private Dictionary<int, PropSprite> _dialWithHer = [];
    private List<PropSprite> _viewEnter = [], _viewStay = [];
    private string? _viewKind;
    private int _viewStep;                                          // < 0: sliding away
    private string? _herAt;                                         // furniture she is using
    private PropWindow? _paper;
    private PropState? _viewAt;
    private DispatcherTimer? _lampTimer, _dialTimer, _tapTimer, _viewTimer, _shyTimer;

    private static DispatcherTimer After(double seconds, Action what)
    {
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Math.Clamp(seconds, 0.05, 3600)) };
        t.Tick += (_, _) => { t.Stop(); what(); };
        return t;
    }

    private void Report(string id, string? text = null) => _pipe.Send(new HouseMessage(HouseProtocol.Try, Id: id, Text: text));
    private void ReportRoom() => Report("room", _tet ? "tet" : "normal");
    public void ReportReminders() => Report("reminders", _settings.Reminders ? "on" : "off");

    private void ShowScene(HouseScene? scene)
    {
        if (!_tet) scene = null;
        try { Apply(scene); }
        catch (Exception ex) when (ex is FormatException or IOException or NotSupportedException or ArgumentException)
        {
            Logs.Error("House: scene: " + ex.GetType().Name);
            Apply(null);
        }
        var now = HouseClock.Now;
        foreach (var p in _props)
        {
            RefreshSprite(p, now);
            SyncGlow(p, now);
        }
        _layer.ApplyOrder();
        RefreshSpots(sendIfChanged: true);
    }

    private void Apply(HouseScene? scene)
    {
        var before = _scene;
        _scene = scene;

        if (scene?.Needs is { Count: > 0 } needs && (_placed == null || !_placed.SequenceEqual(needs)))
        {
            _placed = needs;
            foreach (var g in needs.GroupBy(k => k))
                for (int have = _props.Count(p => p.Kind == g.Key); have < g.Count(); have++) Add(g.Key);
        }

        if (scene?.Switches == null)
        {
            _lampTimer?.Stop();
            _lamps.Clear();
        }

        if (scene?.Dial is { Pictures.Count: > 0 } dial)
        {
            if (before?.Dial == null)
            {
                _dialPictures = [.. dial.Pictures.Select(p => OnTv(dial, p))];
                _dialWithHer = dial.WithHer?.ToDictionary(p => p.Key, p => OnTv(dial, p.Value)) ?? [];
                _dial = Math.Clamp(dial.Start, 1, _dialPictures.Count);
            }
        }
        else
        {
            _dialTimer?.Stop();
            _dial = 0;
        }

        if (scene?.Taps == null)
        {
            _tapTimer?.Stop();
            _taps.Clear();
        }

        if (scene?.View is { Stay.Count: > 0 } view)
        {
            bool idle = _viewKind == null || _viewStep < 0;
            var at = view.Which == 0 ? First(view.Kind) : AnySeen(view.Kind, view.Which);
            if (idle && view.Shy > 0 && (at == null || MouseNear(at, view.Shy))) Report("view", "no");
            else if (idle)
            {
                if (_viewKind != null && _viewAt != null && _viewAt != at) RefreshSprite(_viewAt, HouseClock.Now);
                _viewAt = at;
                _viewKind = view.Kind;
                _viewEnter = [.. (view.Enter ?? []).Select(Decode)];
                _viewStay = [.. view.Stay.Select(Decode)];
                _viewStep = 0;
                StepView(view.StaySeconds);
                _shyTimer?.Stop();
                if (view.Shy > 0)
                {
                    _shyTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
                    _shyTimer.Tick += (_, _) =>
                    {
                        if (_viewAt == null || !MouseNear(_viewAt, view.Shy)) return;
                        _shyTimer?.Stop();
                        Report("view");
                    };
                    _shyTimer.Start();
                }
            }
        }
        else if (_viewKind != null && _viewStep >= 0)
        {
            _shyTimer?.Stop();
            _viewStep = -Math.Min(_viewStep + 1, _viewEnter.Count) - 1;
            StepView(0);
        }

        ShowPaper(scene?.Papers ?? 0, before?.Papers ?? 0);
    }

    // ------------------------------------------------------------------ clicks

    /// <returns>True when that was all the click does.</returns>
    private bool SceneClick(PropWindow win)
    {
        if (_scene is not { } scene) return false;
        var p = win.State;
        if (p.Kind == "paper")
        {
            Report("paper");
            return true;
        }
        Report("click");

        if (scene.Taps is { } taps && taps.Kinds.IndexOf(p.Kind) is >= 0 and var note)
        {
            SceneRules.Tap(_taps, p.Kind);
            Chime.Play(note);
            _tapTimer?.Stop();
            _tapTimer = After(taps.Quiet, () =>
            {
                string all = SceneRules.Taps(_taps);
                _taps.Clear();
                Report("taps", all);
            });
            _tapTimer.Start();
        }

        if (p.Kind == scene.Switches && p.Kind == "lights")
        {
            var lamps = Lamps(p);
            int n = SceneRules.LampAt(win.ClickX);
            lamps[n] = !lamps[n];
            var now = HouseClock.Now;
            RefreshSprite(p, now);
            SyncGlow(p, now);
            _layer.ApplyOrder();
            _lampTimer?.Stop();
            _lampTimer = After(1.5, () => Report("lights", SceneRules.Lit(
                SceneRules.InOrder(_props.Where(x => x.Kind == "lights" && _windows.ContainsKey(x)), _room).Select(Lamps))));
            _lampTimer.Start();
            return true;
        }

        if (scene.Dial is { } dial && p.Kind == dial.Kind)
        {
            _dial = SceneRules.Turn(_dial, _dialPictures.Count);
            RefreshKind(dial.Kind);
            HoldDial();
            return true;
        }

        if (scene.View != null && p == _viewAt)
        {
            Report("view");
            return true;
        }
        return false;
    }

    private void HoldDial()
    {
        if (_scene?.Dial is not { } dial) return;
        _dialTimer?.Stop();
        _dialTimer = After(dial.Hold, () => Report(dial.Kind, _dial.ToString()));
        _dialTimer.Start();
    }

    /// <summary>She sat down at (or left) some furniture.</summary>
    private void SheIsAt(string? prop)
    {
        _herAt = prop;
        if (_scene?.Dial is not { } dial || !_dialWithHer.ContainsKey(_dial)) return;
        RefreshKind(dial.Kind);
        if (HerKind == dial.Kind) HoldDial();
    }

    private string? HerKind => _props.Find(p => p.Id == _herAt)?.Kind;

    // ------------------------------------------------------------------ pictures

    private void RefreshKind(string kind)
    {
        foreach (var p in _props)
            if (p.Kind == kind) RefreshSprite(p, HouseClock.Now);
    }

    private PropState? _openWindow;
    private DispatcherTimer? _openTimer;

    private void OpenFor(string? id, double seconds)
    {
        if (_props.Find(p => p.Id == id && p.Kind == "window") is not { } window) return;
        _openTimer?.Stop();
        var before = _openWindow;
        _openWindow = window;
        if (before != null && before != window) RefreshSprite(before, HouseClock.Now);
        RefreshSprite(window, HouseClock.Now);
        _openTimer = After(seconds, () =>
        {
            _openWindow = null;
            RefreshSprite(window, HouseClock.Now);
        });
        _openTimer.Start();
    }

    private bool[] Lamps(PropState p)
    {
        if (!_lamps.TryGetValue(p, out var on))
            _lamps[p] = on = [.. Enumerable.Repeat(p.On, SceneRules.LampsOnAString)];
        return on;
    }

    /// <summary>The picture the scene wants for this furniture; null = its own.</summary>
    private PropSprite? SceneSprite(PropState p, bool dim)
    {
        if (p.Kind == _viewKind && p == _viewAt)
        {
            if (ViewPicture() is not { } view || p.Kind != "window" || !_tet || !dim) return ViewPicture();
            var now = PropSprite.Load(Layout.Sprite(p, HouseClock.Now, _lightTick, _tet, _fireTick), _tet);   // the fireworks go on behind it
            return Sprite(SceneRules.Through(view.Pixels, PropSprite.Load("window_night_1", _tet).Pixels, now.Pixels), view.W, view.H);
        }
        if (_scene == null) return null;
        if (_dial > 0 && p.Kind == _scene.Dial?.Kind)
            return HerKind == p.Kind && _dialWithHer.TryGetValue(_dial, out var with) ? with : _dialPictures[_dial - 1];
        if (p.Kind != "lights" || _scene.Switches != "lights") return null;

        var lamps = Lamps(p);
        var off = PropSprite.Load("lights_off", _tet, dim);
        PropSprite[] on = [PropSprite.Load("lights_a", _tet), PropSprite.Load("lights_b", _tet)];   // every other lamp shines in each
        var px = (uint[])off.Pixels.Clone();
        for (int y = 0; y < off.H; y++)
            for (int x = 0; x < off.W; x++)
                if (SceneRules.LampAt(x) is var n && lamps[n]) px[y * off.W + x] = on[n & 1].Pixels[y * off.W + x];
        return Sprite(px, off.W, off.H);
    }

    private static PropSprite Sprite(uint[] px, int w, int h)
    {
        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
        bmp.Freeze();
        return new PropSprite(bmp, px, w, h);
    }

    private static PropSprite Decode(string base64)
    {
        using var ms = new MemoryStream(Convert.FromBase64String(base64));
        BitmapSource src = new PngBitmapDecoder(ms, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0];
        src = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
        var px = new uint[src.PixelWidth * src.PixelHeight];
        src.CopyPixels(px, src.PixelWidth * 4, 0);
        return Sprite(px, src.PixelWidth, src.PixelHeight);
    }

    private PropSprite OnTv(HouseDial dial, string picture)
    {
        var tv = PropSprite.Load("tv_on", _tet);
        var small = Decode(picture);
        var px = (uint[])tv.Pixels.Clone();
        for (int y = 0; y < small.H; y++)
            for (int x = 0; x < small.W; x++)
                if (small.IsOpaque(x, y) && x + dial.X is >= 0 and var tx && tx < tv.W && y + dial.Y is >= 0 and var ty && ty < tv.H)
                    px[ty * tv.W + tx] = small.Pixels[y * small.W + x];
        return Sprite(px, tv.W, tv.H);
    }

    // ------------------------------------------------------------------ the view

    private PropState? First(string? kind) =>
        _props.Where(p => p.Kind == kind && _windows.ContainsKey(p)).MinBy(p => p.Id, StringComparer.Ordinal);

    private PropState? AnySeen(string kind, int which)
    {
        var blockers = _layer.GetAppBlockers();
        var seen = _props.Where(p => p.Kind == kind && _windows.ContainsKey(p) && Catalog.Find(kind) is { } k &&
                                     Cover.Visible(p.X, p.Y, k.W * _room.Scale, k.H * _room.Scale, blockers)).ToList();
        return seen.Count > 0 ? seen[which % seen.Count] : null;
    }

    private bool MouseNear(PropState p, int px) => Catalog.Find(p.Kind) is { } k && System.Windows.Forms.Cursor.Position is var c &&
        SceneRules.Distance(c.X, c.Y, p.X, p.Y, k.W * _room.Scale, k.H * _room.Scale) < px;

    private PropSprite? ViewPicture()
    {
        if (_viewStep < 0) return -_viewStep - 2 is >= 0 and var out_ && out_ < _viewEnter.Count ? _viewEnter[out_] : null;
        return _viewStep < _viewEnter.Count ? _viewEnter[_viewStep] : _viewStay[(_viewStep - _viewEnter.Count) % _viewStay.Count];
    }

    private void StepView(double staySeconds)
    {
        _viewTimer?.Stop();
        if (_viewStep == -1)
        {
            string? kind = _viewKind;
            _viewKind = null;
            if (kind != null) RefreshKind(kind);
            return;
        }
        if (_viewKind != null) RefreshKind(_viewKind);
        _viewTimer = After(_viewStep < _viewEnter.Count ? 0.06 : staySeconds, () =>
        {
            _viewStep++;
            StepView(staySeconds);
        });
        _viewTimer.Start();
    }

    // ------------------------------------------------------------------ her seat and the papers

    private HouseSpot? SeatSpot(IReadOnlyList<(int Left, int Top, int Right, int Bottom)> blockers)
    {
        if (_scene?.Seat is not { } seat || First(seat.Kind) is not { } p || Catalog.Find(p.Kind) is not { } k) return null;
        int s = _room.Scale;
        return new HouseSpot("seat", p.Id, "seat", p.X + seat.X * s, p.Y + seat.Feet * s, null, seat.Anim, null, 60, 0,
            Cover.Visible(p.X, p.Y, k.W * s, k.H * s, blockers), false);
    }

    private const int PaperW = 14, PaperH = 10;

    private void ShowPaper(int papers, int before)
    {
        if (papers == 0)
        {
            _paper?.Close();
            _paper = null;
            return;
        }
        if (_paper == null)
        {
            _paper = new PropWindow(new PropState { Id = "paper", Kind = "paper" }, PaperSprite(), _room.Scale) { Locked = true };
            _paper.Clicked += w => SceneClick(w);
            PlacePaper();
            _paper.Show();
        }
        if (papers != before) _paper.Wobble();
    }

    private void PlacePaper()
    {
        if (_paper == null) return;
        int s = _room.Scale;
        double x = First(_scene?.PaperBy) is { } p ? p.X >= (PaperW + 2) * s ? p.X - (PaperW + 2) * s : p.X + (Catalog.Find(p.Kind)!.W + 2) * s : _room.W / 2.0;
        _paper.SetPosition((int)Math.Clamp(x, 0, Math.Max(0, _room.W - PaperW * s)), _room.Floor - PaperH * s, s);
    }

    private static PropSprite PaperSprite()
    {
        string[] rows =
        [
            ".oooooooooooo.",
            "owwwwwwwwwwwwo",
            "owllllwlllwwwo",
            "owwwwwwwwwwwwo",
            "owlllwllllllwo",
            "owwwwwwwwwwwwo",
            "owllllllwwrrwo",
            "owwwwwwwwwrrwo",
            "osssssssssssso",
            ".oooooooooooo.",
        ];
        var px = rows.SelectMany(r => r).Select(c => c switch
        {
            'o' => 0xFF5A5E6Bu,
            'w' => 0xFFFFF6DFu,
            's' => 0xFFE3CDA4u,
            'l' => 0xFFB9A58Bu,
            'r' => 0xFFD7263Du,
            _ => 0u,
        }).ToArray();
        return Sprite(px, PaperW, PaperH);
    }

    private void CloseScene()
    {
        foreach (var t in new[] { _openTimer, _lampTimer, _dialTimer, _tapTimer, _viewTimer, _shyTimer }) t?.Stop();
        _paper?.Close();
        _paper = null;
    }
}

/// <summary>A short soft bell, a different note for each piece.</summary>
internal static class Chime
{
    private static readonly double[] Notes = [523.25, 587.33, 659.25, 783.99, 880.00];   // C D E G A: they always fit together
    private static readonly SoundPlayer?[] Players = new SoundPlayer?[Notes.Length];

    public static void Play(int note)
    {
        try
        {
            int n = note % Notes.Length;
            (Players[n] ??= new SoundPlayer(new MemoryStream(Wave(Notes[n])))).Play();
        }
        catch (Exception ex) { Logs.Error("House: chime: " + ex.GetType().Name); }   // no sound card
    }

    internal static byte[] Wave(double hertz)
    {
        const int rate = 22050, samples = rate / 2;
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("RIFF"u8); w.Write(36 + samples * 2); w.Write("WAVEfmt "u8); w.Write(16);
        w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(samples * 2);
        for (int i = 0; i < samples; i++)
        {
            double t = i / (double)rate, fade = Math.Min(1, t * 200) * Math.Exp(-7 * t) * Math.Min(1, (samples - i) / 200.0);
            w.Write((short)(3200 * fade * (Math.Sin(2 * Math.PI * hertz * t) + 0.3 * Math.Sin(4 * Math.PI * hertz * t))));
        }
        w.Flush();
        return ms.ToArray();
    }
}
