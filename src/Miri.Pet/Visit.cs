using System.Windows;
using Miri.Core;

namespace Miri.Pet;

/// <summary>
/// A piece of furniture she is using, in DIPs. X = left of her sprite, ClipY = the front rim she sits behind
/// (everything of her below it is hidden).
/// </summary>
public sealed record Visit(string Id, double X, double FeetY, double? ClipY, PetAnimation Anim, PetAnimation? Then,
    double Seconds, double ThenSeconds)
{
    /// <summary>From the house's physical pixels, kept on the screen: the spot comes from another process.</summary>
    public static Visit From(HouseSpot s, Rect work, double size, double scale) => new(
        s.Id,
        Math.Clamp(s.X / scale, work.Left, Math.Max(work.Left, work.Right - size)),
        Math.Clamp(s.Feet / scale, Math.Min(work.Top + size, work.Bottom), work.Bottom),
        s.Clip / scale,
        Pose(s.Anim),
        s.Then == null ? null : Pose(s.Then),
        s.Seconds,
        s.ThenSeconds);

    private static PetAnimation Pose(string name) =>
        Enum.TryParse<PetAnimation>(name, out var a) && Enum.IsDefined(a) && !char.IsDigit(name.Trim()[0]) ? a : PetAnimation.Sit;
}
