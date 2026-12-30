namespace Miri.Core;

/// <summary>What Miri.App asks the house to show or listen to right now. Pictures are base64 PNGs in art pixels.</summary>
/// <param name="Needs">Kinds of furniture to put in the room if they're missing (twice = two of them).</param>
/// <param name="Switches">Kind whose lights are switched one by one.</param>
/// <param name="Papers">How many papers lie on the floor (shown as one).</param>
/// <param name="PaperBy">Kind they lie beside.</param>
public sealed record HouseScene(List<string>? Needs = null, HouseSeat? Seat = null, string? Switches = null,
    HouseDial? Dial = null, HouseTaps? Taps = null, HouseView? View = null, int Papers = 0, string? PaperBy = null);

/// <summary>A place where she stays until it's taken away again; X and Feet from the top left of the furniture.</summary>
public sealed record HouseSeat(string Kind, double X, double Feet, string Anim);

/// <summary>Each click shows the next picture; one that stays for Hold seconds is reported, counted from 1.</summary>
/// <param name="WithHer">Pictures to show instead while she uses that furniture.</param>
public sealed record HouseDial(string Kind, int X, int Y, int Start, double Hold, List<string> Pictures, Dictionary<int, string>? WithHer = null);

/// <summary>Clicks on these kinds chime; after Quiet seconds without one, the whole list is reported.</summary>
public sealed record HouseTaps(List<string> Kinds, double Quiet);

/// <summary>Whole pictures of that furniture: Enter once (backwards when it ends), then Stay in turn.</summary>
/// <param name="Shy">Hides when the mouse comes this near (screen pixels); 0 = stays.</param>
/// <param name="Which">Picks one, if there are several of that furniture.</param>
public sealed record HouseView(string Kind, List<string> Enter, List<string> Stay, double StaySeconds, int Shy = 0, int Which = 0);
