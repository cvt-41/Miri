using Miri.Home;
using Xunit;

namespace Miri.Tests;

public class DesktopLayerTests
{
    [Fact]
    public void FurnitureUnderTheDesktopIsNoticed()
    {
        HashSet<IntPtr> above = [1, 2, 3];
        Assert.False(DesktopLayer.Buried(above, [2, 3]));
        Assert.True(DesktopLayer.Buried(above, [2, 9]));
        Assert.False(DesktopLayer.Buried(above, []));
    }
}
