using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Miri.Core;
using Miri.Pet;

namespace Miri.App;

internal sealed partial class Visitor
{
    private const double SideGapPx = 80;
    private const double SulkWaitSeconds = 10;
    private const double PatCooldownSeconds = 600;

    private readonly DuoDirector _director = new(Random.Shared, () => Now);
    private readonly Dictionary<string, BitmapSource[]> _thingFrames = [];
    private Mischief? _mischief;
    private double _sulkSince = double.NaN;
    private bool _sulkPlayed;
    private DateOnly _lateNight;
    private bool _wasDragged, _watchLand;
    private double _watchLandUntil;
    private double _fireworksUntil;
    private readonly Dictionary<string, double> _lastPat = [];
    private DispatcherTimer? _teaseTimer, _patTimer, _wishTimer;
    private string? _pendingPatKey;
    private bool _pendingPatHer;

    private PropWindow? _thingWindow;
    private BitmapSource[]? _activeThing;
    private PetController? _carryPet;
    private (double X, double FromY, double ToY) _fallFrom;

    private string Pace => _settings.Pace is "calm" or "off" ? _settings.Pace : "lively";
    private bool PaceOff => Pace == "off";
    private bool DesktopVisible => _spots?.Exists(s => s.Visible) == true || Win32.CanShowProp();
    private HouseSpot? SceneSpot => _sceneSpotId == null ? null : _spots?.Find(s => s.Id == _sceneSpotId && s.Visible);

    /// <summary>Subscribes to mischief events for reactions.</summary>
    public void Watch(Mischief mischief)
    {
        if (_mischief != null) _mischief.Teased -= OnTeased;
        _mischief = mischief;
        mischief.Teased += OnTeased;
    }

    private bool BothFree(bool allowHerSulk = false)
    {
        if (_pet is not { } him) return false;
        bool herFree = (allowHerSulk && _her.Sulking)
            ? !_her.Paused && !_her.IsDragging && _her.Mood == PetMood.Idle
            : Mischief.IsFree(_her) && !_her.IsDragging && !_her.Sulking;
        bool himFree = Mischief.IsFree(him) && !him.IsDragging;
        return herFree && himFree && !_shell.IsBusy && !_shell.BubbleOpen && DesktopVisible;
    }

    private bool CanReact() =>
        !PaceOff && _pet != null && _extras.Welcomed && !Playing && !DecorBusy &&
        !_shell.IsBusy && !_shell.BubbleOpen && !_her.Paused && DesktopVisible;

    private HouseSpot? FindSpot(List<string>? kinds)
    {
        if (kinds is not { Count: > 0 } || _spots == null) return null;
        foreach (var kind in kinds)
            if (_spots.Find(s => s.Kind == kind && s.Visible) is { } spot) return spot;
        return null;
    }

    private bool Ready(ExtrasPlay play)
    {
        bool night = LayoutIsNight(HouseClock.Now);
        bool okWhen = play.When switch
        {
            null or "" => true,
            "tet" => _her.Outfit != Outfit.None,   // it is about her hat
            "plain" => Look != "tet",
            "night" => night,
            "sulk" => true,
            "fireworks" => true,
            _ => false,
        };
        return okWhen && (play.Kinds is not { Count: > 0 } || FindSpot(play.Kinds) != null);
    }

    private static bool LayoutIsNight(DateTime now) => now.Hour is >= 18 or < 6;

    private void StartPlay(ExtrasPlay play, ExtrasBeat? first = null, bool? lines = null, SceneKind kind = SceneKind.Play)
    {
        bool withLines = _director.Started(play);
        var beats = DuoDirector.Beats(play, Random.Shared, lines ?? withLines, first);
        var spot = FindSpot(play.Kinds);
        StartScene(beats, kind, spot);
    }

    private void TickDuo(ExtrasVisitor who)
    {
        if (who.Duo is not { } duo) return;

        if (!_her.Sulking)
        {
            _sulkSince = double.NaN;
            _sulkPlayed = false;
        }
        else
        {
            if (double.IsNaN(_sulkSince)) _sulkSince = Now;
            if (!_sulkPlayed && !PaceOff && _extras.Welcomed && Now - _sulkSince >= SulkWaitSeconds && BothFree(allowHerSulk: true))
            {
                var sulks = duo.Plays.Where(p => p.When == "sulk" && Ready(p)).ToList();
                if (sulks.Count > 0)
                {
                    _sulkPlayed = true;
                    StartPlay(sulks[Random.Shared.Next(sulks.Count)]);
                    return;
                }
            }
        }

        if (Now < _fireworksUntil && !PaceOff && _extras.Welcomed && BothFree() && duo.Plays.Find(p => p.When == "fireworks" && Ready(p)) is { } show)
        {
            _fireworksUntil = 0;
            StartPlay(show);
            return;
        }

        if (_watchLand)
        {
            if (Now > _watchLandUntil) _watchLand = false;
            else if (_her.State == PetState.Sitting && CheckSideBySide(who)) return;
        }

        if (!PaceOff && _extras.Welcomed && _director.Due(Pace) && BothFree())
        {
            if (_director.Pick(duo.Plays, Ready) is { } play)
            {
                StartPlay(play);
                return;
            }
        }

        var nowTime = HouseClock.Now;
        var day = ExtrasRules.Day(nowTime);
        if (!PaceOff && _extras.Welcomed && !DecorBusy && nowTime is { Hour: 21, Minute: >= 30 } && _lateNight != day &&
            PetController.IdleMilliseconds() < 60_000 && BothFree() &&
            _spots?.Exists(s => s.Kind == "lamp") == true &&
            duo.Lines.TryGetValue("late", out var lateLine) && who.Decor is { } decor)
        {
            _lateNight = day;
            _ = RunArrangeAsync(who, decor, new HouseArrange("lamp-off"), lateLine, silentIfNone: true);
        }
    }

