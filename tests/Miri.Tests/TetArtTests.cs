using Miri.Pet;

namespace Miri.Tests;

// Contract (Design.md, Cycle 5), Miri.Pet:
//   public enum Outfit { None, TetMai, TetDao }
//   public static class TetArt            // reads the embedded assets/season/tet-art.json once, on first use
//     static IReadOnlyList<SpriteFrame> Prop(string name)      "Envelope" (1), "Carp" (2), "Firework" (4)
//     static IReadOnlyList<int> PropDurationsMs(string name)   empty for "Envelope"
//     static SpriteFrame Sticker(string name)                  "BanhChung", "MaiBranch", "DaoBranch", "Goat", "MiriEnvelope"
//     static uint[] Dress(uint[] pixels, int width, int height, PetAnimation anim, int frameIndex, Outfit outfit)  // new array: scarf, then hat
//   SpriteAnimation: IReadOnlyList<SpriteFrame> FramesFor(Outfit outfit, bool holding, bool mirrored)
//     (None, false) returns Frames / MirroredFrames themselves; other looks are built on first use; draw order frame, scarf, hat, bundle;
//     mirrored = the finished right-facing frame flipped; only the latest look (both directions) stays cached.
public class TetArtTests
{
    private static readonly SpriteSheet Sheet = SpriteFactory.Generate();
    private const uint Red = 0xFFD7263D;

    [Fact]
    public void PlainLookIsTheOriginalFrames()
    {
        foreach (var a in Sheet.Animations.Values)
        {
            Assert.Same(a.Frames, a.FramesFor(Outfit.None, false, false));
            Assert.Same(a.MirroredFrames, a.FramesFor(Outfit.None, false, true));
        }
    }

    [Theory]
    [InlineData(PetAnimation.Sit)]
    [InlineData(PetAnimation.Walk)]
    [InlineData(PetAnimation.Sleep)]
    [InlineData(PetAnimation.Talk)]
    [InlineData(PetAnimation.Happy)]
    [InlineData(PetAnimation.Purr)]
    public void MainPosesAreDressedInEveryFrame(PetAnimation anim)
    {
        foreach (var f in Sheet[anim].FramesFor(Outfit.TetMai, false, false))
            Assert.True(f.Pixels.Count(p => p == Red) >= 15, anim.ToString());
    }

    [Fact]
    public void EyesNeverCoveredAndEveryAnimationWorks()
    {
        foreach (var (kind, a) in Sheet.Animations)
        {
            var dressed = a.FramesFor(Outfit.TetDao, true, false);
            Assert.Equal(a.Frames.Count, dressed.Count);
            for (int i = 0; i < a.Frames.Count; i++)
                for (int p = 0; p < a.Frames[i].Pixels.Length; p++)
                    if (a.Frames[i].Pixels[p] is 0xFF7ED957 or 0xFF2F7A3B)
                        Assert.Equal(a.Frames[i].Pixels[p], dressed[i].Pixels[p]);
        }
    }

    [Fact]
    public void HatFollowsHerHeadThroughTheWholeMeal()
    {
        static int Top(SpriteFrame f) => Array.FindIndex(f.Pixels, p => p >> 24 != 0) / f.Width;
        var eat = Sheet[PetAnimation.Eat];
        var dressed = eat.FramesFor(Outfit.TetMai, false, false);
        for (int i = 0; i < eat.Frames.Count; i++)
            Assert.Equal((i, Top(eat.Frames[i]) - 1), (i, Top(dressed[i])));   // one row above her ears
    }

    [Fact]
    public void BundleStaysPutWhenSheStartsEating() =>
        Assert.All(Enumerable.Range(0, Sheet[PetAnimation.Eat].Frames.Count),
            i => Assert.Equal(Bundle.Anchor(PetAnimation.Sit, 0), Bundle.Anchor(PetAnimation.Eat, i)));

    [Fact]
    public void FlowerVariantsDiffer()
    {
        var mai = Sheet[PetAnimation.Sit].FramesFor(Outfit.TetMai, false, false)[0].Pixels;
        var dao = Sheet[PetAnimation.Sit].FramesFor(Outfit.TetDao, false, false)[0].Pixels;
        Assert.Contains(0xFFFFD84Au, mai);
        Assert.Contains(0xFFFFB8CBu, dao);
        Assert.DoesNotContain(0xFFFFB8CBu, mai);
    }

    [Fact]
    public void HoldingMatchesTheBundleAndMirrorsAfterwards()
    {
        var sit = Sheet[PetAnimation.Sit];
        var f = sit.Frames[0];
        var (x, y) = Bundle.Anchor(PetAnimation.Sit, 0)!.Value;
        Assert.Equal(Bundle.Composite(f.Pixels, 32, 32, x, y), sit.FramesFor(Outfit.None, true, false)[0].Pixels);
        var both = sit.FramesFor(Outfit.TetMai, true, false)[0];
        Assert.Equal(Bundle.Composite(TetArt.Dress(f.Pixels, 32, 32, PetAnimation.Sit, 0, Outfit.TetMai), 32, 32, x, y), both.Pixels);
        Assert.Equal(both.Mirrored().Pixels, sit.FramesFor(Outfit.TetMai, true, true)[0].Pixels);
    }

    [Fact]
    public void LookIsCachedAndDressLeavesTheInputAlone()
    {
        var sit = Sheet[PetAnimation.Sit];
        Assert.Same(sit.FramesFor(Outfit.TetMai, false, false), sit.FramesFor(Outfit.TetMai, false, false));
        var src = (uint[])sit.Frames[0].Pixels.Clone();
        TetArt.Dress(sit.Frames[0].Pixels, 32, 32, PetAnimation.Sit, 0, Outfit.TetMai);
        Assert.Equal(src, sit.Frames[0].Pixels);
    }

    [Fact]
    public void PropsAndStickers()
    {
        Assert.Single(TetArt.Prop("Envelope"));
        Assert.Equal(2, TetArt.Prop("Carp").Count);
        Assert.Equal(4, TetArt.Prop("Firework").Count);
        Assert.Equal(new[] { 80, 100, 160, 200 }, TetArt.PropDurationsMs("Firework"));
        foreach (var s in new[] { "BanhChung", "MaiBranch", "DaoBranch", "Goat", "MiriEnvelope" })
        {
            var f = TetArt.Sticker(s);
            Assert.Equal((32, 32), (f.Width, f.Height));
            Assert.Contains(f.Pixels, p => p >> 24 == 0xFF);
        }
    }
}
