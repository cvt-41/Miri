using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace Miri.Core;

/// <summary>
/// A place in the house Miri can use, in physical screen pixels.
/// X = left of her sprite. Anim/Then = PetAnimation names; unknown name -> Sit.
/// </summary>
public sealed record HouseSpot(string Id, string Prop, string Kind, double X, double Feet, double? Clip,
    string Anim, string? Then, double Seconds, double ThenSeconds, bool Visible, bool Chase);

public sealed record HouseMessage(string Type, List<HouseSpot>? Spots = null, string? Id = null, string? Text = null, HouseScene? Scene = null,
    HouseArrange? Arrange = null);

/// <param name="Colors">Normal colour → other colour, as #RRGGBB; null = the normal ones.</param>
/// <param name="Order">Kinds on the floor from left to right; "rug" goes under the next one.</param>
/// <param name="Theme">"tet", or null for the everyday room.</param>
public sealed record HouseLook(Dictionary<string, string>? Colors, List<string> Order, string? Theme = null);

/// <param name="Do">
/// Asked about first, with a preview: "tidy", "look", "surprise", "move" and "undo". Done at once, and nothing moves:
/// "water", "lamp-on", "lamp-off", "fruit", "tilt" and "straighten".
/// </param>
public sealed record HouseArrange(string Do, string? Kind = null, string? Way = null, HouseLook? Look = null);

/// <summary>
/// What Miri.Home (pipe server) and Miri.App (client) say to each other: one JSON object per line.
/// See docs/house/PLAN.md, section 3.
/// </summary>
public static class HouseProtocol
{
    /// <summary>Home → Miri: the full list, on connect and whenever something moves or gets covered.</summary>
    public const string Spots = "spots";
    /// <summary>Home → Miri: the user clicked prop Id, come now.</summary>
    public const string Call = "call";
    /// <summary>Miri → Home: she arrived at spot Id.</summary>
    public const string Use = "use";
    /// <summary>Miri → Home: she left spot Id.</summary>
    public const string Leave = "leave";
    /// <summary>Miri → Home: the tray item was unticked.</summary>
    public const string Quit = "quit";
    /// <summary>Miri → Home: Id = "tet" or "normal", on connect and on change.</summary>
    public const string Theme = "theme";
    /// <summary>Home → Miri: the user did something with Id (a kind, "room", "paper", "view" or "click"); Text = how it is now.</summary>
    public const string Try = "try";
    /// <summary>Miri → Home: Scene to show; none = everything as usual.</summary>
    public const string Progress = "progress";

    /// <summary>Miri → Home: prop Id (a window) stands open for a few seconds.</summary>
    public const string Opening = "open";

    /// <summary>Miri → Home: Arrange, please. The preview comes back with the same Id.</summary>
    public const string Arrange = "arrange";
    /// <summary>
    /// Home → Miri: Text = "ok", "same" (nothing would change), "locked" or "none" (no such piece, nothing to put back).
    /// With "ok", the new places are shown and Spots are the pieces that would move, where they are now (X = left, Feet = bottom).
    /// </summary>
    public const string Preview = "preview";
    /// <summary>Miri → Home: yes. Id = this piece now; none = all the rest, and that was it.</summary>
    public const string Apply = "apply";
    /// <summary>Miri → Home: no. Home → Miri: the question with this Id is off, something else was moved.</summary>
    public const string Cancel = "cancel";

    public static string PipeName => "Miri.House" + MiriSettings.DevSuffix;

    /// <summary>One line, without the line break.</summary>
    public static string Write(HouseMessage message) => JsonSerializer.Serialize(message);

    /// <summary>False for a line to skip: not JSON, no type, or a type this version doesn't know.</summary>
    public static bool TryRead(string? line, [NotNullWhen(true)] out HouseMessage? message)
    {
        message = null;
        if (string.IsNullOrWhiteSpace(line)) return false;
        try { message = JsonSerializer.Deserialize<HouseMessage>(line); }
        catch (JsonException) { return false; }
        if (message?.Type is Spots or Call or Use or Leave or Quit or Theme or Try or Progress or Opening or Arrange or Preview or Apply or Cancel) return true;
        message = null;
        return false;
    }
}