    private void OnFireworks()
    {
        _fireworksUntil = Now + 45;   // the show takes a minute: as soon as nothing else is going on
        _pet?.StayUp();
    }

    private void OnHerMoved()
    {
        if (_her.IsDragging)
        {
            _wasDragged = true;
            _watchLand = false;
            return;
        }
        if (!_wasDragged) return;
        _wasDragged = false;
        _watchLand = true;
        _watchLandUntil = Now + 5;
        if (_her.State == PetState.Sitting && _extras.Visitor is { } who) CheckSideBySide(who);
    }

    private bool CheckSideBySide(ExtrasVisitor who)
    {
        if (PaceOff || Playing || DecorBusy || _pet is not { } him || !_extras.Welcomed || who.Duo is not { } duo)
        {
            _watchLand = false;
            return false;
        }
        double hx = ScreenMetrics.ToPx(_her.Position.X), hy = ScreenMetrics.ToPx(_her.Position.Y);
        double bx = ScreenMetrics.ToPx(him.Position.X), by = ScreenMetrics.ToPx(him.Position.Y);
        double dx = Math.Max(0, Math.Max(hx - (bx + him.SizePx), bx - (hx + _her.SizePx)));
        double dy = Math.Max(0, Math.Max(hy - (by + him.SizePx), by - (hy + _her.SizePx)));
        if (Math.Sqrt(dx * dx + dy * dy) > SideGapPx)
        {
            _watchLand = false;
            return false;
        }
        if (!BothFree()) return false;   // wait out the brief landing crouch until _watchLandUntil
        _watchLand = false;
        if (_director.Pick(duo.Plays, Ready) is not { } play) return false;
        if (!_director.SideBySide()) return false;
        ExtrasBeat? first = duo.Lines.TryGetValue("side", out var line) ? new ExtrasBeat("her", Say: line, Wait: 4) : null;
        StartPlay(play, first, lines: false);
        return true;
    }

    // ------------------------------------------------------------------ reactions

    private void OnTeased()
    {
        if (PaceOff || _pet == null || !_extras.Welcomed) return;
        _teaseTimer?.Stop();
        _teaseTimer = After(3, () =>
        {
            if (!CanReact() || _pet is not { } him || _extras.Visitor is not { Duo: { } duo } who) return;
            if (!duo.Lines.TryGetValue("tease", out var line)) return;
            ApplyPose(who, him, her: false, "bow", 4, left: false);
            _shell.Say(_shell.In(line), him);
        });
        _teaseTimer.Start();
    }

    private void OnHisPetted()
    {
        if (Playing) { _interrupted = true; return; }
        QueuePatReaction("pat-him", speakerIsHer: true);
    }

    private void OnHerPetted()
    {
        if (Playing) { _interrupted = true; return; }
        QueuePatReaction("pat-her", speakerIsHer: false);
    }

    private void QueuePatReaction(string key, bool speakerIsHer)
    {
        if (PaceOff || _pet == null || !_extras.Welcomed || Now - _lastPat.GetValueOrDefault(key, double.NegativeInfinity) < PatCooldownSeconds) return;
        if (_patTimer?.IsEnabled == true) return;
        _pendingPatKey = key;
        _pendingPatHer = speakerIsHer;
        _patTimer = After(2, () =>
        {
            if (!CanReact() || _pendingPatKey is not { } k) return;
            if (_extras.Visitor?.Duo?.Lines.GetValueOrDefault(k) is not { } line) return;
            var speaker = _pendingPatHer ? _her : _pet;
            if (speaker == null) return;
            _lastPat[k] = Now;
            if (!_pendingPatHer || !speaker.Sulking) speaker.Play(PetAnimation.Happy, 2);
            _shell.Say(_shell.In(line), speaker);
        });
        _patTimer.Start();
    }

    private void OnPetClicked()
    {
        if (Playing) _interrupted = true;
    }

