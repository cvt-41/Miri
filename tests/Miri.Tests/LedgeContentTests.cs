using Miri.Pet;

namespace Miri.Tests;

// Contract for Cycle 2 test-phase fix 3 (tab-switch ledge, Design.md):
//   LedgeRules.NextContentMisses(bool? sameDocument, int previousMisses)
//     false = another page at the probe point -> +1; true = same page -> 0; null = not checked / not checkable -> unchanged
//   LedgeRules.ContentGone(int contentMisses) => contentMisses >= 2
public class LedgeContentTests
{
    [Theory]
    [InlineData(false, 0, 1)]
    [InlineData(false, 1, 2)]
    [InlineData(true, 1, 0)]
    [InlineData(true, 0, 0)]
    [InlineData(null, 1, 1)]
    [InlineData(null, 0, 0)]
    public void MissCountFollowsTheCheck(bool? same, int prev, int next) =>
        Assert.Equal(next, LedgeRules.NextContentMisses(same, prev));

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(5, true)]
    public void GoneAfterTwoMisses(int misses, bool gone) =>
        Assert.Equal(gone, LedgeRules.ContentGone(misses));

    private static bool GoneAfter(params bool?[] checks)
    {
        int m = 0;
        foreach (var c in checks)
        {
            m = LedgeRules.NextContentMisses(c, m);
            if (LedgeRules.ContentGone(m)) return true;
        }
        return false;
    }

    [Fact]
    public void APageBlipDoesNotDropHer() => Assert.False(GoneAfter(false, true, false));

    [Fact]
    public void ACheckLessPollDoesNotResetTheCount() => Assert.True(GoneAfter(false, null, false));

    [Fact]
    public void OneMissAloneIsNotEnough() => Assert.False(GoneAfter(false));

    [Fact]
    public void NoBrowserDocumentNeverDropsHer() => Assert.False(GoneAfter(null, null, null, null, null));
}
