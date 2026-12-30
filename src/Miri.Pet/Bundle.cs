namespace Miri.Pet;

/// <summary>
/// Small 8x7 knotted cloth parcel (furoshiki) composited onto Miri's right-facing sprite frames while she holds files.
/// Left-facing frames mirror the composited right-facing frame.
/// </summary>
public static class Bundle
{
    private static readonly string[] Rows =
    {
        ".oo..oo.",
        ".oaooao.",
        "..oaao..",
        ".oaaaao.",
        "oawaaado",
        "oaaaaddo",
        ".oooooo.",
    };

    private static uint ColorOf(char c) => c switch
    {
        'o' => 0xFF5A5E6B, // outline (PixelArt 'o')
        'a' => 0xFFF0A04B, // cloth, warm marigold
        'd' => 0xFFC9702E, // cloth fold / shade
        'w' => 0xFFF4F4F2, // dot (PixelArt 'w' fur)
        _ => 0x00000000,   // '.' transparent
    };

    public static int Width => Rows[0].Length;
    public static int Height => Rows.Length;
    public static uint[] Stamp { get; } = BuildStamp();

    private static uint[] BuildStamp()
    {
        int w = Width, h = Height;
        var pixels = new uint[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                pixels[y * w + x] = ColorOf(Rows[y][x]);
        return pixels;
    }

    private static (int X, int Y)?[] All(int x, int y) => new (int X, int Y)?[] { (x, y) };

    private static readonly (int X, int Y)?[] Sit = All(0, 25);

    private static readonly Dictionary<PetAnimation, (int X, int Y)?[]> Anchors = new()
    {
        [PetAnimation.Sit] = Sit,
        [PetAnimation.Walk] = new (int X, int Y)?[] { (4, 10), (4, 10), (4, 9), (4, 9), (4, 10), (4, 10), (4, 9), (4, 9) },
        [PetAnimation.Sleep] = All(22, 15),
        [PetAnimation.Think] = Sit,
        [PetAnimation.Talk] = Sit,
        [PetAnimation.Happy] = Sit,
        [PetAnimation.Confused] = Sit,
        [PetAnimation.Point] = Sit,
        [PetAnimation.Crouch] = new (int X, int Y)?[] { (4, 11), (4, 12), (4, 13) },
        [PetAnimation.Jump] = All(5, 8),
        [PetAnimation.Fall] = All(6, 6),
        [PetAnimation.ReachUp] = Sit,
        [PetAnimation.ReachDown] = Sit,
        [PetAnimation.Purr] = All(9, 24),
        [PetAnimation.Eat] = Sit,
        [PetAnimation.Smug] = Sit,
        [PetAnimation.Sad] = Sit,
        [PetAnimation.Hug] = Sit,
        [PetAnimation.Nudge] = Sit,
        [PetAnimation.Tug] = Sit,
        [PetAnimation.PullDot] = Sit,
        [PetAnimation.Climb] = new (int X, int Y)?[] { null, null, null, null, null, null, null, (0, 25) },
        [PetAnimation.Pinch] = Sit,
        [PetAnimation.Sulk] = Sit,
        [PetAnimation.LookAway] = Sit,
    };

    /// <summary>Stamp top-left (X, Y) in the right-facing 32x32 frame, or null when hidden.</summary>
    public static (int X, int Y)? Anchor(PetAnimation anim, int frameIndex)
    {
        if (frameIndex < 0 || !Anchors.TryGetValue(anim, out var row) || row.Length == 0)
            return null;
        return row[Math.Min(frameIndex, row.Length - 1)];
    }

    /// <summary>Returns a new BGRA pixel array with opaque stamp pixels drawn at (x, y), clipped to the frame.</summary>
    public static uint[] Composite(uint[] pixels, int width, int height, int x, int y)
    {
        var result = (uint[])pixels.Clone();
        StampOver(result, width, height, Stamp, Width, Height, x, y);
        return result;
    }

    internal static void StampOver(uint[] dst, int width, int height, uint[] stamp, int sw, int sh, int x, int y)
    {
        for (int sy = 0; sy < sh; sy++)
        {
            int dy = y + sy;
            if (dy < 0 || dy >= height) continue;
            for (int sx = 0; sx < sw; sx++)
            {
                int dx = x + sx;
                if (dx < 0 || dx >= width) continue;
                uint s = stamp[sy * sw + sx];
                if ((s >> 24) != 0) dst[dy * width + dx] = s;
            }
        }
    }
}
