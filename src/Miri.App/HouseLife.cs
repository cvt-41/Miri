using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using Miri.Core;
using Miri.Pet;

namespace Miri.App;

/// <summary>
/// Miri lives in her house (Miri.Home.exe): connects the pet, the pipe and <see cref="HouseMind"/>. UI thread only.
/// </summary>
internal sealed class HouseLife
{
    private readonly PetController _pet;
    private readonly Func<bool> _uiBusy, _inSeason;
    private readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly HouseMind _mind;
    private HouseClient? _client, _former;
    private bool _connected;
    private string? _theme;   // last one sent on this connection

    private readonly Extras? _extras;

    /// <summary>What the house has now; null = no house.</summary>
    public event Action<List<HouseSpot>?>? SpotsChanged;
    /// <summary>Once a second while the house is there, after her own turn.</summary>
    public event Action? Ticked;
    /// <summary>The house answered an arrange request, or dropped it (Cancel).</summary>
    public event Action<HouseMessage>? Previewed;
    /// <summary>The house started its fireworks show.</summary>
    public event Action? Fireworks;
    /// <summary>True while connected to the house pipe.</summary>
    public bool Connected => _connected;
    /// <summary>The furniture she is going to or using.</summary>
    public string? Prop => _mind.Prop;
    /// <summary>Furniture that isn't free for her.</summary>
    public string? Taken { set => _mind.Taken = value; }
    public void Send(HouseMessage message) => _client?.Send(message);

    /// <summary>The user is doing something with the furniture: no teasing for a while.</summary>
    public event Action? Touched;
    /// <summary>The papers were clicked.</summary>
    public event Action<List<ExtrasText>>? PapersOpened;

    /// <param name="uiBusy">True while the brain works or the chat bubble / an approval is showing.</param>
    /// <param name="inSeason">True on the days of the Tết room.</param>
    public HouseLife(PetController pet, Func<bool> uiBusy, Func<bool> inSeason, Extras? extras = null)
    {
        _extras = extras;
        _pet = pet;
        _uiBusy = uiBusy;
        _inSeason = inSeason;
        _mind = new HouseMind(pet.Visit, pet.EndVisit, pet.CarryVisit, () => Environment.TickCount64 / 1000.0, Random.Shared);
        _timer.Tick += (_, _) => Tick();
        pet.Arrived += id =>
        {
            _mind.OnArrived(id);
            _extras?.OnArrived(_mind.KindOf(id));
            _client?.Send(new HouseMessage(HouseProtocol.Use, Id: id));
        };
        pet.Left += id =>
        {
            _mind.OnLeft(id);
            _extras?.OnLeft();
            _client?.Send(new HouseMessage(HouseProtocol.Leave, Id: id));
        };
        pet.DroppedOn = p => _mind.DroppedOn(p.X, p.Y, pet.SizePx);
        if (extras == null) return;
        extras.Changed += SendScene;
        extras.Missed += () => pet.Play(PetAnimation.Confused, 1.5);
        extras.Cross += pet.Sulk;
        extras.Sign += () => pet.LookAway(left: false);
        extras.Looks += () => pet.LookAway(Toward(extras.PeekPlace) < 0);
        extras.Goes += _mind.CallTo;
        pet.Petted += extras.OnPetted;
    }

