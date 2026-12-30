using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Miri.Core;
using Miri.Pet;

namespace Miri.Home;

internal sealed partial class House : IDisposable
{
    /// <summary>Optional hook for local, uncommitted extensions; compiles to nothing without one.</summary>
    partial void AddLocalWindows(List<IntPtr> backToFront);

    private sealed class TankAnim(bool dart, long startMs)
    {
        public bool Dart { get; } = dart;
        public long StartMs { get; } = startMs;
    }

    private sealed class FallingKumquat(OverlayWindow win, YarnBall ball)
    {
        public OverlayWindow Win { get; } = win;
        public YarnBall Ball { get; set; } = ball;
        public bool Pushed { get; set; }
        public long RestSinceMs { get; set; }
        public bool ForMiri { get; init; }        // she shook the tree: she may chase it
        public HouseSpot? Spot { get; set; }      // while she's called to it
    }

    private sealed class FallingPetal(
        OverlayWindow win,
        double startX,
        double startY,
        double endY,
        double swayAmp,
        double swayFreq,
        double phase,
        double durationMs,
        long startMs)
    {
        public OverlayWindow Win { get; } = win;
        public double StartX { get; } = startX;
        public double StartY { get; } = startY;
        public double EndY { get; } = endY;
        public double SwayAmp { get; } = swayAmp;
        public double SwayFreq { get; } = swayFreq;
        public double Phase { get; } = phase;
        public double DurationMs { get; } = durationMs;
        public long StartMs { get; } = startMs;
    }

    private const int MaxFallingKumquats = 5;
    private const int SpotsWhileDraggingMs = 30;

    private static readonly (int X, int Y)[] KumquatFruits =
    [
        (19, 6), (26, 11), (13, 14), (21, 17), (31, 19),
        (8, 23), (16, 25), (27, 27), (35, 29),
        (6, 33), (20, 34), (13, 38), (30, 37),
    ];

    private static readonly string[] FishOrange =
    [
        "o...oo.",
        "aoooaao",
        "aaaaapa",
        "aoaaaa.",
        "o......",
    ];

    private static readonly string[] FishPink =
    [
        ".oo...o",
        "oaaaooa",
        "apaaaaa",
        ".aaaaoa",
        "......o",
    ];

    private readonly HouseSettings _settings;
    private readonly List<PropState> _props;
    private readonly Action _requestQuit;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;

    private readonly Dictionary<PropState, PropWindow> _windows = new();
    private readonly Dictionary<PropState, OverlayWindow> _glows = new();
    private readonly Dictionary<PropState, YarnBall> _activeYarn = new();
    private readonly Dictionary<PropState, TankAnim> _tankAnims = new();
    private readonly Dictionary<PropState, (WishWindow Win, DispatcherTimer Timer)> _wishes = new();
    private readonly List<FallingKumquat> _fallingKumquats = [];
    private readonly List<FallingPetal> _petals = [];
    private readonly List<OverlayWindow> _fireworkPool = [];
    private readonly List<(long TickMs, double X, double Y)> _yarnSamples = new();

    private readonly DesktopLayer _layer;
    private readonly HousePipe _pipe;
    private readonly DispatcherTimer _minuteTimer;
    private readonly DispatcherTimer _lightsTimer;
    private readonly DispatcherTimer _windowTimer;
    private readonly DispatcherTimer _coverTimer;
    private readonly DispatcherTimer _yarnTimer;
    private readonly DispatcherTimer _tankTimer;
    private readonly DispatcherTimer _effectTimer;
    private readonly DispatcherTimer _fireworkStartTimer;
    private readonly DispatcherTimer _fireworkTickTimer;

    private Room _room;
    private bool _tet;
    private int _lightTick;
    private int _fireTick;
    private bool _wasNight;
    private bool _miriHere;
    private long _lastYarnTickMs;
    private long _lastEffectTickMs;
    private long _lastFireworkTickMs;
    private long _lastFullScreenCheckMs;
    private long _lastDragSpotsMs;
    private int _playedFireworksYear;
    private int _fruits;
    private FireworkShow? _fireworkShow;
    private BitmapSource[]? _fireworkFrames;
    private List<HouseSpot> _spotsSnapshot = [];
    private int _disposed;

    public bool MiriHere => _miriHere;
    public event Action? MiriHereChanged;
    public event Action? DayNightChanged;
    public event Action<string>? ThemeReceived;

    public bool Tet
    {
        get => _tet;
        set => SetTet(value);
    }

    public bool Locked
    {
        get => _settings.Locked;
        set
        {
            if (_settings.Locked == value) return;
            _settings.Locked = value;
            if (value) Settle();   // a question that is still open is off
            foreach (var win in _windows.Values) win.Locked = value;
        }
    }

    public House(HouseSettings settings, Room room, Action requestQuit)
    {
        _settings = settings;
        _room = room;
        _requestQuit = requestQuit;
        _tet = _settings.IsTet;
        PropSprite.Colors = Tint.Parse(_settings.Colors);

        if (_settings.Props == null)
            _settings.Props = Layout.Default(_room);
        _props = _settings.Props;

        foreach (var p in _props)
            if (p.Kind == "lixi") p.On = false;

        if (_tet) PlaceTetOnce();

        DropAllKnown();

        var now = HouseClock.Now;
        _wasNight = Layout.IsNight(now);
        if (_settings.LampAtDusk && _wasNight)
        {
            foreach (var p in _props)
                if (p.Kind == "lamp") p.On = true;
        }

        foreach (var p in _props)
        {
            if (Catalog.Find(p.Kind) == null || !IsVisibleInTheme(p)) continue;
            CreatePropWindow(p, now);
        }

        _layer = new DesktopLayer(GetOrderedHandles);
        _layer.ApplyOrder();

        _spotsSnapshot = BuildSpots(includeBlockers: true);

        _pipe = new HousePipe(HouseProtocol.PipeName, () => Volatile.Read(ref _spotsSnapshot));
        _pipe.Received += OnPipeMessage;
        _pipe.ConnectionChanged += OnPipeConnectionChanged;
        _pipe.Start();

        _layer.DesktopShownChanged += OnDesktopShownChanged;
        HouseClock.Changed += OnClockChanged;

        _minuteTimer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        _minuteTimer.Tick += (_, _) => OnMinuteTick();
        _minuteTimer.Start();

        _lightsTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        _lightsTimer.Tick += (_, _) => OnLightsTick();
        SyncLightsTimer();

        _windowTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _windowTimer.Tick += (_, _) => OnWindowTick();
        SyncWindowTimer(now);

        _coverTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _coverTimer.Tick += (_, _) => RefreshSpots(sendIfChanged: true);

        _yarnTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _yarnTimer.Tick += (_, _) => OnYarnTick();

        _tankTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _tankTimer.Tick += (_, _) => OnTankTick();

        _effectTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _effectTimer.Tick += (_, _) => OnEffectTick();

        _fireworkStartTimer = new DispatcherTimer();
        _fireworkStartTimer.Tick += (_, _) =>
        {
            _fireworkStartTimer.Stop();
            PlanFireworks();
        };

        _fireworkTickTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        _fireworkTickTimer.Tick += (_, _) => OnFireworkTick();

        PlanFireworks();
    }

