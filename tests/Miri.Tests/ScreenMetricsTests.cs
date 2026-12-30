using Miri.Pet;

namespace Miri.Tests;

// Contract (Design.md, Cycle 2 task 1):
//   ScreenMetrics.ToWindowPx(double xDip, double feetYDip, double scale, int sizePx) -> (int X, int Y)
//   X = round(xDip * scale), Y = round(feetYDip * scale) - sizePx. Pure: must not read or change ScreenMetrics.Scale.
public class ScreenMetricsTests
{
    [Theory]
    [InlineData(100.0, 500.0, 1.0, 96, 100, 404)]
    [InlineData(100.3, 500.4, 1.0, 96, 100, 404)]
    [InlineData(100.0, 500.0, 1.25, 120, 125, 505)]
    [InlineData(10.1, 20.0, 1.25, 120, 13, -95)]      // 12.625 -> 13
    [InlineData(100.0, 500.0, 1.5, 144, 150, 606)]
    public void RoundsToWholePhysicalPixels(double x, double feet, double scale, int size, int ex, int ey)
    {
        var (px, py) = ScreenMetrics.ToWindowPx(x, feet, scale, size);
        Assert.Equal(ex, px);
        Assert.Equal(ey, py);
    }

    [Theory]
    [InlineData(1.25, 1041)]
    [InlineData(1.5, 1037)]
    [InlineData(1.75, 1013)]
    public void FeetLandExactlyOnTheFloorEdge(double scale, int floorEdgePx)
    {
        const int size = 96;
        double feetDip = floorEdgePx / scale;          // a floor edge that came from physical pixels
        var (_, y) = ScreenMetrics.ToWindowPx(0, feetDip, scale, size);
        Assert.Equal(floorEdgePx, y + size);           // the sprite's bottom row sits on the edge
    }
}