    /// <summary>Opens the house if it's installed next to Miri, and moves in as soon as one is there.</summary>
    /// <returns>False: no house app next to Miri.</returns>
    public bool Start()
    {
        if (_client == null)
        {
            _former?.TakeBack();
            HouseClient? c = null;
            void OnUi(Action what) => _ui.BeginInvoke(() => { if (_client == c) what(); });   // nothing late from an old one
            _client = c = new HouseClient(HouseProtocol.PipeName, m => OnUi(() => OnMessage(m)), on => OnUi(() => OnConnected(on)));
            c.Start();
        }
        string exe = Path.Combine(AppContext.BaseDirectory, "Miri.Home.exe");
        if (!File.Exists(exe)) return false;
        Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false })?.Dispose();   // a second one closes itself
        return true;
    }

    /// <summary>Moves out; <paramref name="closeHouse"/> also closes the house app.</summary>
    public void Stop(bool closeHouse)
    {
        var client = _client;
        _client = null;
        _former = client ?? _former;
        client?.Stop(closeHouse ? new HouseMessage(HouseProtocol.Quit) : null);
        OnConnected(false);
    }

    private void OnConnected(bool on)
    {
        _connected = on;
        _theme = null;
        _timer.IsEnabled = on;
        if (on) SendTheme();
        else
        {
            _mind.OnClosed();
            SpotsChanged?.Invoke(null);
            Fit(false);
        }
    }

    private void OnMessage(HouseMessage m)
    {
        if (m.Type == HouseProtocol.Spots)
        {
            _mind.OnSpots(m.Spots);
            SpotsChanged?.Invoke(m.Spots ?? []);
        }
        else if (m.Type == HouseProtocol.Call)
        {
            _pet.StayUp();
            _mind.OnCall(m.Id);
            Tick();
        }
        else if (m.Type is HouseProtocol.Preview or HouseProtocol.Cancel)
        {
            Previewed?.Invoke(m);
        }
        else if (m.Type == HouseProtocol.Try)
        {
            if (m.Id == "fireworks")
            {
                _pet.StayUp();
                Fireworks?.Invoke();
            }
            else if (_extras != null) OnTry(m.Id, m.Text);
        }
    }

    private async void OnTry(string? id, string? text)
    {
        try
        {
            switch (id)
            {
                case "room": await _extras!.SetActive(text == "tet"); break;
                case "click": if (_extras!.Open) Touched?.Invoke(); break;
                case "paper": if (_extras!.Papers is { Count: > 0 } papers) PapersOpened?.Invoke(papers); break;
                case "view": _extras!.Shoo(seen: text != "no"); break;
                case "reminders": _extras!.NoNudges = text == "off"; break;
                default: await _extras!.OnTry(id, text); break;
            }
        }
        catch (Exception ex) { Logs.Error("House: " + ex); }
    }

    private async void Fit(bool on)
    {
        if (_extras == null) return;
        try { await _extras.SetActive(on); }
        catch (Exception ex) { Logs.Error("House: " + ex); }
    }

    private void SendScene()
    {
        _mind.Lead = _extras!.Lead;
        _mind.Beside = _extras.Beside;
        _client?.Send(new HouseMessage(HouseProtocol.Progress, Scene: _extras.Scene));
    }

    /// <summary>Food for her. False: just feed her where she is.</summary>
    public bool Fed()
    {
        if (!_connected || _extras?.Lead is not { Length: > 0 } lead) return false;
        _pet.StayUp();
        _mind.CallTo(lead);
        Tick();
        return true;
    }

    /// <summary>The room follows the season, not what she wears.</summary>
    private void SendTheme()
    {
        string theme = _inSeason() ? "tet" : "normal";
        if (theme == _theme) return;
        _theme = theme;
        _client?.Send(new HouseMessage(HouseProtocol.Theme, Id: theme));
    }

    /// <summary>How far the nearest of this furniture that can be seen is, in screen pixels; negative = to her left.</summary>
    private double Toward(string? place)
    {
        double me = ScreenMetrics.ToPx(_pet.Position.X);
        return place != null && _mind.Seen(place) is { Count: > 0 } spots ? spots.Select(s => s.X - me).MinBy(Math.Abs) : double.PositiveInfinity;
    }

    private bool AtEase => !_uiBusy() && !_pet.Paused && _pet.Mood == PetMood.Idle && !_pet.Sulking && !_pet.Pinching && !_pet.IsDragging;

    /// <summary>She may set off for somewhere, also from other furniture.</summary>
    // Think: she only looks at the cursor, which is near her when you click furniture beside her
    public bool CanCome => AtEase && (_pet.Visiting != null ||
        _pet.State is PetState.Sitting or PetState.Walking && _pet.CurrentAnimation is PetAnimation.Sit or PetAnimation.Walk or PetAnimation.Think);

    private void Tick()
    {
        if (!_connected) return;
        SendTheme();
        if (_mind.Called) _pet.StayUp();
        _extras?.Tick(PetController.IdleMilliseconds() < 60_000, _uiBusy());
        bool atEase = AtEase;
        if (_extras is { Open: true } extras)
        {
            string? place = extras.PeekPlace;
            bool free = Mischief.IsFree(_pet);
            extras.Talk(new ExtrasMoment(PetController.IdleMilliseconds(), atEase,
                Asleep: _pet.State == PetState.Sleeping || _pet.CurrentAnimation == PetAnimation.Sleep,
                ViewFree: place != null && _mind.Seen(place).Count > 0,
                Near: Math.Abs(Toward(place)) < 300,
                // Windows calls the bare desktop "busy" too: then her furniture can be seen
                CanGo: free && (_mind.Seen(null).Count > 0 || Win32.CanShowProp())));
        }
        _mind.Tick(new PetNow(_pet.Visiting, atEase && Mischief.IsFree(_pet), CanCome || atEase && _pet is { Bedtime: true, State: PetState.Sleeping }, atEase, PetController.IdleMilliseconds(), _pet.Bedtime));
        Ticked?.Invoke();
    }
}