    private void PlaceTetOnce()
    {
        if (_settings.TetPlaced) return;
        Layout.PlaceTet(_props, _room);
        _settings.TetPlaced = true;
        SaveSettings();
    }

    public void SetTet(bool tet)
    {
        if (_disposed != 0 || _tet == tet) return;
        _tet = tet;
        var now = HouseClock.Now;

        CloseAllWishes();

        if (!_tet) ShowScene(null);
        ReportRoom();

        if (!_tet)
        {
            StopFireworks();
            ClearEffects();
            foreach (var p in _props)
            {
                if (!Catalog.IsTet(p.Kind)) continue;
                if (_glows.Remove(p, out var glow))
                    try { glow.Close(); } catch { }
                if (_windows.Remove(p, out var win))
                    try { win.Close(); } catch { }
                _tankAnims.Remove(p);
            }
        }
        else
        {
            PlaceTetOnce();
            foreach (var p in _props)
                if (Catalog.IsTet(p.Kind) && !_windows.ContainsKey(p))
                    CreatePropWindow(p, now);
        }

        foreach (var p in _props)
        {
            if (!_windows.ContainsKey(p)) continue;
            RefreshSprite(p, now);
            SyncGlow(p, now);
            if (p.Kind == "tank" && _tankAnims.TryGetValue(p, out var anim) && !anim.Dart)
                RenderFoodTick(p, anim, Environment.TickCount64);
        }

        SyncLightsTimer();
        SyncWindowTimer(now);
        PlanFireworks();
        _layer.ApplyOrder();
        RefreshSpots(sendIfChanged: true);
    }

    public void OnRoomChanged(Room newRoom)
    {
        if (_disposed != 0) return;

        Settle();
        StopFireworks();
        ClearEffects();
        _activeYarn.Clear();
        _yarnTimer.Stop();

        _room = newRoom;
        DropAllKnown();
        SyncAllPositions();
        foreach (var (p, (wish, _)) in _wishes)
        {
            var k = Catalog.Find(p.Kind);
            if (k != null) wish.UpdateAnchor(p.X, p.Y, k.W * _room.Scale, k.H * _room.Scale, _room);
        }
        _layer.ApplyOrder();
        RefreshSpots(sendIfChanged: true);
    }

    public void Add(string kind)
    {
        if (_disposed != 0) return;
        Settle();
        var p = Layout.Add(kind, _props, _room);
        if (p == null) return;

        var now = HouseClock.Now;
        if (p.Kind == "lamp") p.On = _settings.LampAtDusk && Layout.IsNight(now);
        if (IsVisibleInTheme(p)) CreatePropWindow(p, now);
        _layer.ApplyOrder();
        SyncLightsTimer();
        SyncWindowTimer(now);
        SaveSettings();
        RefreshSpots(sendIfChanged: true);
    }

    public void Clear()
    {
        if (_disposed != 0) return;
        Settle();
        _tilted = null;

        _lightsTimer.Stop();
        _windowTimer.Stop();
        _yarnTimer.Stop();
        _tankTimer.Stop();
        _effectTimer.Stop();
        CloseAllWishes();
        ClearEffects();
        _activeYarn.Clear();
        _tankAnims.Clear();
        _yarnSamples.Clear();

        foreach (var glow in _glows.Values)
            try { glow.Close(); } catch { }
        _glows.Clear();

        foreach (var win in _windows.Values)
            try { win.Close(); } catch { }
        _windows.Clear();

        if (_tet) _props.Clear();
        else _props.RemoveAll(p => !Catalog.IsTet(p.Kind));

        SaveSettings();
        RefreshSpots(sendIfChanged: true);
    }

    public void CallMiri()
    {
        if (_disposed != 0 || !_pipe.Connected) return;
        RefreshSpots(sendIfChanged: true);
        var visible = _spotsSnapshot.Where(s => s.Visible).ToList();
        if (visible.Count == 0) return;
        var pick = visible[Random.Shared.Next(visible.Count)];
        _pipe.Send(new HouseMessage(HouseProtocol.Call, Id: pick.Prop));
    }

    private bool IsVisibleInTheme(PropState p) => _tet || !Catalog.IsTet(p.Kind);

    private PropSprite LoadPropSprite(PropState p, DateTime now)
    {
        string name = Layout.Sprite(p, now, _lightTick, _tet, _fireTick);
        if (SceneSprite(p, Layout.IsNight(now)) is { } other) return other;
        if (p == _openWindow && PropSprite.Load(name, _tet) is var shut) return Sprite(SceneRules.Opened(shut.Pixels, shut.W), shut.W, shut.H);
        bool dim = Layout.IsNight(now) && !Layout.IsLight(name);
        var sprite = PropSprite.Load(name, _tet, dim);
        return p == _tilted ? Askew(sprite) : sprite;
    }

