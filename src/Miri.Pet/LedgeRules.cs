namespace Miri.Pet;

/// <summary>When to let go of a content ledge she is no longer using, so its background poll stops.</summary>
public static class LedgeRules
{
    private const double GraceSeconds = 2;      // time to get onto it after it was set
    private const double OffLedgeSeconds = 1.5;
    private const int StaleNullPolls = 4;       // ~1 s of polling

    /// <summary>Keep the last edge while its window is still on screen: a fullscreen switch hides the element for a moment.</summary>
    public static bool KeepStaleRect(bool windowAlive, int consecutiveNullPolls) =>
        windowAlive && consecutiveNullPolls <= StaleNullPolls;

    /// <summary>sameDocument: null = not checked or not checkable, true = same page, false = another page at the point.</summary>
    public static int NextContentMisses(bool? sameDocument, int previousMisses) =>
        sameDocument switch { false => previousMisses + 1, true => 0, null => previousMisses };

    /// <summary>Another page twice in a row: a single blip doesn't drop her.</summary>
    public static bool ContentGone(int contentMisses) => contentMisses >= 2;

    /// <summary>A content ledge hugging the taskbar (a popup sitting on it) would leave her floating just above it.</summary>
    public static bool UsableLedgeY(double y, double workBottom) => y < workBottom - 8;

    public static bool ShouldRelease(bool hasLedge, PetState state, long floorKey, long ledgeKey,
                                     double secondsSinceSet, double secondsOffLedge) =>
        hasLedge && secondsSinceSet >= GraceSeconds &&
        state is PetState.Sitting or PetState.Walking or PetState.WalkingTo or PetState.Sleeping &&
        floorKey != ledgeKey && secondsOffLedge >= OffLedgeSeconds;
}
