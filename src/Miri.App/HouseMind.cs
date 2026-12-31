using Miri.Core;

namespace Miri.App;

/// <summary>What she is doing right now, as far as the house cares.</summary>
/// <param name="Visiting">The spot she is going to or using.</param>
/// <param name="Free">Nothing going on: the same test as for teasing.</param>
/// <param name="CanCome">She may set off for a call or for bed, also from other furniture.</param>
/// <param name="AtEase">Nobody is chatting with her: she may be woken or leave the bed.</param>
/// <param name="Bedtime">To bed now, whether you are there or not.</param>
internal readonly record struct PetNow(string? Visiting, bool Free, bool CanCome, bool AtEase, uint IdleMs, bool Bedtime = false);

/// <summary>
/// Decides when she visits which furniture (docs/house/PLAN.md, section 4). Pure logic: <see cref="HouseLife"/>
/// ticks it once a second and connects it to the pet and the pipe.
/// </summary>
internal sealed class HouseMind(Func<HouseSpot, bool> visit, Action<bool> endVisit, Action<double, double> carry, Func<double> clock, Random rng)
{
    /// <summary>Before the normal sleep where she sits (2 minutes).</summary>
    public const uint BedAfterIdleMs = 90_000;
    private const double Word = 20;       // seconds at furniture where she may say something
    private const double Patience = 10;   // seconds a call or rolling yarn is remembered while she can't go

    private List<HouseSpot> _spots = [];
    private HouseSpot? _at;               // going to or using, where it is now
    private bool _there, _forTheNight, _bedtime;
    private double _bedUntil;
    private double _nextAt = clock() + Pause(rng);
    private string? _last;
    private string? _call;
    private double _callUntil;
    private string? _put;                 // where you put her down: she may go there even from her seat
    private HouseSpot? _chase;            // yarn she nudged, where it was then
    private double _chaseUntil;
    private int _chasesLeft;

    /// <summary>While the house has a seat for her: the only kind she can still be called to.</summary>
    public string? Lead { get; set; }
    /// <summary>Kinds she goes to when she's put down beside or on them, and where she stays long enough for a word.</summary>
    public IReadOnlyCollection<string> Beside { get; set; } = [];

    /// <summary>The house has a seat for her now.</summary>
    public bool Called => Seat != null;

    /// <summary>The furniture she is going to or using.</summary>
    public string? Prop => _at?.Prop;
    /// <summary>Furniture that is taken: not for her, unless you call her to it.</summary>
    public string? Taken { get; set; }

    private HouseSpot? Seat => _spots.Find(s => s is { Kind: "seat", Visible: true });

    public List<HouseSpot> Seen(string? kind) => _spots.FindAll(s => s.Visible && (kind == null || s.Kind == kind));

    public string? KindOf(string id) => _spots.Find(s => s.Id == id)?.Kind;

    private static double Pause(Random rng) => 25 + rng.NextDouble() * 45;

    // ------------------------------------------------------------------ from the house

    public void OnSpots(IEnumerable<HouseSpot?>? spots)
    {
        _spots = [.. (spots ?? []).OfType<HouseSpot>().Where(s => s.Id != null && s.Prop != null && s.Kind != null)];
        if (_at is not { } old) return;
        var now = _spots.Find(s => s.Id == old.Id);
        // the bowl counts as not visible once she eats from it
        if (now == null || (old.Visible && !now.Visible && now.Kind != "bowl" && !(_forTheNight && _bedtime)))
        {
            endVisit(true);
            Over();
            return;
        }
        _at = now;
        if ((now.X != old.X || now.Feet != old.Feet) && !(now.Chase && _there)) carry(now.X - old.X, now.Feet - old.Feet);
    }

    /// <param name="id">Of a prop or one of its spots.</param>
    public void OnCall(string? id)
    {
        _call = id;
        _put = null;
        _callUntil = clock() + Patience;
    }

    public void CallTo(string kind)
    {
        if ((_spots.Find(s => s.Kind == kind && s.Visible) ?? _spots.Find(s => s.Kind == kind)) is { } spot) OnCall(spot.Id);
    }

    /// <summary>The house is gone, maybe in the middle of a visit.</summary>
    public void OnClosed()
    {
        _call = null;
        _chase = null;
        OnSpots(null);
    }