    private void CreatePropWindow(PropState p, DateTime now)
    {
        try
        {
            var sprite = LoadPropSprite(p, now);
            var win = new PropWindow(p, sprite, _room.Scale) { Locked = _settings.Locked };
            win.Clicked += OnPropClicked;
            win.DragStarted += OnPropDragStarted;
            win.Dragged += OnPropDragged;
            win.DragEnded += OnPropDragEnded;
            win.PutAwayRequested += OnPropPutAway;
            _windows[p] = win;
            win.Show();
            SyncGlow(p, now);
        }
        catch (Exception ex)
        {
            Logs.Error($"House: could not load prop '{p.Id}' ({p.Kind}): {ex.Message}");
        }
    }

    private List<IntPtr> GetOrderedHandles()
    {
        var handles = new List<IntPtr>(_props.Count + _glows.Count + _fallingKumquats.Count + _petals.Count + _wishes.Count + _fireworkPool.Count);
        foreach (var p in _props)
        {
            if (_glows.TryGetValue(p, out var glow) && glow.Handle != IntPtr.Zero)
                handles.Add(glow.Handle);
            if (_windows.TryGetValue(p, out var win) && win.Handle != IntPtr.Zero)
                handles.Add(win.Handle);
        }
        if (_paper is { } paper && paper.Handle != IntPtr.Zero) handles.Add(paper.Handle);
        foreach (var k in _fallingKumquats)
            if (k.Win.Handle != IntPtr.Zero) handles.Add(k.Win.Handle);
        foreach (var pt in _petals)
            if (pt.Win.Handle != IntPtr.Zero) handles.Add(pt.Win.Handle);
        foreach (var (wish, _) in _wishes.Values)
            if (wish.Handle != IntPtr.Zero) handles.Add(wish.Handle);
        foreach (var pale in _pale)
            if (pale.Handle != IntPtr.Zero) handles.Add(pale.Handle);
        foreach (var fw in _fireworkPool)
            if (fw.Handle != IntPtr.Zero) handles.Add(fw.Handle);   // hidden ones too: they keep their place when shown again
        AddLocalWindows(handles);
        return handles;
    }

    private void DropAllKnown() => Layout.Fit(_props, _room);

    private void SyncAllPositions()
    {
        foreach (var (p, win) in _windows)
        {
            win.SetPosition((int)Math.Round(p.X), (int)Math.Round(p.Y), _room.Scale);
            if (_glows.TryGetValue(p, out var glow))
            {
                var (gx, gy) = GlowOffset(p);
                glow.SetPosition(gx, gy, _room.Scale);
            }
        }
        PlacePaper();
    }

    private (int X, int Y) GlowOffset(PropState p) =>
        p.Kind == "lights"
            ? ((int)Math.Round(p.X) - 3 * _room.Scale, (int)Math.Round(p.Y) - 3 * _room.Scale)
            : ((int)Math.Round(p.X) - 48 * _room.Scale, (int)Math.Round(p.Y) - 50 * _room.Scale);

    private void SyncGlow(PropState p, DateTime now)
    {
        if (p.Kind == "lamp")
        {
            if (p.On && _windows.ContainsKey(p))
            {
                var bmp = OverlayArt.LampGlow(_tet);
                var (gx, gy) = GlowOffset(p);
                if (!_glows.TryGetValue(p, out var glow))
                {
                    glow = new OverlayWindow(bmp, gx, gy, _room.Scale);
                    _glows[p] = glow;
                    glow.Show();
                }
                else
                {
                    glow.SetBitmap(bmp);
                    glow.SetPosition(gx, gy, _room.Scale);
                }
            }
            else if (_glows.Remove(p, out var existing))
            {
                existing.Close();
            }
        }
        else if (p.Kind == "lights")
        {
            bool[]? lamps = _scene?.Switches == "lights" ? Lamps(p) : null;
            if (_tet && Layout.IsNight(now) && (lamps?.Contains(true) ?? p.On) && _windows.ContainsKey(p))
            {
                var bmp = lamps != null ? OverlayArt.LanternHalo(n => lamps[n]) : OverlayArt.LanternHalo(_lightTick & 1);
                var (gx, gy) = GlowOffset(p);
                if (!_glows.TryGetValue(p, out var glow))
                {
                    glow = new OverlayWindow(bmp, gx, gy, _room.Scale);
                    _glows[p] = glow;
                    glow.Show();
                }
                else
                {
                    glow.SetBitmap(bmp);
                    glow.SetPosition(gx, gy, _room.Scale);
                }
            }
            else if (_glows.Remove(p, out var existing))
            {
                existing.Close();
            }
        }
    }

    private void RefreshSprite(PropState p, DateTime now)
    {
        if (!_windows.TryGetValue(p, out var win) || !IsVisibleInTheme(p)) return;   // about to close
        try
        {
            win.UpdateSprite(LoadPropSprite(p, now));
        }
        catch (Exception ex)
        {
            Logs.Error($"House: could not load sprite for '{p.Id}' ({p.Kind}): {ex.Message}");
        }
    }

    private void OnPropClicked(PropWindow win)
    {
        if (_disposed != 0) return;
        if (SceneClick(win)) return;
        var p = win.State;
        var now = HouseClock.Now;

        switch (p.Kind)
        {
            case "bowl":
                bool wasEmpty = !p.On;
                p.On = true;
                RefreshSprite(p, now);
                if (wasEmpty)
                {
                    SaveSettings();
                    RefreshSpots(sendIfChanged: true);
                }
                _pipe.Send(new HouseMessage(HouseProtocol.Call, Id: p.Id));
                break;

            case "tv":
                p.On = !p.On;
                RefreshSprite(p, now);
                SaveSettings();
                break;

            case "lamp":
                p.On = !p.On;
                RefreshSprite(p, now);
                SyncGlow(p, now);
                _layer.ApplyOrder();
                SaveSettings();
                break;

            case "lights":
                p.On = !p.On;
                RefreshSprite(p, now);
                SyncGlow(p, now);
                _layer.ApplyOrder();
                SyncLightsTimer();
                SaveSettings();
                break;

            case "plant":
                if (Layout.Water(p, now))
                {
                    RefreshSprite(p, now);
                    SaveSettings();
                }
                break;

            case "tank":
                StartTankAnim(p, dart: false);
                break;

            case "kumquat":
                ShakeKumquat(p, now);
                break;

            case "lixi":
                if (p.On) CloseLixi(p);
                else OpenLixi(p, now);
                break;

            case "yarn":
            case "picture":
            case "banner":
                break;

            default:
                _pipe.Send(new HouseMessage(HouseProtocol.Call, Id: p.Id));
                break;
        }
    }

