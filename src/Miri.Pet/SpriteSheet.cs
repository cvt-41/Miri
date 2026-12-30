using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Miri.Pet;

public enum PetAnimation { Sit, Walk, Sleep, Think, Talk, Happy, Confused, Point, Crouch, Jump, Fall, ReachUp, ReachDown, Purr, Eat, Smug, Sad, Hug, Nudge, Tug, PullDot, Climb, Pinch, Sulk, LookAway }

/// <summary>One frame: a frozen 32x32 bitmap (with the grab halo) plus its raw BGRA pixels (for hit testing).</summary>
public sealed class SpriteFrame
{
    public SpriteFrame(uint[] pixels, int width, int height)
    {
        Pixels = pixels;
        Width = width;
        Height = height;
        var bmp = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, SpriteHalo.Add(pixels, width, height), width * 4);
        bmp.Freeze();
        Bitmap = bmp;
    }

    public uint[] Pixels { get; }
    public int Width { get; }
    public int Height { get; }
    public BitmapSource Bitmap { get; }

    public bool IsOpaque(int x, int y) =>
        x >= 0 && y >= 0 && x < Width && y < Height && (Pixels[y * Width + x] >> 24) != 0;

    public SpriteFrame Mirrored()
    {
        var p = new uint[Pixels.Length];
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
                p[y * Width + x] = Pixels[y * Width + (Width - 1 - x)];
        return new SpriteFrame(p, Width, Height);
    }
}

public sealed class SpriteAnimation
{
    private PetAnimation? _kind;
    private (Outfit Outfit, bool Holding)? _look;
    private IReadOnlyList<SpriteFrame>? _lookFrames;
    private IReadOnlyList<SpriteFrame>? _lookMirrored;

    public SpriteAnimation(string name, IReadOnlyList<SpriteFrame> frames, IReadOnlyList<int> durationsMs, PetAnimation? kind = null)
    {
        Name = name;
        Frames = frames;
        DurationsMs = durationsMs;
        MirroredFrames = frames.Select(f => f.Mirrored()).ToList();
        _kind = kind ?? (Enum.TryParse<PetAnimation>(name, ignoreCase: true, out var parsed) ? parsed : null);
    }

    internal void BindKind(PetAnimation kind) => _kind ??= kind;

    public string Name { get; }
    public IReadOnlyList<SpriteFrame> Frames { get; }
    /// <summary>Same frames flipped horizontally (walking left, pointing left).</summary>
    public IReadOnlyList<SpriteFrame> MirroredFrames { get; }
    public IReadOnlyList<int> DurationsMs { get; }
    public double Fps => 1000.0 * Frames.Count / Math.Max(1, DurationsMs.Sum());

    /// <summary>Frames for the requested look and direction; plain returns the original lists, other looks build lazily (latest look cached).</summary>
    public IReadOnlyList<SpriteFrame> FramesFor(Outfit outfit, bool holding, bool mirrored)
    {
        if (outfit == Outfit.None && !holding || _kind is not { } kind)
            return mirrored ? MirroredFrames : Frames;
        var key = (outfit, holding);
        if (_look != key)
        {
            _look = key;
            _lookFrames = null;
            _lookMirrored = null;
        }
        var right = _lookFrames ??= BuildLook(kind, outfit, holding);
        return mirrored ? (_lookMirrored ??= BuildMirrored(right)) : right;
    }

    private IReadOnlyList<SpriteFrame> BuildLook(PetAnimation kind, Outfit outfit, bool holding)
    {
        var list = new SpriteFrame[Frames.Count];
        for (int i = 0; i < Frames.Count; i++)
        {
            var f = Frames[i];
            uint[]? pixels = outfit != Outfit.None
                ? TetArt.Dress(f.Pixels, f.Width, f.Height, kind, i, outfit)
                : null;
            if (holding && Bundle.Anchor(kind, i) is { } p)
                pixels = Bundle.Composite(pixels ?? f.Pixels, f.Width, f.Height, p.X, p.Y);
            list[i] = pixels != null ? new SpriteFrame(pixels, f.Width, f.Height) : f;
        }
        return list;
    }

    private IReadOnlyList<SpriteFrame> BuildMirrored(IReadOnlyList<SpriteFrame> right)
    {
        var list = new SpriteFrame[Frames.Count];
        for (int i = 0; i < Frames.Count; i++)
            list[i] = ReferenceEquals(right[i], Frames[i]) ? MirroredFrames[i] : right[i].Mirrored();
        return list;
    }
}

public sealed class SpriteSheet
{
    public SpriteSheet(int frameWidth, int frameHeight, IReadOnlyDictionary<PetAnimation, SpriteAnimation> animations, string source)
    {
        FrameWidth = frameWidth;
        FrameHeight = frameHeight;
        Animations = animations;
        Source = source;
        foreach (var (kind, anim) in animations)
            anim.BindKind(kind);
    }

    public int FrameWidth { get; }
    public int FrameHeight { get; }
    public IReadOnlyDictionary<PetAnimation, SpriteAnimation> Animations { get; }
    /// <summary>"procedural" or the path of the png that was loaded.</summary>
    public string Source { get; }

    public SpriteAnimation this[PetAnimation a] => Animations[a];
}
