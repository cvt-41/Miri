using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Miri.Core;

namespace Miri.Pet;

/// <summary>
/// Public face of the kitten: runs <see cref="PetBehaviour"/> on a DispatcherTimer (32/s awake, slower asleep or
/// unseen, see <see cref="TickPolicy"/>), plays the sprite animations and tells the host window where to be.
/// All coordinates are WPF DIPs in screen space.
/// </summary>
public sealed class PetController
{
    private SpriteSheet _sheet;
    private readonly FloorTracker _floors = new();
    private readonly PetBehaviour _b = new();
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _sw = new();
    private double _lastTick;
    private double _sinceFloorRefresh = 999;
    private Point _dragOffset;

    private PetAnimation _anim = PetAnimation.Sit;
    private bool _mirrored;
    private bool _holding;
    private Outfit _outfit;
    private bool _calmDays;
    private int _frameIndex;
    private int _frameTicks;                      // timer ticks the current frame has been up
    private Point _lastPos = new(double.NaN, double.NaN);

    private int _intervalMs = 20, _fastMs = 20;
    private double _avgTickMs = 31.25;            // measured fast tick (moving average)
    private double _lastTimerTick = double.NaN;   // NaN: the next timer tick isn't a measurement
    private bool _slow, _screenAway;
    private int _tickDepth;

    private double _ledgeSetAt, _offLedge;

