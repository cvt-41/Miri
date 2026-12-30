using Miri.Pet;

namespace Miri.Tests;

// Contract (Design.md, Cycle 4 "Look: the bundle"):
//   public static class Bundle
//     public static int Width { get; }  public static int Height { get; }
//     public static uint[] Stamp { get; }                                   // BGRA, Width*Height, alpha 0 = see-through
//     public static (int X, int Y)? Anchor(PetAnimation anim, int frameIndex); // stamp top-left in the RIGHT-facing 32x32 frame; null = hidden
//     public static uint[] Composite(uint[] pixels, int width, int height, int x, int y); // new array; opaque stamp pixels drawn over, clipped
//   Left-facing frames: composite on the right-facing frame, then SpriteFrame.Mirrored().
public class BundleTests
{
    private static readonly SpriteSheet Sheet = SpriteFactory.Generate();

    [Fact]
    public void StampHasPixels()
    {
        Assert.InRange(Bundle.Width, 3, 12);
        Assert.InRange(Bundle.Height, 3, 12);
        Assert.Equal(Bundle.Width * Bundle.Height, Bundle.Stamp.Length);
        Assert.Contains(Bundle.Stamp, p => p >> 24 == 0xFF);
    }

    [Fact]
    public void EveryAnchorIsInsideItsFrame()
    {
        foreach (var anim in Enum.GetValues<PetAnimation>())
        {
            var a = Sheet[anim];
            for (int i = 0; i < a.Frames.Count; i++)
                if (Bundle.Anchor(anim, i) is { } p)
                {
                    var f = a.Frames[i];
                    Assert.True(p.X >= 0 && p.Y >= 0 && p.X + Bundle.Width <= f.Width && p.Y + Bundle.Height <= f.Height,
                        $"{anim}[{i}] anchor {p} is outside {f.Width}x{f.Height}");
                }
        }
    }

    [Theory]
    [InlineData(PetAnimation.Sit)]
    [InlineData(PetAnimation.Walk)]
    [InlineData(PetAnimation.Sleep)]
    public void ShownInEveryFrameOfTheMainPoses(PetAnimation anim)
    {
        for (int i = 0; i < Sheet[anim].Frames.Count; i++)
            Assert.NotNull(Bundle.Anchor(anim, i));
    }

    [Fact]
    public void CompositeDrawsOpaqueStampPixelsOnlyAndCopies()
    {
        int w = 32, h = 32;
        var src = Enumerable.Repeat(0x11223344u, w * h).ToArray();
        var before = (uint[])src.Clone();
        var outp = Bundle.Composite(src, w, h, 4, 5);
        Assert.Equal(before, src);   // input untouched
        Assert.NotSame(src, outp);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int sx = x - 4, sy = y - 5;
                bool inStamp = sx >= 0 && sy >= 0 && sx < Bundle.Width && sy < Bundle.Height;
                uint s = inStamp ? Bundle.Stamp[sy * Bundle.Width + sx] : 0;
                uint want = inStamp && s >> 24 != 0 ? s : 0x11223344u;
                Assert.Equal(want, outp[y * w + x]);
            }
    }

    [Fact]
    public void CompositeClipsAtTheEdge()
    {
        var src = new uint[32 * 32];
        var outp = Bundle.Composite(src, 32, 32, 30, 30);   // mostly outside: no exception
        Assert.Equal(32 * 32, outp.Length);
    }
}
