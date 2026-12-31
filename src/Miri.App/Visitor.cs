using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using Miri.Core;
using Miri.Pet;
using Forms = System.Windows.Forms;

namespace Miri.App;

/// <summary>One entry of the pack: names, texts, pictures and scenes.</summary>
/// <param name="Names">How a message for this entry can begin.</param>
/// <param name="NameEn">The name in English, when it's another one.</param>
/// <param name="PersonaVi">The chat text for this entry. One per language: a small model mixes them up otherwise.</param>
/// <param name="Frames">The json that belongs to every sheet.</param>
/// <param name="Looks">"normal" and "tet", like the rooms.</param>
/// <param name="HerPoses">Extra poses, by name.</param>
internal sealed record ExtrasVisitor(string Name, List<string> Names, string PersonaVi, string PersonaEn, string Frames, Dictionary<string, ExtrasLook> Looks,
    Dictionary<string, List<string>> HerPoses, List<ExtrasBeat> Evening, ExtrasDuo? Duo = null, ExtrasDecor? Decor = null, string? NameEn = null, ExtrasBubble? Bubble = null)
{
    public string NameIn(bool english) => english ? NameEn ?? Name : Name;
}

/// <summary>What the chat bubble looks like for this entry; colours as "#RRGGBB".</summary>
/// <param name="Trim">A thin line inside the frame.</param>
internal sealed record ExtrasBubble(string Fill, string Shade, string Outline, string Trim, string Text, string Muted, string Font);

/// <summary>A sprite sheet and extra pictures, as base64 PNGs.</summary>
internal sealed record ExtrasLook(string Sheet, Dictionary<string, List<string>> Poses);

/// <summary>One moment of a scene: go somewhere, then hold a pose and say something, then wait.</summary>
/// <param name="Who">Which pet the beat is for.</param>
/// <param name="Go">"arrive", "window", "there" or "other"; null = stay.</param>
/// <param name="Side">So many sprite widths beside it, on the floor; null = on it.</param>
/// <param name="Pose">An extra picture, or a PetAnimation; mirrored with Left.</param>
/// <param name="Open">The window opens.</param>
/// <param name="Wait">Seconds until the next one.</param>
internal sealed record ExtrasBeat(string Who, string? Go = null, double? Side = null, string? Pose = null, double Seconds = 0, bool Left = false,
    bool Open = false, ExtrasText? Say = null, double Wait = 0, string? Thing = null, string? Moves = null, double? At = null, string? Apply = null);

/// <summary>Plays beats one after the other. A place that can't be reached doesn't hold up the rest.</summary>
internal sealed class ExtrasScene(IReadOnlyList<ExtrasBeat> beats, Func<ExtrasBeat, bool> go, Func<ExtrasBeat, bool> there, Action<ExtrasBeat> act, Func<double> clock)
{
    public const double Patience = 12;

    private int _n = -1;
    private bool _going;
    private double _until;

    /// <returns>False when it's over.</returns>
    public bool Tick()
    {
        double now = clock();
        if (_going)
        {
            if (!there(beats[_n]) && now < _until) return true;
            Act(now);
        }
        while (now >= _until)
        {
            if (++_n >= beats.Count) return false;
            if ((beats[_n].Go != null || beats[_n].At != null) && go(beats[_n]))
            {
                _going = true;
                _until = now + Patience;
                return true;
            }
            Act(now);
        }
        return true;
    }

    private void Act(double now)
    {
        _going = false;
        _until = now + beats[_n].Wait;
        act(beats[_n]);
    }
}

/// <summary>
/// Runs while the house is open. Has its own <see cref="PetController"/> and <see cref="HouseMind"/>,
/// but never teases, plays with the pointer or sulks. UI thread only.
/// </summary>
internal sealed partial class Visitor
{
    private const double SideWait = 5;      // seconds for the window to be seen, before the start from the side
    private const string Beside = "beside";

    private enum SceneKind { None, Evening, Play, Work, Small }