    public PetController(SpriteSheet sheet, int scale)
    {
        _sheet = sheet;
        PixelScale = Math.Clamp(scale, 1, 8);
        _b.Size = Size;
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(_intervalMs) };
        _timer.Tick += (_, _) => Tick(fromTimer: true);
        _b.ReachedTarget += () =>
        {
            ReachedTarget?.Invoke();
            if (Playing && (ScreenMetrics.CursorDip() - new Point(_b.CenterX, _b.FeetY - Size / 2)).Length < Size * 1.3)
            {
                _b.Play(PetAnimation.Tug, 0.9);
                _tugTicks = 8;
            }
        };
        _b.Arrived += id => Arrived?.Invoke(id);
        _b.Left += id => Left?.Invoke(id);
        VisibleHeight = Size;
        ScreenMetrics.ScaleChanged += OnScaleChanged;
        CurrentFrame = sheet[PetAnimation.Sit].Frames[0];
    }

    private void OnScaleChanged()
    {
        _b.Size = Size;
        SizeChanged?.Invoke();
        PublishClip();
    }

    // ------------------------------------------------------------------ state

    /// <summary>Another one must have the same animations and frame size.</summary>
    public SpriteSheet Sheet
    {
        get => _sheet;
        set
        {
            if (ReferenceEquals(_sheet, value)) return;
            _sheet = value;
            _pose = null;
            _frameIndex = 0;
            ApplyFrame();
        }
    }
    /// <summary>Physical screen pixels per sprite pixel.</summary>
    public int PixelScale { get; }
    /// <summary>Rendered sprite size in DIPs (keeps an exact integer physical scale).</summary>
    public double Size => _sheet.FrameWidth * PixelScale / ScreenMetrics.Scale;
    public SpriteFrame CurrentFrame { get; private set; }
    public PetAnimation CurrentAnimation => _anim;
    public PetState State => _b.State;
    public PetMood Mood => _b.Mood;
    /// <summary>Top-left of the sprite, DIPs.</summary>
    public Point Position => new(_b.X, _b.FeetY - Size);
    public Rect Bounds => new(_b.X, _b.FeetY - Size, Size, Size);
    /// <summary>The line her paws stand on, DIPs.</summary>
    public double FeetY => _b.FeetY;
    /// <summary>Rendered sprite size in physical pixels.</summary>
    public int SizePx => _sheet.FrameWidth * PixelScale;
    public bool IsDragging => _b.State == PetState.Dragged;

    public bool Paused
    {
        get => _b.Paused;
        set { Wake(); _b.Paused = value; }
    }

    /// <summary>Don't wander off (e.g. while the chat bubble is open).</summary>
    public bool HoldStill
    {
        get => _b.HoldStill;
        set { Wake(); _b.HoldStill = value; }
    }

    private readonly Rest _rest = new(() => HouseClock.Now, () => Environment.TickCount64 / 1000.0);

    /// <summary>It's night, or time for a nap: she sleeps, behind your windows.</summary>
    public bool Bedtime => _b.Bedtime;
    /// <summary>Someone needs her: up for a few minutes, also at night.</summary>
    public void StayUp() { Wake(); _rest.StayUp(); }
    /// <summary>Sleeps for a while, also by day, once nobody is chatting with her.</summary>
    public void Nap() => _rest.Nap();

    /// <summary>Carrying held files: draws the bundle on her sprite.</summary>
    public bool Holding
    {
        get => _holding;
        set
        {
            if (_holding == value) return;
            _holding = value;
            ApplyFrame();
        }
    }

    /// <summary>Seasonal outfit drawn over her sprite.</summary>
    public Outfit Outfit
    {
        get => _outfit;
        set
        {
            if (_outfit == value) return;
            _outfit = value;
            ApplyFrame();
        }
    }

    /// <summary>Holiday calm days: she never sulks or looks sad.</summary>
    public bool CalmDays
    {
        get => _calmDays;
        set
        {
            if (_calmDays == value) return;
            _calmDays = value;
            if (!value) return;
            bool wasSadOrSulk = _sulking || _sad || _anim is PetAnimation.Sulk or PetAnimation.Sad;
            _sulking = false;
            _sad = false;
            if (wasSadOrSulk && _b.State is not (PetState.Sleeping or PetState.Pointing))
            {
                _b.Play(PetAnimation.Sit, 0);
                if (_timer.IsEnabled && _tickDepth == 0) Tick();
            }
        }
    }

    /// <summary>Session locked or display off (set by the host window): tick twice a second.</summary>
    public bool ScreenAway
    {
        get => _screenAway;
        set
        {
            if (_screenAway == value) return;
            if (!value) Wake();
            _screenAway = value;
            if (value && _timer.IsEnabled) ApplyInterval();
        }
    }

    /// <summary>
    /// Back to the fast tick at once. Called before every command (and by the host on mouse input over her):
    /// the slow interval is closed with the still-stationary state first, so no long step reaches a walk.
    /// </summary>
    public void Wake()
    {
        if (!_slow || !_timer.IsEnabled) return;
        if (_tickDepth == 0) Tick();
        SetInterval(_fastMs);
        _frameTicks = 0;
    }

    public event Action? FrameChanged;
    public event Action? PositionChanged;
    public event Action? SizeChanged;
    public event Action? Clicked;
    /// <summary>She is in the reach pose for the last <see cref="ReachFor"/> (UI thread).</summary>
    public event Action? ReachedTarget;
    /// <summary>She arrived at / left the furniture spot with this id (UI thread).</summary>
    public event Action<string>? Arrived, Left;
    public event Action? ClipChanged;
    /// <summary>True: let mouse clicks pass through her (she is standing on what Miri is about to click).</summary>
    public event Action<bool>? ClickThroughChanged;
    private int _clickThroughGen;

    /// <summary>Clicks go through the kitten for <paramref name="time"/>, so a real mouse click under her paw reaches the app.</summary>
    public async void PassClicksFor(TimeSpan time)
    {
        try
        {
            int gen = ++_clickThroughGen;
            ClickThroughChanged?.Invoke(true);
            await Task.Delay(time);
            if (gen == _clickThroughGen) ClickThroughChanged?.Invoke(false);
        }
        catch (Exception ex) { Logs.Error("PassClicksFor: " + ex.Message); }
    }

    // ------------------------------------------------------------------ commands

    public void Start() => Start(work =>
    {
        _b.X = work.Right - Size - 220;
        _b.FeetY = work.Bottom;               // on the taskbar's top edge...
        _b.Play(PetAnimation.Climb, 1.25);    // ...climbing up from behind it (drawn in place, ears first)
    });

    /// <summary>Climbs up at a spot of the house, looks around there for a moment and hops down.</summary>
    public void StartAt(HouseSpot spot) => Start(_ =>
        _b.Appear(ToVisit(spot with { Clip = null, Anim = nameof(PetAnimation.Climb), Seconds = ClimbSeconds, Then = nameof(PetAnimation.Sit), ThenSeconds = 4 })));

    private const double ClimbSeconds = 1.05;   // a little less than its frames take, or the first one shows again

    /// <summary>Walks in from beside the screen.</summary>
    public void StartFromSide(bool right) => Start(work => _b.WalkIn(work, right));

    private void Start(Action<Rect> place)
    {
        ScreenMetrics.ScaleChanged -= OnScaleChanged;
        ScreenMetrics.ScaleChanged += OnScaleChanged;
        place(ScreenMetrics.WorkAreaDip());
        _sw.Start();
        _lastTick = 0;
        _timer.Start();
        Tick();
    }

    public void Stop()
    {
        _timer.Stop();
        _floors.ClearLedge();   // ends the background poll
        ScreenMetrics.ScaleChanged -= OnScaleChanged;
    }

    public void SetMood(PetMood mood) { Wake(); _b.SetMood(mood); }

    /// <summary>Walk along the current floor towards a screen point (DIPs) and point at it.</summary>
    public void WalkTo(Point screenDip) { Wake(); _b.WalkTo(screenDip); }

    /// <summary>Walk to or jump onto a screen rect (DIPs) and tap it; <see cref="ReachedTarget"/> fires when she's there.</summary>
    public void ReachFor(Rect screenDip)
    {
        Wake();
        _b.ReachFor(screenDip, WorkArea);
    }

    private Rect WorkArea => _floors.WorkArea == default ? ScreenMetrics.WorkAreaDip() : _floors.WorkArea;

    // ------------------------------------------------------------------ furniture (Miri's House)

    /// <summary>Id of the spot she is going to or using.</summary>
    public string? Visiting => _b.Visiting;

    /// <summary>Go to a spot of the house and use it; false = she can't right now.</summary>
    public bool Visit(HouseSpot spot) { Wake(); return _b.Visit(ToVisit(spot), WorkArea); }

    /// <summary>Get off the furniture; <paramref name="gone"/> = it was removed or covered.</summary>
    public void EndVisit(bool gone = false) { Wake(); _b.EndVisit(gone); }

    /// <summary>Her furniture was moved by this many physical pixels.</summary>
    public void CarryVisit(double dxPx, double dyPx) { Wake(); _b.CarryVisit(ScreenMetrics.ToDip(dxPx), ScreenMetrics.ToDip(dyPx)); }

    /// <summary>Asked when she is let go, with the physical point under her paws: the furniture she lands on, if any.</summary>
    public Func<System.Drawing.Point, HouseSpot?>? DroppedOn { get; set; }

    private Visit ToVisit(HouseSpot spot) => Miri.Pet.Visit.From(spot, WorkArea, Size, ScreenMetrics.Scale);

    /// <summary>How much of her sprite shows, from the top (DIPs): the rest is behind the rim of a bed or box.</summary>
    public double VisibleHeight { get; private set; }

    /// <summary>Counted in whole physical pixels, like the window's position.</summary>
    internal static double ClipHeight(double? clipY, double feetY, double scale, int sizePx) =>
        clipY is not { } c ? sizePx / scale
        : Math.Clamp((int)Math.Round(c * scale, MidpointRounding.AwayFromZero) - ScreenMetrics.ToWindowPx(0, feetY, scale, sizePx).Y, 0, sizePx) / scale;

    private void PublishClip()
    {
        double h = ClipHeight(_b.ClipY, _b.FeetY, ScreenMetrics.Scale, SizePx);
        if (h == VisibleHeight) return;
        VisibleHeight = h;
        ClipChanged?.Invoke();
    }

    /// <summary>Stroked by the mouse: purr for a few seconds.</summary>
    public void Pet()
    {
        StayUp();
        if (_pinching) return;
        if (_sulking)
        {
            _sulking = false;
            Says?.Invoke("Fine... you're forgiven, meow.", "Thôi được rồi... Miri tha lỗi cho bạn đó, meo.", false);
        }
        _b.Pet();
        Petted?.Invoke();
    }

    /// <summary>Stroked; again and again while it goes on.</summary>
    public event Action? Petted;

    /// <summary>Jump onto a target's top edge just left of its center (DIPs), e.g. a progress-bar dot.</summary>
    public void JumpLeftOf(Rect screenDip)
    {
        Wake();
        _b.JumpLeftOf(screenDip, WorkArea);
    }

    /// <summary>Hold a pose where she landed for a while, then drop down.</summary>
    public void HoldPose(PetAnimation anim, double seconds) { Wake(); _b.HoldPose(anim, seconds); }

    /// <summary>Eat from the bowl, then look happy; false = still full (head shake instead).</summary>
    public bool Feed() { StayUp(); return _b.Feed(); }

    /// <summary>Show an animation for a few seconds while she sits (e.g. Smug after a tease).</summary>
    public void Play(PetAnimation anim, double seconds)
    {
        Wake();
        if (_pose != null) (_pose, _frameIndex) = (null, 0);
        _b.Play(_calmDays && anim == PetAnimation.Sad ? PetAnimation.Confused : anim, seconds);
    }

    /// <summary>Holds a picture that isn't in the sheet (or one that is, but turned) while sitting.</summary>
    public void Pose(SpriteAnimation pose, double seconds, bool left = false)
    {
        Wake();
        _pose = pose;
        _poseLeft = left;
        _frameIndex = _frameTicks = 0;
        _b.Play(PoseAs, seconds);
    }

    private const PetAnimation PoseAs = PetAnimation.Happy;   // what the behaviour thinks she shows
    private SpriteAnimation? _pose;
    private bool _poseLeft;

    /// <summary>An ear flick and a glance to one side.</summary>
    public void LookAway(bool left)
    {
        _glanceLeft = left;
        Play(PetAnimation.LookAway, 2);
    }

    private bool _glanceLeft;

    /// <summary>Milliseconds since the last keyboard/mouse input anywhere in the session.</summary>
    public static uint IdleMilliseconds() => NativeMethods.IdleMilliseconds();

    public void BeginDrag(Point cursorDip)
    {
        Wake();
        _dragGeneration++;
        _floors.ClearLedge();   // picked up: forget the old ledge
        _dragOffset = new Point(cursorDip.X - _b.X, cursorDip.Y - _b.FeetY);
        _b.BeginDrag();
        Tick();
    }

    public void DragTo(Point cursorDip)
    {
        if (!IsDragging) return;
        _b.X = cursorDip.X - _dragOffset.X;
        _b.FeetY = cursorDip.Y - _dragOffset.Y;
        PublishPosition();
    }

    /// <summary>Finds ledges inside apps (video players...) under the drop point. Null = only title bars + taskbar.</summary>
    public ISurfaceFinder? SurfaceFinder { get; set; }

    private int _dragGeneration;

    public async void EndDrag()
    {
        try
        {
            int gen = ++_dragGeneration;
            // just below the paws (not on the sprite itself): something to stand on
            double k = ScreenMetrics.Scale;
            var probe = new System.Drawing.Point((int)Math.Round((_b.X + Size / 2) * k), (int)Math.Round((_b.FeetY + 3) * k));
            if (IsDragging && DroppedOn?.Invoke(probe) is { } spot) { _b.SettleAt(ToVisit(spot)); return; }

            var finder = SurfaceFinder;
            if (finder == null) { _b.EndDrag(); return; }
            int minWidth = (int)Math.Round(Size * 1.3 * k);   // a little wider than her
            var (surface, bounds) = await FindSurface(finder, probe, minWidth);

            if (gen != _dragGeneration || !IsDragging) return;   // picked up again meanwhile
            if (surface != null) SetLedge(surface, bounds);
            _b.EndDrag();
        }
        catch (Exception ex) { Logs.Error("EndDrag: " + ex.Message); }
    }

    /// <summary>The surface under a point and its first bounds, both read off the UI thread (UIA can hang).</summary>
    private static async Task<(ISurface? Surface, System.Drawing.Rectangle? Bounds)> FindSurface(
        ISurfaceFinder finder, System.Drawing.Point physical, int minWidth)
    {
        try
        {
            return await Task.Run(() =>
            {
                var s = finder.FindAt(physical, minWidth);
                return (s, s?.CurrentBounds());
            }).WaitAsync(TimeSpan.FromMilliseconds(900));
        }
        catch (Exception) { return (null, null); }
    }

    private void SetLedge(ISurface surface, System.Drawing.Rectangle? first)
    {
        if (!_timer.IsEnabled) return;   // a search that finished after Stop() must not restart the poll
        _floors.SetLedge(surface, first);
        _ledgeSetAt = _sw.Elapsed.TotalSeconds;
        _offLedge = 0;
        _floors.Refresh(Size);
        _sinceFloorRefresh = 0;
    }

    /// <summary>Called by the host when the kitten was clicked (not dragged).</summary>
    public void RaiseClicked()
    {
        StayUp();
        if (Playing) { StopPlay(); return; }   // a click ends the game
        _b.Poke();
        Clicked?.Invoke();
    }

    /// <summary>Is the sprite opaque at a point relative to the sprite's top-left (DIPs)?</summary>
    public bool HitTest(Point local)
    {
        if (local.Y >= VisibleHeight) return false;
        double px = Size / CurrentFrame.Width;
        int x = (int)Math.Floor(local.X / px), y = (int)Math.Floor(local.Y / px);
        // be a little generous: accept a 1-sprite-pixel neighbourhood so the outline is easy to grab
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
                if (CurrentFrame.IsOpaque(x + dx, y + dy)) return true;
        return false;
    }

    // ------------------------------------------------------------------ after a tease: cheek pinch, sulk, headpat

    private double _cheeksUntil, _sulkUntil;
    private const double SulkMaxSeconds = 150;   // ignored that long, she gets over it (teasing, wandering, sleep resume)
    private bool _pinching, _pinchLeft, _sulking;
    private Point _pinchFrom;

    /// <summary>A short line from Miri for the chat bubble (UI thread): (en, vi, fresh = clear the bubble's log first).</summary>
    public event Action<string, string, bool>? Says;

    public bool Sulking => _sulking;
    public bool Pinching => _pinching;
    /// <summary>True while the current frame (or active pose) is flipped left.</summary>
    public bool FacingLeft => _pose != null ? _poseLeft : _mirrored;

    /// <summary>Clears the sulking flag without saying anything.</summary>
    public void Forgive() => _sulking = false;

    /// <summary>Right after a tease: for a few seconds her cheeks can be pinched.</summary>
    public void OfferCheeks(double seconds = 8) { Wake(); _cheeksUntil = _sw.Elapsed.TotalSeconds + seconds; }

    /// <summary>Pressed on her face while she can be caught?</summary>
    public bool CanPinch(Point cursorDip) =>
        _sw.Elapsed.TotalSeconds < _cheeksUntil && !Playing && State is PetState.Sitting or PetState.Walking &&
        Bounds.Contains(cursorDip) && cursorDip.Y < Bounds.Top + Size * 0.55;   // head, not body

    public void BeginPinch(Point from)
    {
        Wake();
        _pinching = true;
        _pinchFrom = from;
        _cheeksUntil = 0;
        _sulking = false;
    }

    /// <summary>The cheek stretches towards the side it's pulled to.</summary>
    public void PinchTo(Point cursorDip)
    {
        if (Math.Abs(cursorDip.X - _pinchFrom.X) > 2) _pinchLeft = cursorDip.X < _pinchFrom.X;
    }

    /// <summary>Let go: she sulks until she gets a headpat.</summary>
    public void EndPinch()
    {
        if (!_pinching) return;
        _pinching = false;
        if (_calmDays) return;
        _sulking = true;
        _sulkUntil = _sw.Elapsed.TotalSeconds + SulkMaxSeconds;
        Says?.Invoke("Hmph! That's my cheek, meow... I'm not talking to you until I get a headpat.", "Hứ! Má của Miri mà, meo... Không xoa đầu là Miri không thèm nói chuyện với bạn nữa đâu.", true);
    }

    /// <summary>Cross about something else, until a headpat or until it's over.</summary>
    public void Sulk(TimeSpan most)
    {
        if (_calmDays) return;
        Wake();
        _sulking = true;
        _sulkUntil = _sw.Elapsed.TotalSeconds + most.TotalSeconds;
    }

    // ------------------------------------------------------------------ play (cursor as a toy)

    private double _playUntil, _stillFor, _nextChase, _rideUntil, _nextSad;
    private int _tugTicks;
    private bool _sad, _probing;
    private Point _lastCursor, _chased = new(double.NaN, double.NaN);

    public bool Playing => _playUntil > _sw.Elapsed.TotalSeconds;
    public bool Riding => _b.Riding;

    /// <summary>She chases the cursor, pounces and tugs it; hold the cursor still just above her head and she hops on for a ride.</summary>
    public void StartPlay(double seconds = 90) { Wake(); _b.EndVisit(); _sulking = false; _playUntil = _sw.Elapsed.TotalSeconds + seconds; _b.SetMood(PetMood.Happy); }

    public void StopPlay()
    {
        Wake();
        _playUntil = 0;
        _sad = false;
        _nudgeAt = 0;
        if (NativeMethods.PointerHidden) NativeMethods.ShowPointer();
        _tugTicks = 0;
        if (_b.Riding) Dismount();
        _b.SetMood(PetMood.Idle);
    }

    /// <summary>Brings the real pointer back (call at start and exit: a crash mid-hug must not leave it hidden).</summary>
    public static void RestorePointer() => NativeMethods.ShowPointer();

    /// <summary>The cursor is "offered" when it rests just above her head.</summary>
    public static bool IsOffer(Point cursor, Rect body) =>
        Math.Abs(cursor.X - (body.Left + body.Width / 2)) < body.Width * 0.35 &&
        cursor.Y > body.Top - body.Height * 0.5 && cursor.Y < body.Top + body.Height * 0.15;

    private void PlayStep(double dt, double now, Point cursor, uint idle)
    {
        double speed = dt > 0 ? (cursor - _lastCursor).Length / dt : 0;
        _lastCursor = cursor;
        if (idle > 20000 && !_b.Riding) { StopPlay(); return; }   // you wandered off

        if (_b.Riding)
        {
            if (speed > 3000 || now > _rideUntil || now > _playUntil) { Dismount(); return; }   // shaken off, or bored
            DragTo(cursor);
            return;
        }

        _stillFor = speed < 60 ? _stillFor + dt : 0;
        if (_stillFor > 0.8 && IsOffer(cursor, Bounds) && _b.State is not (PetState.Jumping or PetState.Falling))
        {
            // hop on: feet on the pointer tip, clicks pass through her while she rides
            _b.X = cursor.X - Size / 2;
            _b.FeetY = cursor.Y;
            BeginDrag(cursor);
            _b.Riding = true;
            _rideUntil = now + 20;
            ClickThroughChanged?.Invoke(true);
            return;
        }

        if (_tugTicks > 0)
        {
            // caught it: reel the pointer in to her center, from whatever side it is on
            _tugTicks--;
            var to = Center(Bounds) - cursor;
            if (to.Length <= Size * HugReach) { _tugTicks = 0; return; }
            to *= Math.Min(6, to.Length - Size * HugReach) / to.Length;
            double k = ScreenMetrics.Scale;
            NativeMethods.SetCursorPos((int)Math.Round((cursor.X + to.X) * k), (int)Math.Round((cursor.Y + to.Y) * k));
            return;
        }

        // pointer close on any side (above, beside, below): hug it and nudge it, right where she is
        if (now >= _nextHug && IsNear(cursor, Bounds, Size) && !IsOffer(cursor, Bounds) && _b.State is not (PetState.Jumping or PetState.Falling or PetState.Dragged))
        {
            _sad = false;
            _b.Play(PetAnimation.Hug, 1.4, PetAnimation.Nudge, 1.2);
            NativeMethods.HidePointer();   // she holds it in her arms now (drawn in the Hug frames)
            _nudgeAt = now + 1.4;
            _nextHug = now + 4;
            _nextChase = now + 3;
            return;
        }
        // no ledge near the pointer: she waits, sad, until it comes to her
        if (_sad && now >= _nextSad) { _b.Play(PetAnimation.Sad, 2); _nextSad = now + 1.8; }
        if (_nudgeAt > 0 && now >= _nudgeAt)
        {
            // hug over, head-bump: the pointer comes back and gets pushed gently away
            _nudgeAt = 0;
            NativeMethods.ShowPointer();
            double k = ScreenMetrics.Scale, dir = cursor.X >= _b.CenterX ? 1 : -1;
            NativeMethods.SetCursorPos((int)Math.Round((cursor.X + dir * 10) * k), (int)Math.Round(cursor.Y * k));
        }

        if (now < _nextChase || _probing || _b.State is PetState.Jumping or PetState.Falling or PetState.Dragged) return;
        if (!double.IsNaN(_chased.X) && (cursor - _chased).Length < Size * 0.4 && speed < 60) return;   // already went for it
        _chased = cursor;
        _nextChase = now + 0.7;
        GoForPointer(cursor);
    }

    private double _nudgeAt, _nextHug;
    private bool _faceLeft;
    private const double HugReach = 0.15;   // hug only with the pointer at her center (Hug frames draw it in her arms there)

    private static Point Center(Rect body) => new(body.Left + body.Width / 2, body.Top + body.Height / 2);

    /// <summary>Is the pointer at the center of her body, where the Hug frames hold it?</summary>
    public static bool IsNear(Point cursor, Rect body, double size) => (cursor - Center(body)).Length <= size * HugReach;

    /// <summary>Highest edge a cat could stand on to reach a pointer at <paramref name="cursor"/>: just below it, not far below.</summary>
    public static double? EdgeUnder(Point cursor, IEnumerable<Floor> floors, double size) =>
        floors.Where(f => f.Left <= cursor.X && cursor.X <= f.Right && f.Y >= cursor.Y - 4 && f.Y <= cursor.Y + size * 1.2)
              .Select(f => (double?)f.Y).OrderBy(y => y).FirstOrDefault();

    /// <summary>Jump only onto real things: title bars, the taskbar, or an app's own UI (a chat bar, a panel) under the pointer.</summary>
    private async void GoForPointer(Point cursor)
    {
        try
        {
            if (EdgeUnder(cursor, _floors.Floors, Size) is { } y) { Pounce(cursor, y); return; }

            var finder = SurfaceFinder;
            if (finder == null) { BeSad(); return; }
            _probing = true;
            ISurface? surface;
            System.Drawing.Rectangle? bounds;
            try
            {
                double scale = ScreenMetrics.Scale;
                var p = new System.Drawing.Point((int)Math.Round(cursor.X * scale), (int)Math.Round(cursor.Y * scale));
                (surface, bounds) = await FindSurface(finder, p, (int)Math.Round(Size * 1.3 * scale));
            }
            finally { _probing = false; }
            if (!Playing || _b.Riding) return;

            if (surface != null && bounds is { } r)
            {
                double k = ScreenMetrics.Scale, edge = (surface.TopEdge ? r.Top : r.Bottom) / k;
                if (edge >= cursor.Y - 4 && edge <= cursor.Y + Size * 1.2)
                {
                    SetLedge(surface, r);     // a real ledge: she can stand there as long as it is on screen
                    Pounce(cursor, edge);
                    return;
                }
            }
            BeSad();
        }
        catch (Exception ex) { Logs.Error("GoForPointer: " + ex.Message); }
    }

    private void Pounce(Point cursor, double edgeY)
    {
        _sad = false;
        ReachFor(new Rect(cursor.X - 3, edgeY - 2, 6, 4));   // land on that edge right under the pointer (same physics as tapping buttons)
    }

    private void BeSad()
    {
        if (_calmDays || _sad) return;
        _sad = true;
        _nextSad = 0;
    }

    private void Dismount()
    {
        _b.Riding = false;
        ClickThroughChanged?.Invoke(false);
        EndDrag();   // falls with gravity onto whatever is below
        _stillFor = 0;
        _chased = new Point(double.NaN, double.NaN);
        _nextChase = _sw.Elapsed.TotalSeconds + 1.5;
    }

    // ------------------------------------------------------------------ loop

    /// <param name="fromTimer">False for the extra ticks that apply a change at once: they don't count as frame time.</param>
    private void Tick(bool fromTimer = false)
    {
        _tickDepth++;
        try { Step(fromTimer); }
        finally { _tickDepth--; }
        if (_timer.IsEnabled) ApplyInterval();
    }

    private void ApplyInterval() => SetInterval(TickPolicy.IntervalMs(
        new TickInputs(ScreenAway, _b.Visiting != null && _b.State == PetState.Pointing && _anim == PetAnimation.Sleep ? PetState.Sleeping : _b.State,   // a night in her bed is as cheap as one on the floor
                       _b.Mood, Playing, IsDragging, _fastMs)));

    private void SetInterval(int ms)
    {
        if (ms == _intervalMs) return;   // setting it restarts the timer
        _intervalMs = ms;
        _slow = ms >= 250;
        _lastTimerTick = double.NaN;
        // 10 ms short when slow: 250 / 500 asked for would just miss the 16th / 32nd 15.6 ms system tick (~6 % slow).
        _timer.Interval = TimeSpan.FromMilliseconds(_slow ? ms - 10 : ms);
    }

    private void MeasureTick(double now)
    {
        if (_slow) return;
        if (!double.IsNaN(_lastTimerTick))
        {
            _avgTickMs += (Math.Min((now - _lastTimerTick) * 1000, 100) - _avgTickMs) * 0.1;
            // On the finer timer 33 ms measures about 33, so only a clearly coarse tick (46.9 ms) goes back to 20.
            _fastMs = _fastMs == 20 ? TickPolicy.FastIntervalMs(_avgTickMs) : _avgTickMs > 40 ? 20 : 33;
        }
        _lastTimerTick = now;
    }

    private void Step(bool fromTimer)
    {
        double now = _sw.Elapsed.TotalSeconds;
        double dt = Math.Clamp(now - _lastTick, 0, TickPolicy.MaxDt(_slow));
        _lastTick = now;
        if (fromTimer) MeasureTick(now);

        _sinceFloorRefresh += dt;
        if (_sinceFloorRefresh >= (_floors.HasLedge ? 0.15 : 0.5))   // ledges move (scrolling): track them closely
        {
            _sinceFloorRefresh = 0;
            _floors.Refresh(Size);
        }

        uint idle = NativeMethods.IdleMilliseconds();
        var cursor = ScreenMetrics.CursorDip();
        if (Playing) PlayStep(dt, now, cursor, idle);
        // held in the pinch / sulking pose (re-armed each tick); a brain mood (talking, thinking...) still shows over the sulk
        if (_sulking && now >= _sulkUntil) _sulking = false;
        if (_pinching) _b.Play(PetAnimation.Pinch, 0.3);
        else if (_sulking && _b.Mood == PetMood.Idle && !IsDragging) _b.Play(PetAnimation.Sulk, 0.3);
        _b.Bedtime = _rest.Due(busy: HoldStill || Mood != PetMood.Idle || Playing || IsDragging || _pinching);
        var (anim, mirrored) = _b.Tick(dt, _floors.Floors, WorkArea, idle, cursor);
        if (_calmDays && anim is PetAnimation.Sulk or PetAnimation.Sad) anim = PetAnimation.Sit;
        if (Playing && !_b.Riding && anim is not (PetAnimation.Walk or PetAnimation.Jump or PetAnimation.Fall or PetAnimation.Crouch))
        {
            // face the pointer (frames face right); dead zone at her middle so a hug doesn't flicker left/right
            double dx = cursor.X - _b.CenterX;
            if (Math.Abs(dx) > Size * HugReach) _faceLeft = dx < 0;
            mirrored = _faceLeft;
        }
        if (anim == PetAnimation.Pinch) mirrored = _pinchLeft;   // frames stretch her right cheek; mirrored when pulled left
        if (anim == PetAnimation.LookAway) mirrored = _glanceLeft;

        if (_floors.HasLedge) ReleaseUnusedLedge(now, dt);
        Animate(anim, mirrored, fromTimer);
        PublishPosition();
    }

    private void ReleaseUnusedLedge(double now, double dt)
    {
        long floorKey = _b.CurrentFloor?.Key ?? 0, ledgeKey = _floors.LedgeKey;
        _offLedge = floorKey == ledgeKey ? 0 : _offLedge + dt;
        if (LedgeRules.ShouldRelease(true, _b.State, floorKey, ledgeKey, now - _ledgeSetAt, _offLedge))
            _floors.ClearLedge();
    }

    private void Animate(PetAnimation anim, bool mirrored, bool countTick)
    {
        if (_pose != null && anim == PoseAs) mirrored = _poseLeft;
        else _pose = null;
        var a = _pose ?? _sheet[anim];
        if (anim != _anim || mirrored != _mirrored)
        {
            _anim = anim;
            _mirrored = mirrored;
            _frameIndex = 0;
            _frameTicks = 0;
        }
        else if (countTick && ++_frameTicks >= TickPolicy.FrameTicks(a.DurationsMs[_frameIndex], _slow ? _intervalMs : _avgTickMs))
        {
            _frameIndex = (_frameIndex + 1) % a.Frames.Count;
            _frameTicks = 0;
        }
        ApplyFrame();
    }

    private void ApplyFrame()
    {
        var frame = (_pose ?? _sheet[_anim]).FramesFor(_outfit, _holding, _mirrored)[_frameIndex];
        if (!ReferenceEquals(frame, CurrentFrame))
        {
            CurrentFrame = frame;
            FrameChanged?.Invoke();
        }
    }

    private void PublishPosition()
    {
        PublishClip();
        var p = Position;
        if (Math.Abs(p.X - _lastPos.X) < 0.01 && Math.Abs(p.Y - _lastPos.Y) < 0.01) return;
        _lastPos = p;
        PositionChanged?.Invoke();
    }
}