    private void OnPropDragStarted(PropWindow win)
    {
        if (_disposed != 0) return;
        var p = win.State;
        Settle(except: p);

        if (p.Kind == "lixi") CloseLixi(p);

        if (p.Kind == "yarn")
        {
            _activeYarn.Remove(p);
            if (_activeYarn.Count == 0) _yarnTimer.Stop();
            _yarnSamples.Clear();
            _yarnSamples.Add((Environment.TickCount64, p.X, p.Y));
        }

        if (p.Kind != "rug")
        {
            var riders = Layout.Riders(p, _props, _room);
            foreach (var r in riders)
                if (r.Kind == "lixi") CloseLixi(r);
            _props.Remove(p);
            _props.Add(p);
            foreach (var r in riders)
            {
                _props.Remove(r);
                _props.Add(r);
            }
            _layer.ApplyOrder();
        }
    }

    private void OnPropDragged(PropWindow win, int dx, int dy)
    {
        if (_disposed != 0) return;
        var p = win.State;
        Layout.MoveBy(p, dx, dy, _props, _room);
        SyncAllPositions();

        if (p.Kind == "yarn")
        {
            long now = Environment.TickCount64;
            _yarnSamples.Add((now, p.X, p.Y));
            while (_yarnSamples.Count > 2 && now - _yarnSamples[0].TickMs > 250)
                _yarnSamples.RemoveAt(0);
        }

        // she rides along on it
        if (_pipe.Connected && Environment.TickCount64 - _lastDragSpotsMs >= SpotsWhileDraggingMs)
        {
            RefreshSpots(sendIfChanged: true);
            _lastDragSpotsMs = Environment.TickCount64;
        }
    }

    private void OnPropDragEnded(PropWindow win)
    {
        if (_disposed != 0) return;
        var p = win.State;

        if (p.Kind == "yarn")
        {
            var (vx, vy) = ComputeThrowVelocity();
            _yarnSamples.Clear();
            LaunchYarn(p, vx, vy);
            return;
        }

        Layout.Drop(p, _props, _room);
        foreach (var other in _props)
            if (Catalog.Find(other.Kind) is { } ok && Layout.CanStandOn(ok.On, p.Kind))
                Layout.Drop(other, _props, _room);

        SyncAllPositions();
        SaveSettings();
        RefreshSpots(sendIfChanged: true);
    }

    private void OnPropPutAway(PropWindow win)
    {
        if (_disposed != 0) return;
        var p = win.State;
        Settle();
        if (p == _tilted) _tilted = null;

        CloseLixi(p);
        _activeYarn.Remove(p);
        if (_activeYarn.Count == 0) _yarnTimer.Stop();
        _tankAnims.Remove(p);
        if (_tankAnims.Count == 0) _tankTimer.Stop();

        if (_glows.Remove(p, out var glow)) glow.Close();
        if (_windows.Remove(p, out var w)) w.Close();
        _props.Remove(p);

        bool droppedAny = false;
        foreach (var other in _props)
        {
            if (Catalog.Find(other.Kind) is { } ok && Layout.CanStandOn(ok.On, p.Kind))
            {
                Layout.Drop(other, _props, _room);
                droppedAny = true;
            }
        }
        if (droppedAny) SyncAllPositions();

        SyncLightsTimer();
        SyncWindowTimer(HouseClock.Now);
        SaveSettings();
        RefreshSpots(sendIfChanged: true);
    }