    private readonly PetController _her;
    private readonly HouseLife _house;
    private readonly Extras _extras;
    private readonly AppShell _shell;
    private readonly MiriSettings _settings;
    private readonly DispatcherTimer _sceneTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly Dictionary<string, SpriteSheet> _sheets = [];
    private List<HouseSpot>? _spots;
    private PetController? _pet;
    private PetWindow? _window;
    private HouseMind? _mind;
    private ExtrasScene? _scene;
    private SceneKind _sceneKind;
    private string? _sceneSpotId;
    private Action<bool>? _onSceneEnd;
    private readonly Func<bool> _inSeason;
    private bool _interrupted, _herSent, _himSent, _workApplied;
    private double _since = double.NaN;     // ready since then
    private double _closeChatAt = double.NaN;
    private string? _herAt, _hisAt;         // spots they arrived at

    private static double Now => Environment.TickCount64 / 1000.0;

    public Visitor(PetController her, HouseLife house, Extras extras, AppShell shell, MiriSettings settings, Func<bool> inSeason)
    {
        (_her, _house, _extras, _shell, _settings, _inSeason) = (her, house, extras, shell, settings, inSeason);
        house.SpotsChanged += OnSpots;
        house.Ticked += Tick;
        house.Fireworks += OnFireworks;
        house.Previewed += OnPreviewed;
        extras.Advanced += _ => { if (extras.Visitor != null) _closeChatAt = Now + 6; };   // time to read what she said
        her.Arrived += id => _herAt = id;
        her.Left += _ => _herAt = null;
        her.Petted += OnHerPetted;
        her.Clicked += OnPetClicked;
        her.PositionChanged += OnHerMoved;
        _sceneTimer.Tick += (_, _) => OnSceneTick();
    }

    /// <summary>A scene is playing.</summary>
    public bool Playing => _scene != null;
    public PetController? Pet => _pet;
    /// <summary>Raised when it starts or stops.</summary>
    public event Action? Changed;

    private void OnSpots(List<HouseSpot>? spots)
    {
        _spots = spots;
        if (spots == null) Leave();
        else _mind?.OnSpots(spots.Where(s => s is { Kind: not ("seat" or "fruit") }));
    }

    private HouseSpot? WindowSpot => _spots?.Find(s => s is { Kind: "window", Visible: true });

    private void Tick()
    {
        if (_extras.Visitor is not { } who)
        {
            Leave();
            return;
        }
        if (_spots == null) return;
        if (_pet == null)
        {
            if (_scene == null) Wait(who);
            return;
        }

        var sheet = SheetNow(who);
        if (!ReferenceEquals(_pet.Sheet, sheet)) _pet.Sheet = sheet;
        if (_pet.Paused != _her.Paused) _pet.Paused = _her.Paused;
        _house.Taken = _mind!.Prop;
        _mind.Taken = _house.Prop;
        if (Playing) return;
        if (_mind.Prop is { } same && same == _house.Prop) _pet.EndVisit();   // she was called to it: make room
        bool atEase = !_pet.Paused && !_pet.HoldStill && _pet.Mood == PetMood.Idle && !_pet.IsDragging;
        bool canCome = atEase && (_pet.Visiting != null ||
            _pet.State is PetState.Sitting or PetState.Walking && _pet.CurrentAnimation is PetAnimation.Sit or PetAnimation.Walk or PetAnimation.Think);
        _mind.Tick(new PetNow(_pet.Visiting, atEase && Mischief.IsFree(_pet), canCome || atEase && _pet is { Bedtime: true, State: PetState.Sleeping }, atEase, PetController.IdleMilliseconds(), _pet.Bedtime));
        if (!Playing && !DecorBusy) TickDuo(who);
        if (!Playing && !DecorBusy) TickSmallHelp();
    }

    // ------------------------------------------------------------------ start and stop