    /// <summary>The bed under this physical point (between her paws), to sleep in when she's dropped there.</summary>
    public HouseSpot? DroppedOn(double x, double feet, int sizePx)
    {
        var seat = Seat;
        if (_spots.Find(s => s.Visible && s.Kind != "seat" && s.Prop != seat?.Prop && Beside.Contains(s.Kind) && Math.Abs(s.X + sizePx / 2.0 - x) < sizePx * 1.5 &&
                             feet > s.Feet - sizePx * 2.2 && feet < s.Feet + sizePx * 0.4) is { } near)
        {
            OnCall(near.Id);   // she walks the last steps
            _put = near.Id;
            return null;
        }
        if (seat != null) return null;
        return _spots.Find(s => s is { Kind: "bed", Visible: true } && s.Prop != Taken && Math.Abs(s.X + sizePx / 2.0 - x) < sizePx * 0.6 &&
                         feet > s.Feet - sizePx * 0.6 && feet < s.Feet + sizePx * 0.4) is { } bed ? Lasting(bed) : null;
    }

    // ------------------------------------------------------------------ from the pet

    public void OnArrived(string id)
    {
        if (_at?.Id != id) _at = _spots.Find(s => s.Id == id);   // dropped there
        _there = true;
        if (_at is not { } s) return;
        _bedUntil = clock() + s.Seconds;
        if (!s.Chase) _chasesLeft = 0;
        else if (_chase == null) _chasesLeft = 3 + rng.Next(2);
        _chase = s.Chase ? s : null;
        _chaseUntil = clock() + s.Seconds + Patience;
    }

    public void OnLeft(string id)
    {
        _last = id;
        Over();
    }

    private void Over()
    {
        _at = null;
        _there = _forTheNight = false;
        _nextAt = clock() + Pause(rng);
    }

    // ------------------------------------------------------------------ her own decisions

    public void Tick(PetNow pet)
    {
        double now = clock();
        if (_at != null && !_there && pet.Visiting != _at.Id) Over();   // something stopped her on the way
        _bedtime = pet.Bedtime;
        bool away = _bedtime || pet.IdleMs >= BedAfterIdleMs, inBed = _there && _at?.Kind == "bed";

        if (_forTheNight || inBed)
        {
            _forTheNight |= away;
            if (away) return;
            if (pet.AtEase && (_forTheNight || now >= _bedUntil))
            {
                endVisit(false);
                if (_at != null) Over();   // she wasn't there yet
                return;
            }
        }

        if (_call != null && Answer(_call, pet, now)) return;

        if (Seat is { } seat)
        {
            if (_at?.Kind != "seat" && (_at == null || (_at.Kind != Lead && _at.Id != _put)) && pet.CanCome) Go(seat);
            return;
        }

        if (away)
        {
            // at bedtime she sleeps behind your windows, so the bed may be covered; the rug is for whoever finds it taken
            HouseSpot? Free(string kind) => _spots.Find(s => s.Kind == kind && (s.Visible || _bedtime) && s.Prop != Taken);
            if (pet.CanCome && (Free("bed") ?? (_bedtime ? Free("rug") : null)) is { } bed)
                _forTheNight = Go(bed with { Anim = "Sleep", Then = null, Seconds = double.PositiveInfinity });
            return;
        }

        if (_chase is { } yarn && _at == null)
        {
            if (_chasesLeft == 0 || now > _chaseUntil) _chase = null;
            else if (pet.Free && _spots.Find(s => s.Id == yarn.Id) is { Visible: true } rolled && (rolled.X, rolled.Feet) != (yarn.X, yarn.Feet) && Go(rolled))
                _chasesLeft--;
            return;
        }

        if (!pet.Free || now < _nextAt) return;
        var open = _spots.Where(s => s.Visible && s.Kind != "seat" && s.Prop != Taken).ToList();
        var other = open.Where(s => s.Id != _last).ToList();
        if (other.Count > 0) open = other;
        if (open.Count > 0) Go(open[rng.Next(open.Count)]);
    }

    /// <returns>True when she set off.</returns>
    private bool Answer(string call, PetNow pet, double now)
    {
        // no look at Visible: you clicked it, so you see enough of it
        var spots = _spots.Where(s => (s.Prop == call || s.Id == call) && s.Kind != "seat" && (Seat == null || s.Kind == Lead || s.Id == _put)).ToList();
        if (now > _callUntil || spots.Count == 0 || spots.Exists(s => s.Id == _at?.Id))
        {
            _call = null;
            return false;
        }
        if (!pet.CanCome || !Go(spots[rng.Next(spots.Count)])) return false;
        _call = null;
        return true;
    }

    private bool Go(HouseSpot spot)
    {
        if (!visit(Lasting(spot))) return false;   // leaves the old spot first: OnLeft
        _at = spot;
        _there = false;
        return true;
    }

    /// <summary>In bed the time is kept here, so a nap can turn into a night; a seat ends when the house takes it away.</summary>
    private HouseSpot Lasting(HouseSpot s) =>
        s.Kind is "bed" or "seat" ? s with { Seconds = double.PositiveInfinity }
        : Beside.Contains(s.Kind) && s.Seconds + s.ThenSeconds < Word ? s with { Then = s.Then ?? "Sit", ThenSeconds = Word - s.Seconds }
        : s;
}
