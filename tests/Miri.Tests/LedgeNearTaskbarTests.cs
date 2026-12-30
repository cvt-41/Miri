using Miri.Pet;

namespace Miri.Tests;

// Contract (Design.md, fix 3 "Note: 5 px float"):
//   LedgeRules.UsableLedgeY(double y, double workBottom) => y < workBottom - 8
//   A content ledge within 8 DIP of the work-area bottom is skipped, like title-bar floors.
public class LedgeNearTaskbarTests
{
    [Theory]
    [InlineData(926, 934, false)]    // exactly 8 above: skipped
    [InlineData(929, 934, false)]    // dev-qa's 5 px float
    [InlineData(934, 934, false)]
    [InlineData(940, 934, false)]
    [InlineData(925.5, 934, true)]
    [InlineData(920, 934, true)]
    [InlineData(400, 934, true)]     // a normal video edge
    public void LedgesHuggingTheTaskbarAreSkipped(double y, double workBottom, bool usable) =>
        Assert.Equal(usable, LedgeRules.UsableLedgeY(y, workBottom));
}