    private void Wait(ExtrasVisitor who)
    {
        if (double.IsNaN(_since)) _since = Now;
        if (Now >= _closeChatAt)
        {
            if (_shell.IsBusy) _closeChatAt = Now + 6;   // time to read this answer too
            else
            {
                _closeChatAt = double.NaN;
                if (!_shell.Typing) _shell.CloseBubble();
            }
        }
        if (WindowSpot == null && Now - _since < SideWait) return;
        if (_extras.Welcomed) Arrive(who);
        else if (PetController.IdleMilliseconds() < 60_000 && !_shell.IsBusy && !_shell.BubbleOpen && !_her.IsDragging && !_her.Paused && DesktopVisible)
            StartScene(who.Evening, SceneKind.Evening, onEnd: _ => { if (_pet != null) _extras.Welcomed = true; });
    }

    private void Arrive(ExtrasVisitor who)
    {
        var pet = _pet = new PetController(SheetNow(who), _settings.Scale) { SurfaceFinder = _her.SurfaceFinder };
        var mind = _mind = new HouseMind(pet.Visit, pet.EndVisit, pet.CarryVisit, () => Now, Random.Shared);
        mind.OnSpots(_spots!.Where(s => s is { Kind: not ("seat" or "fruit") }));
        pet.Arrived += id =>
        {
            _hisAt = id;
            mind.OnArrived(id);
            _house.Send(new HouseMessage(HouseProtocol.Use, Id: id));
        };
        pet.Left += id =>
        {
            _hisAt = null;
            mind.OnLeft(id);
            _house.Send(new HouseMessage(HouseProtocol.Leave, Id: id));
        };
        pet.Petted += OnHisPetted;
        pet.Clicked += OnPetClicked;
        pet.DroppedOn = p => mind.DroppedOn(p.X, p.Y, pet.SizePx);
        _window = new PetWindow(pet) { AllowDrop = false };
        _window.Show();
        _shell.Guest = new Guest(pet, who);
        _shell.GuestCommand = OnGuestCommand;
        if (WindowSpot is { } window)
        {
            _house.Send(new HouseMessage(HouseProtocol.Opening, Id: window.Prop));
            pet.StartAt(window);
        }
        else if (Side(Forms.Screen.AllScreens.Where(s => !s.Primary).Select(s => s.Bounds), Forms.Screen.PrimaryScreen?.Bounds ?? default) is { } right) pet.StartFromSide(right);
        else pet.Start();
        Changed?.Invoke();
    }

    /// <summary>The side with no other screen beside it: true = right, null = none is free.</summary>
    internal static bool? Side(IEnumerable<Rectangle> others, Rectangle primary)
    {
        var beside = others.Where(o => o.Top < primary.Bottom && o.Bottom > primary.Top).ToList();
        if (!beside.Exists(o => o.Left < primary.Left)) return false;
        return beside.Exists(o => o.Right > primary.Right) ? null : true;
    }

    /// <summary>The house is closed, or it all started again.</summary>
    public void Leave()
    {
        _since = double.NaN;
        CancelDecor(sendCancel: false);
        StopReactions();
        if (_sceneKind == SceneKind.Evening) _onSceneEnd = null;   // the house closed: it starts over next time
        EndScene(done: false);
        if (_pet is not { } pet) return;
        pet.Petted -= OnHisPetted;
        pet.Clicked -= OnPetClicked;
        _shell.GuestCommand = null;
        _shell.Guest = null;
        pet.Stop();
        _window?.Close();
        (_pet, _window, _mind, _hisAt) = (null, null, null, null);
        _house.Taken = null;
        Changed?.Invoke();
    }

    private SpriteSheet SheetNow(ExtrasVisitor who)
    {
        string look = Look;
        if (_sheets.TryGetValue(look, out var sheet)) return sheet;
        using var png = new MemoryStream(Convert.FromBase64String(who.Looks[look].Sheet));
        return _sheets[look] = SpriteFactory.Load(png, who.Frames, look);
    }

    private string Look => Wardrobe.Other(_settings.OtherOutfit, _inSeason());

