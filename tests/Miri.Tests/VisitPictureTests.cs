using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Miri.Core;
using Miri.Pet;

namespace Miri.Tests;

/// <summary>Sends her to every spot of section 2 and compares where she ends up with docs/house/3-interactions.png.</summary>
public class VisitPictureTests
{
    private const int K = 3, CellW = 156, CellH = 152, RoomW = 152, Floor = 114, Border = 6;
    private const double Scale = 1.25, S = 32 * K / Scale;

    // drawing cell, sprite, sprite height above the floor, frame in the drawing, spot (x, feet, clip), pose
    [Theory]
    [InlineData(0, "bed", 0, 2, 6, 13, 9, "Sleep")]
    [InlineData(1, "box", 0, 0, 7, 24, 8, "Sit")]
    [InlineData(3, "scratcher", 0, 2, -17, 48, -1, "ReachUp")]
    [InlineData(4, "tree", 0, 0, 5, 40, -1, "Sit")]
    [InlineData(5, "shelf", 44, 0, 12, 0, -1, "Sit")]
    [InlineData(6, "window_day", 6, 0, 22, 63, -1, "Sit")]
    [InlineData(7, "tv_on", 0, 0, 44, 44, -1, "Think")]
    [InlineData(8, "tank", 0, 2, -26, 46, -1, "Point")]
    [InlineData(9, "lamp_on", 0, 2, -5, 70, -1, "ReachUp")]
    [InlineData(10, "plant_3", 0, 1, -16, 48, -1, "Nudge")]
    [InlineData(12, "rug", 0, 2, 40, 5, -1, "Purr")]
    [InlineData(13, "bookcase", 0, 0, 12, 0, -1, "Smug")]
    public void LooksLikeTheDrawing(int cell, string sprite, int up, int frame, int dx, int dFeet, int dClip, string pose)
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Miri.sln"))) root = Path.GetDirectoryName(root)!;
        var prop = Load(Path.Combine(root, "docs", "house", "sprites", sprite + ".png"));
        var drawing = Load(Path.Combine(root, "docs", "house", "3-interactions.png"));

        int px = Math.Max(0, (RoomW - prop.W) / 2 + (dx < 0 ? 10 : 0)), py = Floor - up - prop.H;
        int feet = py + dFeet;
        int? clip = dClip < 0 ? null : py + dClip;
        var spot = new HouseSpot("s", "s", sprite, (px + dx) * K, feet * K, clip * K, pose, null, 5, 0, true, false);

        var work = new Rect(0, 0, RoomW * K / Scale, Floor * K / Scale);
        var b = new PetBehaviour { Size = S, X = 0, FeetY = work.Bottom };
        var ground = new[] { new Floor(IntPtr.Zero, work.Bottom, 0, work.Right) };
        bool there = false;
        b.Arrived += _ => there = true;
        var anim = PetAnimation.Sit;
        void Tick() => anim = b.Tick(1 / 32.0, ground, work, 5000, new Point(-999, -999)).Anim;
        for (int i = 0; i < 32; i++) Tick();
        Assert.True(b.Visit(Visit.From(spot, work, S, Scale), work));
        for (int i = 0; i < 640 && !there; i++) Tick();
        for (int i = 0; i < 8; i++) Tick();
        Assert.Equal(pose, anim.ToString());

        // the same rounding as PetWindow and PetView
        var (left, top) = ScreenMetrics.ToWindowPx(b.X, b.FeetY, Scale, 32 * K);
        int rows = (int)Math.Round(PetController.ClipHeight(b.ClipY, b.FeetY, Scale, 32 * K) * Scale / K);
        Assert.Equal(clip == null ? 32 : 32 - (dFeet - dClip), rows);

        var cat = Sheet[anim].Frames[frame];
        int seen = 0, wrong = 0;
        for (int y = 0; y < rows; y++)
            for (int x = 0; x < 32; x++)
            {
                if (!cat.IsOpaque(x, y)) continue;
                int X = cell % 4 * CellW * K + Border + left + x * K + 1, Y = cell / 4 * CellH * K + Border + top + y * K + 1;
                seen++;
                if ((drawing.Px[Y * drawing.W + X] & 0xFFFFFF) != (cat.Pixels[y * 32 + x] & 0xFFFFFF)) wrong++;
            }
        Assert.True(seen > 150 && wrong == 0, $"{sprite}: {wrong} of {seen} pixels differ from the drawing");
    }

    private static readonly SpriteSheet Sheet = SpriteFactory.Generate();

    private static (uint[] Px, int W, int H) Load(string path)
    {
        var b = new FormatConvertedBitmap(BitmapFrame.Create(new Uri(path), BitmapCreateOptions.None, BitmapCacheOption.OnLoad), PixelFormats.Bgra32, null, 0);
        var px = new uint[b.PixelWidth * b.PixelHeight];
        b.CopyPixels(px, b.PixelWidth * 4, 0);
        return (px, b.PixelWidth, b.PixelHeight);
    }
}