    private void StopReactions()
    {
        _teaseTimer?.Stop();
        _patTimer?.Stop();
        _wishTimer?.Stop();
        _watchLand = false;
    }

    private static DispatcherTimer After(double seconds, Action what)
    {
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        t.Tick += (_, _) => { t.Stop(); what(); };
        return t;
    }

    // ------------------------------------------------------------------ loose prop

    private void UpdateThing(ExtrasVisitor who, PetController pet, ExtrasBeat b)
    {
        if (b.Thing == "")
        {
            ClearThing();
            return;
        }
        var frames = b.Thing != null ? GetThingFrames(who, b.Thing) : _activeThing;
        if (frames == null || frames.Length == 0) return;
        _activeThing = frames;

        string move = b.Moves ?? "carry";
        if (move == "carry")
        {
            if (_carryPet != null) _carryPet.PositionChanged -= PositionCarry;
            _carryPet = pet;
            var (x, y) = CarryPos(pet, frames[0]);
            EnsureThingWindow(frames[0], x, y);
            _thingWindow!.MovePx(x, y);
            _carryPet.PositionChanged += PositionCarry;
        }
        else if (move == "fall")
        {
            DetachCarry();
            var work = ScreenMetrics.WorkAreaDip();
            double workRightPx = ScreenMetrics.ToPx(work.Right);
            double floorPx = ScreenMetrics.ToPx(work.Bottom);
            double px = ScreenMetrics.ToPx(pet.Position.X);
            double feetPx = ScreenMetrics.ToPx(pet.FeetY);
            var fallFrame = frames[^1];
            double w = fallFrame.PixelWidth * _settings.Scale;
            double h = fallFrame.PixelHeight * _settings.Scale;
            double x = Math.Min(px + pet.SizePx, Math.Max(0, workRightPx - w));
            double fromY = feetPx - h;
            double toY = Math.Max(fromY, floorPx - h);
            _fallFrom = (x, fromY, toY);
            EnsureThingWindow(fallFrame, x, fromY);
            _thingWindow!.SlideY(x, fromY, toY, 0.5, fall: true);
        }
        else if (move == "back")
        {
            DetachCarry();
            var backFrame = frames[0];
            double taller = (backFrame.PixelHeight - frames[^1].PixelHeight) * _settings.Scale;   // it fell lying and goes back standing
            EnsureThingWindow(backFrame, _fallFrom.X, _fallFrom.ToY - taller);
            _thingWindow!.SlideY(_fallFrom.X, _fallFrom.ToY - taller, _fallFrom.FromY - taller, 0.5, fall: false);
        }
    }

    private (double X, double Y) CarryPos(PetController pet, BitmapSource frame)
    {
        double px = ScreenMetrics.ToPx(pet.Position.X);
        double py = ScreenMetrics.ToPx(pet.Position.Y);
        double w = frame.PixelWidth * _settings.Scale;
        double h = frame.PixelHeight * _settings.Scale;
        bool walks = pet.CurrentAnimation == PetAnimation.Walk;   // in her mouth: she sits facing you
        double x = px + pet.SizePx * (!walks ? 0.4 : pet.FacingLeft ? 0.15 : 0.85) - w / 2.0;
        double y = py + pet.SizePx * (walks ? 19.0 : 17.0) / 32.0 - h / 2.0;
        return (x, y);
    }

    private void PositionCarry()
    {
        if (_carryPet is not { } pet || _thingWindow == null || _activeThing == null) return;
        var (x, y) = CarryPos(pet, _activeThing[0]);
        _thingWindow.MovePx(x, y);
    }

    private void EnsureThingWindow(BitmapSource frame, double xPx, double yPx)
    {
        if (_thingWindow == null)
        {
            _thingWindow = new PropWindow();
            _thingWindow.StartLoose(frame, _settings.Scale, xPx, yPx);
        }
        else
        {
            _thingWindow.SetLooseFrame(frame, _settings.Scale);
        }
    }

    private void DetachCarry()
    {
        if (_carryPet == null) return;
        _carryPet.PositionChanged -= PositionCarry;
        _carryPet = null;
    }

    private void ClearThing()
    {
        DetachCarry();
        _thingWindow?.CloseSafe();
        _thingWindow = null;
        _activeThing = null;
    }

    private BitmapSource[]? GetThingFrames(ExtrasVisitor who, string name)
    {
        if (_thingFrames.TryGetValue(name, out var cached)) return cached;
        if (who.Duo?.Things.GetValueOrDefault(name) is not { Count: > 0 } raw) return null;
        var frames = new BitmapSource[raw.Count];
        for (int i = 0; i < raw.Count; i++)
        {
            using var ms = new MemoryStream(Convert.FromBase64String(raw[i]));
            BitmapSource src = BitmapDecoder.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
            if (src.Format != PixelFormats.Bgra32)
                src = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            src.Freeze();
            frames[i] = src;
        }
        return _thingFrames[name] = frames;
    }
}