    // ------------------------------------------------------------------ scenes

    private void StartScene(List<ExtrasBeat> beats, SceneKind kind, HouseSpot? spot = null, Action<bool>? onEnd = null)
    {
        _interrupted = _herSent = _himSent = _workApplied = false;
        _sceneKind = kind;
        _sceneSpotId = spot?.Id;
        _onSceneEnd = onEnd;
        _scene = new ExtrasScene(beats, Go, b => (b.Who == "her" ? _herAt : _hisAt) == Target(b), Act, () => Now);
        _sceneTimer.Start();
    }

    private void OnSceneTick()
    {
        _her.StayUp();
        _pet?.StayUp();
        if (ShouldInterrupt())
        {
            EndScene(done: false);
            return;
        }
        if (_scene?.Tick() != true) EndScene(done: true);
        else if (_carryPet != null)   // sits down or gets up without moving
        {
            PositionCarry();
            _thingWindow?.Raise();
        }
    }

    private bool ShouldInterrupt() =>
        _interrupted || _her.IsDragging || (_pet?.IsDragging ?? false) || _shell.BubbleInUse ||
        _her.Paused || !DesktopVisible || (_sceneKind == SceneKind.Play && PaceOff);

    private void EndScene(bool done)
    {
        _sceneTimer.Stop();
        if (_scene == null) return;
        var onEnd = _onSceneEnd;
        bool herSent = _herSent, himSent = _himSent;
        _scene = null;
        _sceneKind = SceneKind.None;
        _sceneSpotId = null;
        _onSceneEnd = null;
        _herSent = _himSent = _interrupted = false;
        ClearThing();
        if (!done) _shell.EndSaying();
        if (!done)
        {
            if (herSent && _her.Visiting != null) _her.EndVisit();
            if (himSent && _pet?.Visiting != null) _pet.EndVisit();
            if (!_her.IsDragging) _her.Play(PetAnimation.Sit, 0.1);
            if (_pet is { IsDragging: false } him) him.Play(PetAnimation.Sit, 0.1);
        }
        else
        {
            if (_her.Visiting == Beside) _her.EndVisit();
            if (_pet?.Visiting == Beside) _pet.EndVisit();
        }
        onEnd?.Invoke(done);
    }

    private string? Target(ExtrasBeat b) =>
        b.At != null || b.Side != null ? Beside : b.Go == "there" ? _sceneSpotId : WindowSpot?.Id;

    private bool Go(ExtrasBeat b)
    {
        if (_extras.Visitor is not { } who) return false;
        _shell.EndSaying();   // a pet with an open bubble stays where it is
        bool her = b.Who == "her";
        if (b.Go == "arrive")
        {
            if (_pet == null) Arrive(who);
            return false;
        }
        if ((her ? _her : _pet) is not { } pet) return false;
        var work = ScreenMetrics.WorkAreaDip();
        double floorPx = ScreenMetrics.ToPx(work.Bottom);
        double leftPx = ScreenMetrics.ToPx(work.Left);
        double maxLeftPx = Math.Max(leftPx, ScreenMetrics.ToPx(work.Right) - pet.SizePx);
        if (b.At is { } directX)
        {
            ClearAt(her);
            return SendVisit(pet, her, BesideSpot(Math.Clamp(directX, leftPx, maxLeftPx), floorPx));
        }
        if (b.Side is not { } side)
        {
            var spot = b.Go == "there" ? SceneSpot : WindowSpot;
            if (spot == null) return false;
            ClearAt(her);
            return SendVisit(pet, her, spot with { Seconds = 60 });
        }
        var other = her ? _pet : _her;
        double? at = b.Go == "window" ? WindowSpot?.X
            : b.Go == "there" ? SceneSpot?.X
            : other == null ? null : ScreenMetrics.ToPx(other.Position.X);
        if (at is not { } x) return false;
        // whoever is walked to waits there, unless in the middle of a pose
        if (b.Go is not ("window" or "there") && other is { Visiting: null, CurrentAnimation: PetAnimation.Sit or PetAnimation.Walk or PetAnimation.Think })
            other.Play(PetAnimation.Sit, ExtrasScene.Patience);
        // the last beside is over first, or arriving again couldn't be told from being there still
        ClearAt(her);
        return SendVisit(pet, her, BesideSpot(x + side * pet.SizePx, floorPx));
    }