    private void OpenLixi(PropState p, DateTime now)
    {
        if (!_windows.ContainsKey(p)) return;
        CloseWish(p);
        p.On = true;
        RefreshSprite(p, now);

        int year = SeasonCalendar.Tet(now)?.Mung1.Year ?? SeasonCalendar.NextTet(now)?.Year ?? now.Year;
        bool vi = !MiriSettings.Load().English;
        var (wishText, _) = TetText.Envelope(Random.Shared.Next(1, 15), year, vi);

        var k = Catalog.Find(p.Kind)!;
        var win = new WishWindow(wishText, p.X, p.Y, k.W * _room.Scale, k.H * _room.Scale, _room);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            CloseLixi(p);
        };
        _wishes[p] = (win, timer);
        win.Show();
        timer.Start();
        _layer.ApplyOrder();
    }

    private void CloseLixi(PropState p)
    {
        CloseWish(p);
        if (p.Kind == "lixi" && p.On)
        {
            p.On = false;
            RefreshSprite(p, HouseClock.Now);
        }
    }

    private void CloseWish(PropState p)
    {
        if (!_wishes.Remove(p, out var entry)) return;
        entry.Timer.Stop();
        try { entry.Win.Close(); } catch { }
    }

    private void CloseAllWishes()
    {
        foreach (var (p, entry) in _wishes.ToList())
        {
            entry.Timer.Stop();
            try { entry.Win.Close(); } catch { }
            if (p.Kind == "lixi") p.On = false;
        }
        _wishes.Clear();
    }

    private void ShakeKumquat(PropState p, DateTime now, bool forMiri = false)
    {
        if (!_windows.TryGetValue(p, out var win)) return;
        win.Wobble();

        while (_fallingKumquats.Count >= MaxFallingKumquats)
        {
            try { _fallingKumquats[0].Win.Close(); } catch { }
            _fallingKumquats.RemoveAt(0);
        }

        int s = Math.Max(1, _room.Scale);
        var (fx, fy) = KumquatFruits[Random.Shared.Next(KumquatFruits.Length)];
        double x = p.X + fx * s;
        double y = p.Y + fy * s;
        double vx = (Random.Shared.Next(2) == 0 ? -1 : 1) * Random.Shared.Next(70, 190);
        var ball = new YarnBall(x, y, vx, -40, 4, 4);
        var overlay = new OverlayWindow(OverlayArt.Kumquat(_tet && Layout.IsNight(now)), (int)Math.Round(x), (int)Math.Round(y), s);
        _fallingKumquats.Add(new FallingKumquat(overlay, ball) { ForMiri = forMiri });
        overlay.Show();
        _layer.ApplyOrder();
        StartEffectTimer();
    }

    private void SpawnPetals(PropState p, bool pink)
    {
        var k = Catalog.Find(p.Kind);
        if (k == null || !_windows.ContainsKey(p)) return;

        int s = Math.Max(1, _room.Scale);
        int count = Random.Shared.Next(3, 6);
        long nowMs = Environment.TickCount64;
        var bmp = OverlayArt.Petal(pink);
        double endY = p.Y + (k.H - 2) * s;

        for (int i = 0; i < count; i++)
        {
            double startX = p.X + Random.Shared.Next(4, Math.Max(5, k.W - 4)) * s;
            double startY = p.Y + Random.Shared.Next(2, Math.Max(3, k.H / 2)) * s;
            double swayAmp = (2.0 + Random.Shared.NextDouble() * 3.0) * s;
            double swayFreq = 0.005 + Random.Shared.NextDouble() * 0.004;
            double phase = Random.Shared.NextDouble() * Math.PI * 2;
            double durationMs = 1350 + Random.Shared.Next(0, 301);
            var overlay = new OverlayWindow(bmp, (int)Math.Round(startX), (int)Math.Round(startY), s);
            _petals.Add(new FallingPetal(overlay, startX, startY, endY, swayAmp, swayFreq, phase, durationMs, nowMs));
            overlay.Show();
        }
        _layer.ApplyOrder();
        StartEffectTimer();
    }

    private void StartEffectTimer()
    {
        if (!_effectTimer.IsEnabled)
        {
            _lastEffectTickMs = Environment.TickCount64;
            _effectTimer.Start();
        }
    }

    private void OnEffectTick()
    {
        if (_disposed != 0 || (_fallingKumquats.Count == 0 && _petals.Count == 0))
        {
            _effectTimer.Stop();
            return;
        }

        long now = Environment.TickCount64;
        double dt = Math.Clamp((now - _lastEffectTickMs) / 1000.0, 0.001, 0.1);
        _lastEffectTickMs = now;

        for (int i = _fallingKumquats.Count - 1; i >= 0; i--)
        {
            var fk = _fallingKumquats[i];
            if (!fk.Ball.Resting)
            {
                fk.Ball.Step(dt, _room);
                fk.Win.SetPosition((int)Math.Round(fk.Ball.X), (int)Math.Round(fk.Ball.Y), _room.Scale);
                if (!fk.Ball.Resting) continue;
                fk.RestSinceMs = now;
                if (fk.ForMiri && fk.Spot == null) CallToFruit(fk);
            }
            else if (now - fk.RestSinceMs >= (fk.Spot != null && !fk.Pushed ? 15_000 : 3000))
            {
                try { fk.Win.Close(); } catch { }
                _fallingKumquats.RemoveAt(i);
                if (fk.Spot != null) RefreshSpots(sendIfChanged: true);
            }
        }

        for (int i = _petals.Count - 1; i >= 0; i--)
        {
            var pt = _petals[i];
            double elapsed = now - pt.StartMs;
            if (elapsed >= pt.DurationMs)
            {
                try { pt.Win.Close(); } catch { }
                _petals.RemoveAt(i);
                continue;
            }
            double t = elapsed / pt.DurationMs;
            double x = pt.StartX + Math.Sin(elapsed * pt.SwayFreq + pt.Phase) * pt.SwayAmp;
            double y = pt.StartY + (pt.EndY - pt.StartY) * t;
            pt.Win.SetPosition((int)Math.Round(x), (int)Math.Round(y), _room.Scale);
        }

        if (_fallingKumquats.Count == 0 && _petals.Count == 0)
            _effectTimer.Stop();
    }

    private void CallToFruit(FallingKumquat fk)
    {
        if (!_pipe.Connected) return;
        fk.Spot = Layout.FruitSpot($"fruit-{++_fruits}", fk.Ball.X, _room);
        RefreshSpots(sendIfChanged: true);
        _pipe.Send(new HouseMessage(HouseProtocol.Call, Id: fk.Spot.Id));
    }

    /// <summary>She reached it: it rolls off, away from her.</summary>
    private void PushFruit(FallingKumquat fk)
    {
        if (fk.Pushed) return;
        fk.Pushed = true;
        fk.Ball = new YarnBall(fk.Ball.X, fk.Ball.Y, 420, -160, 4, 4);
    }

    private void ClearEffects()
    {
        _effectTimer.Stop();
        foreach (var fk in _fallingKumquats)
            try { fk.Win.Close(); } catch { }
        _fallingKumquats.Clear();
        foreach (var pt in _petals)
            try { pt.Win.Close(); } catch { }
        _petals.Clear();
    }

    private (double Vx, double Vy) ComputeThrowVelocity()
    {
        if (_yarnSamples.Count < 2) return (0, 0);
        var last = _yarnSamples[^1];
        var first = last;
        for (int i = _yarnSamples.Count - 2; i >= 0; i--)
        {
            first = _yarnSamples[i];
            if (last.TickMs - first.TickMs >= 100) break;
        }
        double dt = (last.TickMs - first.TickMs) / 1000.0;
        if (dt <= 0.005) return (0, 0);

        double vx = Math.Clamp((last.X - first.X) / dt, -2500, 2500);
        double vy = Math.Clamp((last.Y - first.Y) / dt, -2000, 2000);
        return (vx, vy);
    }

    private void LaunchYarn(PropState p, double vx, double vy)
    {
        _activeYarn[p] = new YarnBall(p.X, p.Y, vx, vy);
        _lastYarnTickMs = Environment.TickCount64;
        _yarnTimer.Start();
    }

    private void OnYarnTick()
    {
        if (_disposed != 0 || _activeYarn.Count == 0)
        {
            _yarnTimer.Stop();
            return;
        }

        long now = Environment.TickCount64;
        double dt = Math.Clamp((now - _lastYarnTickMs) / 1000.0, 0.001, 0.1);
        _lastYarnTickMs = now;

        List<PropState>? finished = null;
        foreach (var (p, ball) in _activeYarn)
        {
            ball.Step(dt, _room);
            p.X = ball.X;
            p.Y = ball.Y;
            if (_windows.TryGetValue(p, out var win))
                win.SetPosition((int)Math.Round(p.X), (int)Math.Round(p.Y), _room.Scale);
            if (ball.Resting) (finished ??= new()).Add(p);
        }

        if (finished != null)
        {
            foreach (var p in finished) _activeYarn.Remove(p);
            if (_activeYarn.Count == 0) _yarnTimer.Stop();
            SaveSettings();
            RefreshSpots(sendIfChanged: true);
        }
    }

    private void StartTankAnim(PropState p, bool dart)
    {
        if (!_windows.ContainsKey(p)) return;
        _tankAnims[p] = new TankAnim(dart, Environment.TickCount64);
        _tankTimer.Start();
        OnTankTick();
    }

    private void OnTankTick()
    {
        if (_disposed != 0 || _tankAnims.Count == 0)
        {
            _tankTimer.Stop();
            return;
        }

        long now = Environment.TickCount64;
        List<PropState>? finished = null;

        foreach (var (p, anim) in _tankAnims)
        {
            if (!_windows.TryGetValue(p, out var win))
            {
                (finished ??= new()).Add(p);
                continue;
            }

            double elapsed = (now - anim.StartMs) / 1000.0;
            double duration = anim.Dart ? 1.5 : 2.0;
            if (elapsed >= duration)
            {
                win.SetBitmapOverride(null);
                (finished ??= new()).Add(p);
                continue;
            }

            if (anim.Dart && _tet)
            {
                string name = (((now - anim.StartMs) / 120) & 1) == 0 ? "tank_a" : "tank_b";
                win.SetBitmapOverride(PropSprite.Load(name, tet: true, dim: false).Bitmap);
            }
            else
            {
                win.SetBitmapOverride(RenderTankFrame(win.CurrentSprite, anim.Dart, elapsed / duration));
            }
        }

        if (finished != null)
        {
            foreach (var p in finished) _tankAnims.Remove(p);
            if (_tankAnims.Count == 0) _tankTimer.Stop();
        }
    }

    private void RenderFoodTick(PropState p, TankAnim anim, long nowMs)
    {
        if (!_windows.TryGetValue(p, out var win)) return;
        double t = Math.Clamp((nowMs - anim.StartMs) / 2000.0, 0, 1);
        win.SetBitmapOverride(RenderTankFrame(win.CurrentSprite, dart: false, t));
    }

    private static BitmapSource RenderTankFrame(PropSprite baseSprite, bool dart, double t)
    {
        int w = baseSprite.W;
        int h = baseSprite.H;
        var px = (uint[])baseSprite.Pixels.Clone();

        if (dart)
        {
            const uint water = 0xFF8FC1EEu;
            FillRect(px, w, h, 15, 9, 7, 5, water);
            FillRect(px, w, h, 27, 17, 7, 5, water);

            double ease = t < 0.25 ? t / 0.25 : 1.0 - (t - 0.25) / 0.75;
            int shift1 = (int)Math.Round(12 * ease);
            int shift2 = (int)Math.Round(6 * ease);

            StampFish(px, w, h, 15 + shift1, 9, FishOrange, 0xFFE5702Eu, 0xFFFF9A4Au);
            StampFish(px, w, h, 27 + shift2, 17, FishPink, 0xFFD94F72u, 0xFFFF6F91u);
        }
        else
        {
            const uint pellet = 0xFFC8854Au;
            int[] xs = [13, 23, 34];
            for (int i = 0; i < xs.Length; i++)
            {
                double delay = i * 0.12;
                double pt = Math.Clamp((t - delay) / (1.0 - delay), 0, 1);
                int y = 5 + (int)Math.Round(pt * 19);
                if ((uint)y < (uint)h) px[y * w + xs[i]] = pellet;
            }
        }

        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
        bmp.Freeze();
        return bmp;
    }

    private static void FillRect(uint[] px, int w, int h, int x, int y, int rw, int rh, uint color)
    {
        for (int dy = 0; dy < rh; dy++)
        {
            int py = y + dy;
            if ((uint)py >= (uint)h) continue;
            for (int dx = 0; dx < rw; dx++)
            {
                int pxx = x + dx;
                if ((uint)pxx < (uint)w) px[py * w + pxx] = color;
            }
        }
    }

    private static void StampFish(uint[] px, int w, int h, int x, int y, string[] rows, uint o, uint a)
    {
        const uint p = 0xFF5A5E6Bu;
        for (int j = 0; j < rows.Length; j++)
        {
            int py = y + j;
            if ((uint)py >= (uint)h) continue;
            for (int i = 0; i < rows[j].Length; i++)
            {
                char ch = rows[j][i];
                if (ch == '.') continue;
                int pxx = x + i;
                if ((uint)pxx >= (uint)w) continue;
                px[py * w + pxx] = ch == 'o' ? o : (ch == 'a' ? a : p);
            }
        }
    }

    private void OnPipeMessage(HouseMessage msg)
    {
        if (_disposed != 0) return;
        try { _dispatcher.BeginInvoke(() => HandlePipeMessage(msg)); } catch { }
    }

    private void HandlePipeMessage(HouseMessage msg)
    {
        if (_disposed != 0) return;

        switch (msg.Type)
        {
            case HouseProtocol.Quit:
                _requestQuit();
                break;

            case HouseProtocol.Theme:
                if (string.Equals(msg.Id, "tet", StringComparison.OrdinalIgnoreCase))
                    ThemeReceived?.Invoke("tet");
                else if (string.Equals(msg.Id, "normal", StringComparison.OrdinalIgnoreCase))
                    ThemeReceived?.Invoke("normal");
                break;

            case HouseProtocol.Progress:
                ShowScene(msg.Scene);
                break;

            case HouseProtocol.Opening:
                OpenFor(msg.Id, 6);
                break;

            case HouseProtocol.Arrange:
                OnArrange(msg.Arrange, msg.Id);
                break;

            case HouseProtocol.Apply:
                OnApply(msg.Id);
                break;

            case HouseProtocol.Cancel:
                OnCancel();
                break;

            case HouseProtocol.Leave:
                SheIsAt(null);
                break;

            case HouseProtocol.Use:
                if (msg.Id == null) return;
                if (_fallingKumquats.Find(f => f.Spot?.Id == msg.Id) is { } fruit)
                {
                    PushFruit(fruit);
                    return;
                }
                var spot = _spotsSnapshot.FirstOrDefault(s => s.Id == msg.Id);
                string propId = spot?.Prop ?? msg.Id;
                var p = _props.FirstOrDefault(x => x.Id == propId);
                if (p == null || !_windows.ContainsKey(p)) return;
                SheIsAt(p.Id);
                if (msg.Id == "seat") return;
                var now = HouseClock.Now;

                switch (p.Kind)
                {
                    case "bowl":
                        if (p.On)
                        {
                            p.On = false;
                            RefreshSprite(p, now);
                            SaveSettings();
                            RefreshSpots(sendIfChanged: true);
                        }
                        break;

                    case "box":
                    case "scratcher":
                    case "lixi":
                    case "goat":
                        if (_windows.TryGetValue(p, out var win)) win.Wobble();
                        break;

                    case "plant":
                        if (_windows.TryGetValue(p, out var plantWin))
                        {
                            plantWin.Wobble();
                            if (_tet) SpawnPetals(p, pink: false);
                        }
                        break;

                    case "peach":
                        if (_windows.TryGetValue(p, out var peachWin))
                        {
                            peachWin.Wobble();
                            SpawnPetals(p, pink: true);
                        }
                        break;

                    case "kumquat":
                        ShakeKumquat(p, now, forMiri: true);
                        break;

                    case "tv":
                        if (!p.On)
                        {
                            p.On = true;
                            RefreshSprite(p, now);
                            SaveSettings();
                        }
                        break;

                    case "lamp":
                        p.On = !p.On;
                        RefreshSprite(p, now);
                        SyncGlow(p, now);
                        _layer.ApplyOrder();
                        SaveSettings();
                        break;

                    case "tank":
                        StartTankAnim(p, dart: true);
                        break;

                    case "yarn":
                        if (_windows[p].Dragging) break;   // it's in the user's hand
                        LaunchYarn(p, p.X > _room.W * 0.75 ? -900 : 900, -260);
                        break;
                }
                break;
        }
    }

    private void OnPipeConnectionChanged(bool connected)
    {
        if (_disposed != 0) return;
        try
        {
            _dispatcher.BeginInvoke(() =>
            {
                if (_disposed != 0) return;
                bool nowConnected = _pipe.Connected;
                if (nowConnected)
                {
                    RefreshSpots(sendIfChanged: true);   // the first list may be old: nobody checks what's covered while she's away
                    _coverTimer.Start();
                    ReportRoom();
                    ReportReminders();
                }
                else
                {
                    _coverTimer.Stop();
                    _herAt = null;
                    _asked++;
                    Settle();
                    Straighten();
                    if (_scene != null) ShowScene(null);
                }
                if (_miriHere != nowConnected)
                {
                    _miriHere = nowConnected;
                    MiriHereChanged?.Invoke();
                }
            });
        }
        catch { }
    }

    private void OnDesktopShownChanged()
    {
        if (_disposed != 0) return;
        RefreshSpots(sendIfChanged: true);
    }

    private void OnLightsTick()
    {
        if (_disposed != 0) return;
        _lightTick ^= 1;
        var now = HouseClock.Now;
        long tickMs = Environment.TickCount64;
        foreach (var p in _props)
        {
            if (!_windows.ContainsKey(p)) continue;
            if (p.Kind == "lights" && p.On)
            {
                RefreshSprite(p, now);
                SyncGlow(p, now);
            }
            else if (_tet && p.Kind == "tank")
            {
                if (_tankAnims.TryGetValue(p, out var anim))
                {
                    if (!anim.Dart)
                    {
                        RefreshSprite(p, now);
                        RenderFoodTick(p, anim, tickMs);
                    }
                }
                else
                {
                    RefreshSprite(p, now);
                }
            }
        }
    }

    private void SyncLightsTimer()
    {
        bool needed = _props.Any(p => _windows.ContainsKey(p) && ((p.Kind == "lights" && p.On) || (_tet && p.Kind == "tank")));
        if (needed) _lightsTimer.Start();
        else _lightsTimer.Stop();
    }

    private void OnWindowTick()
    {
        if (_disposed != 0) return;
        _fireTick = (_fireTick + 1) & 3;
        var now = HouseClock.Now;
        foreach (var p in _props)
            if (p.Kind == "window" && _windows.ContainsKey(p))
                RefreshSprite(p, now);
    }

    private void SyncWindowTimer(DateTime now)
    {
        bool needed = _tet && Layout.IsNight(now) && _props.Any(p => p.Kind == "window" && _windows.ContainsKey(p));
        if (needed) _windowTimer.Start();
        else _windowTimer.Stop();
    }

    private void OnClockChanged()
    {
        if (_disposed != 0) return;
        try
        {
            _dispatcher.BeginInvoke(() =>
            {
                if (_disposed != 0) return;
                if (_playedFireworksYear != 0 && FireworkShow.Wait(HouseClock.Now) > TimeSpan.Zero)
                    _playedFireworksYear = 0;
                OnMinuteTick();
            });
        }
        catch { }
    }

    private void OnMinuteTick()
    {
        if (_disposed != 0) return;
        var now = HouseClock.Now;
        foreach (var p in _props)
            if (p.Kind == "window" && _windows.ContainsKey(p))
                RefreshSprite(p, now);

        bool isNight = Layout.IsNight(now);
        if (isNight != _wasNight)
        {
            _wasNight = isNight;
            foreach (var p in _props)
            {
                if (_settings.LampAtDusk && p.Kind == "lamp") p.On = isNight;
                if (!_windows.ContainsKey(p)) continue;
                RefreshSprite(p, now);
                SyncGlow(p, now);
            }

            SyncWindowTimer(now);
            _layer.ApplyOrder();
            DayNightChanged?.Invoke();
        }

        PlanFireworks();
    }

    private void PlanFireworks()
    {
        if (_disposed != 0) return;
        _fireworkStartTimer.Stop();
        if (!_tet || _fireworkShow != null) return;

        var now = HouseClock.Now;
        var wait = FireworkShow.Wait(now);
        if (wait == null) return;

        int year = now.Hour == 0 && now.Minute == 0 ? now.Year : now.Date.AddDays(1).Year;
        if (_playedFireworksYear == year) return;

        if (wait.Value <= TimeSpan.Zero)
        {
            StartFireworks(year);
            return;
        }

        if (wait.Value < TimeSpan.FromMinutes(2))
        {
            _fireworkStartTimer.Interval = wait.Value < TimeSpan.FromMilliseconds(50)
                ? TimeSpan.FromMilliseconds(50)
                : wait.Value;
            _fireworkStartTimer.Start();
        }
    }

    private void StartFireworks(int year)
    {
        if (!CanShowFireworks()) return;
        _playedFireworksYear = year;
        _fireworkShow = new FireworkShow(_room, Random.Shared);
        Report("fireworks", "on");
        _lastFireworkTickMs = Environment.TickCount64;
        _lastFullScreenCheckMs = _lastFireworkTickMs;
        LoadFireworkFrames();
        _fireworkTickTimer.Start();
        OnFireworkTick();
    }

    private void OnFireworkTick()
    {
        if (_disposed != 0 || _fireworkShow == null)
        {
            StopFireworks();
            return;
        }

        long now = Environment.TickCount64;
        if (now - _lastFullScreenCheckMs >= 1000)
        {
            _lastFullScreenCheckMs = now;
            if (!CanShowFireworks())
            {
                StopFireworks();
                return;
            }
        }

        double dt = Math.Clamp(now - _lastFireworkTickMs, 0, 250);
        _lastFireworkTickMs = now;

        var bursts = _fireworkShow.Step(dt);
        if (_fireworkShow.Done)
        {
            StopFireworks();
            return;
        }

        var frames = LoadFireworkFrames();
        bool orderChanged = false;
        while (_fireworkPool.Count < bursts.Count)
        {
            var (bx, by, bf) = bursts[_fireworkPool.Count];
            var win = new OverlayWindow(frames[bf], bx, by, _room.Scale);
            _fireworkPool.Add(win);
            win.Show();
            orderChanged = true;
        }

        for (int i = 0; i < _fireworkPool.Count; i++)
        {
            var win = _fireworkPool[i];
            if (i < bursts.Count)
            {
                var (bx, by, bf) = bursts[i];
                win.SetBitmap(frames[bf]);
                win.SetPosition(bx, by, _room.Scale);
                if (!win.IsVisible) win.Show();
            }
            else if (win.IsVisible)
            {
                win.Hide();
            }
        }

        if (orderChanged) _layer.ApplyOrder();
    }

    private void StopFireworks()
    {
        _fireworkStartTimer.Stop();
        _fireworkTickTimer.Stop();
        _fireworkShow = null;
        foreach (var win in _fireworkPool)
            try { win.Close(); } catch { }
        _fireworkPool.Clear();
    }

    private BitmapSource[] LoadFireworkFrames()
    {
        if (_fireworkFrames != null) return _fireworkFrames;
        var raw = TetArt.Prop("Firework");
        var frames = new BitmapSource[4];
        for (int i = 0; i < 4; i++)
        {
            var f = raw[i];
            var bmp = BitmapSource.Create(f.Width, f.Height, 96, 96, PixelFormats.Bgra32, null, f.Pixels, f.Width * 4);
            bmp.Freeze();
            frames[i] = bmp;
        }
        return _fireworkFrames = frames;
    }

    private bool CanShowFireworks()
    {
        try
        {
            if (SHQueryUserNotificationState(out int state) != 0) return false;
            if (state is 5 or 6) return true;
            // Windows also says "busy" (2) when the bare desktop is in front, which is when the house is visible.
            return state == 2 && !Cover.FullScreen(_layer.GetAppBlockers(), GetSystemMetrics(0), GetSystemMetrics(1));
        }
        catch
        {
            return false;
        }
    }

    private List<HouseSpot> BuildSpots(bool includeBlockers)
    {
        var blockers = includeBlockers ? _layer.GetAppBlockers() : [];
        var visibleProps = _props.Where(IsVisibleInTheme).ToList();
        var spots = Layout.Spots(visibleProps, _room, p =>
        {
            var k = Catalog.Find(p.Kind);
            if (k == null || !_windows.ContainsKey(p)) return false;
            return Cover.Visible(p.X, p.Y, k.W * _room.Scale, k.H * _room.Scale, blockers);
        });
        foreach (var f in _fallingKumquats)
            if (f.Spot != null) spots.Add(f.Spot);
        if (SeatSpot(blockers) is { } seat) spots.Add(seat);
        return spots;
    }

    private void RefreshSpots(bool sendIfChanged)
    {
        var next = BuildSpots(includeBlockers: true);
        var prev = Volatile.Read(ref _spotsSnapshot);
        Volatile.Write(ref _spotsSnapshot, next);

        if (sendIfChanged && _pipe.Connected && !prev.SequenceEqual(next))
            _pipe.Send(new HouseMessage(HouseProtocol.Spots, Spots: next));
    }

    private void SaveSettings()
    {
        try { _settings.Save(); }
        catch (Exception ex) { Logs.Error($"House: could not save settings: {ex.Message}"); }
    }

    public void Dispose()
    {
        if (_disposed == 0) Settle();
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;

        HouseClock.Changed -= OnClockChanged;
        _layer.DesktopShownChanged -= OnDesktopShownChanged;
        _pipe.Received -= OnPipeMessage;
        _pipe.ConnectionChanged -= OnPipeConnectionChanged;

        _minuteTimer.Stop();
        _lightsTimer.Stop();
        _windowTimer.Stop();
        _coverTimer.Stop();
        _yarnTimer.Stop();
        _tankTimer.Stop();
        _effectTimer.Stop();
        StopFireworks();
        CloseAllWishes();
        ClearEffects();
        CloseScene();

        _pipe.Dispose();
        _layer.Dispose();

        foreach (var glow in _glows.Values)
            try { glow.Close(); } catch { }
        _glows.Clear();

        foreach (var win in _windows.Values)
            try { win.Close(); } catch { }
        _windows.Clear();
    }

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int state);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);
}
