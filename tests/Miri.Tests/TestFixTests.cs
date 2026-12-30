using Miri.Pet;

namespace Miri.Tests;

// Contracts for the two Cycle 2 test-phase fixes (dev-architect's findings, 2026-12-05):
//   public static class SpriteHalo {
//     // BGRA pixels, alpha in the high byte. Returns a NEW array: every fully transparent pixel that touches an
//     // opaque pixel (8-neighbourhood, alpha > 1) gets alpha 1 (color 0x01000000); everything else is unchanged.
//     uint[] Add(uint[] pixels, int width, int height);
//   }
//   LedgeRules.KeepStaleRect(bool windowAlive, int consecutiveNullPolls)
//     // true while the ledge window still exists, is visible and not minimized, for up to 4 null polls (~1 s)
public class SpriteHaloTests
{
    private const uint Opaque = 0xFF336699, Clear = 0x00000000, Halo = 0x01000000;

    private static uint[] Grid(int w, int h, params (int x, int y)[] opaque)
    {
        var p = new uint[w * h];
        foreach (var (x, y) in opaque) p[y * w + x] = Opaque;
        return p;
    }

    [Fact]
    public void SinglePixelGetsAnEightNeighbourHalo()
    {
        var src = Grid(5, 5, (2, 2));
        var dst = SpriteHalo.Add(src, 5, 5);
        for (int y = 0; y < 5; y++)
        for (int x = 0; x < 5; x++)
        {
            uint want = (x, y) == (2, 2) ? Opaque
                      : Math.Abs(x - 2) <= 1 && Math.Abs(y - 2) <= 1 ? Halo
                      : Clear;
            Assert.Equal(want, dst[y * 5 + x]);
        }
    }

    [Fact]
    public void SourceIsNotModified()
    {
        var src = Grid(3, 3, (1, 1));
        SpriteHalo.Add(src, 3, 3);
        Assert.Equal(Clear, src[0]);
    }

    [Fact]
    public void EdgesDontWrapAround()
    {
        var src = Grid(4, 2, (3, 0));        // right edge, top row
        var dst = SpriteHalo.Add(src, 4, 2);
        Assert.Equal(Clear, dst[1 * 4 + 0]); // the next row's first pixel is not a neighbour
        Assert.Equal(Halo, dst[0 * 4 + 2]);
        Assert.Equal(Halo, dst[1 * 4 + 3]);
    }

    [Fact]
    public void HaloPixelsDontGrowMoreHalo()
    {
        var src = Grid(7, 1, (3, 0));
        var dst = SpriteHalo.Add(src, 7, 1);
        Assert.Equal(Clear, dst[1]);         // only 1 pixel wide
        Assert.Equal(Halo, dst[2]);
    }
}

public class LedgeStaleRectTests
{
    [Theory]
    [InlineData(true, 1, true)]
    [InlineData(true, 4, true)]
    [InlineData(true, 5, false)]
    [InlineData(false, 1, false)]    // closed or minimized: drop at once
    public void KeepsTheOldEdgeBrieflyWhileTheWindowIsAlive(bool alive, int nulls, bool keep) =>
        Assert.Equal(keep, LedgeRules.KeepStaleRect(alive, nulls));
}