    private void ClearAt(bool her)
    {
        if (her) _herAt = null;
        else _hisAt = null;
    }

    private bool SendVisit(PetController pet, bool her, HouseSpot spot)
    {
        if (her && pet.Sulking) pet.Forgive();   // nobody walks while sulking
        bool ok = pet.Visit(spot);
        if (ok)
        {
            if (her) _herSent = true;
            else _himSent = true;
        }
        return ok;
    }

    private static HouseSpot BesideSpot(double xPx, double floorPx) =>
        new(Beside, Beside, Beside, xPx, floorPx, null, "Sit", null, 60, 0, true, false);

    private void Act(ExtrasBeat b)
    {
        if (_extras.Visitor is not { } who) return;
        bool her = b.Who == "her";
        if (b.Open && WindowSpot is { } window) _house.Send(new HouseMessage(HouseProtocol.Opening, Id: window.Prop));
        if (b.Apply != null)
        {
            if (b.Apply == "") _workApplied = true;
            _house.Send(new HouseMessage(HouseProtocol.Apply, Id: b.Apply == "" ? null : b.Apply));
        }
        if ((her ? _her : _pet) is not { } pet) return;
        if (b.Pose is { } name)
        {
            if (her && pet.Sulking) pet.Forgive();
            ApplyPose(who, pet, her, name, b.Seconds, b.Left);
        }
        if (b.Thing != null || b.Moves != null) UpdateThing(who, pet, b);
        if (b.Say is { } text) _shell.Say(_shell.In(text), pet);
    }

    private void ApplyPose(ExtrasVisitor who, PetController pet, bool her, string name, double seconds, bool left)
    {
        var extra = (her ? who.HerPoses : who.Looks[Look].Poses).GetValueOrDefault(name);
        var pose = extra != null ? SpriteFactory.Pose(extra.Select(Convert.FromBase64String), 400, her ? PetAnimation.Sit : null)
            : pet.Sheet[Enum.TryParse<PetAnimation>(name, out var a) ? a : PetAnimation.Sit];
        pet.Pose(pose, seconds, left);
    }
}

/// <summary>Who a message goes to.</summary>
internal sealed record Guest(PetController Pet, ExtrasVisitor Who)
{
    /// <summary>True when the message begins with one of the names.</summary>
    public bool IsMeant(string text)
    {
        string words = ExtrasRules.Words(text);
        return Who.Names.Exists(n => words.StartsWith(ExtrasRules.Words(n), StringComparison.Ordinal)) || CalledInEnglish(text);
    }

    /// <summary>The English name can be an everyday word, so alone it counts only as an address: "Name, ...", "Name ơi" or nothing else.</summary>
    private bool CalledInEnglish(string text) =>
        Who.NameEn is { } name && Regex.IsMatch(text, $@"^\W*{Regex.Escape(name)}\s*(?:[,:!?.]|ơi\b|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The message without the name, whose accents would make any message look Vietnamese.</summary>
    public string Without(string text)
    {
        string words = ExtrasRules.Words(text);
        int count = Who.Names.Select(ExtrasRules.Words).Where(n => words.StartsWith(n, StringComparison.Ordinal)).Select(n => n.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length).DefaultIfEmpty().Max();
        if (count == 0 && CalledInEnglish(text)) count = ExtrasRules.Words(Who.NameEn!).Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        string rest = Regex.Replace(text, $@"^(?:\W*\w[\w'’\p{{M}}]*){{{count}}}\W*", "");
        return rest == "" ? text : rest;
    }
}
