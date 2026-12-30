using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Miri.Home;

/// <summary>Paints the room wallpaper at 1x (port of room() in docs/house/draw_house.py) and saves it at screen size.</summary>
internal static class RoomArt
{
    public static readonly string[] Walls = ["cream", "pink", "mint", "lavender", "night"];
    public static readonly string[] Floors = ["oak", "birch", "tile", "rose"];

    private static readonly string[] Paw = ["x.x.x", ".....", ".xxx.", "xxxxx", ".x.x."];
    private static readonly string[] Mai = [".yy..", "yyyyy", ".ymyy", "yyyyy", ".y.y."];

    private readonly record struct WallPalette(uint A, uint B, uint Dot, uint Wains, uint Wd, uint Ol);
    private readonly record struct FloorPalette(uint F1, uint F2, uint F3);

    public static uint[] Paint(int w, int h, int floorY, string wall, string floor)
    {
        if (w <= 0 || h <= 0) return [];
        if (string.Equals(wall, "tet-day", StringComparison.OrdinalIgnoreCase)) return PaintTet(w, h, floorY, night: false);
        if (string.Equals(wall, "tet-night", StringComparison.OrdinalIgnoreCase)) return PaintTet(w, h, floorY, night: true);

        bool night = string.Equals(wall, "night", StringComparison.OrdinalIgnoreCase);
        var wp = GetWall(wall);
        var fp = GetFloor(floor, night);

        var px = new uint[w * h];
        int top = floorY - 34;

        for (int x = 0; x < w; x += 20)
        {
            Rect(px, w, h, x, 0, 10, h, wp.A);
            Rect(px, w, h, x + 10, 0, 10, h, wp.B);
        }

        for (int j = 0, y = 10; y < top - 30; j++, y += 40)
            for (int x = 12 + (j % 2) * 20; x < w; x += 40)
                StampPaw(px, w, h, x, y, wp.Dot);

        Rect(px, w, h, 0, top - 44, w, 44, wp.Wains);
        Rect(px, w, h, 0, top - 46, w, 2, wp.Ol);
        Rect(px, w, h, 0, top - 42, w, 1, wp.Wd);
        for (int x = 8; x < w; x += 40)
        {
            Rect(px, w, h, x, top - 36, 28, 26, wp.Wd);
            Rect(px, w, h, x + 1, top - 35, 27, 25, wp.Wains);
        }
        Rect(px, w, h, 0, top - 6, w, 6, wp.Wd);
        Rect(px, w, h, 0, top - 1, w, 1, wp.Ol);

        for (int j = 0, y = top; y < h; j++, y += 9)
        {
            Rect(px, w, h, 0, y, w, 9, j % 2 == 0 ? fp.F1 : fp.F2);
            Rect(px, w, h, 0, y + 8, w, 1, fp.F3);
            for (int x = (j * 37) % 70; x < w; x += 70)
                Rect(px, w, h, x, y, 1, 8, fp.F3);
        }

        return px;
    }

    // Matches room() in docs/house/tet/draw_tet.py.
    private static uint[] PaintTet(int w, int h, int floorY, bool night)
    {
        const uint red = 0xFFD7263Du, red2 = 0xFFA31621u, red3 = 0xFF6E0F1Au, go2 = 0xFFF2B632u;

        var px = new uint[w * h];
        int top = floorY - 34;

        uint a = night ? 0xFF4A1A2Cu : 0xFFFFF4DCu;
        uint b = night ? 0xFF431727u : 0xFFFCECCBu;
        uint dot = night ? 0xFF6B2A38u : 0xFFF6D79Au;
        for (int x = 0; x < w; x += 20)
        {
            Rect(px, w, h, x, 0, 10, h, a);
            Rect(px, w, h, x + 10, 0, 10, h, b);
        }

        for (int j = 0, y = 10; y < top - 30; j++, y += 40)
            for (int x = 12 + (j % 2) * 20; x < w; x += 40)
                StampMai(px, w, h, x, y, dot, a);

        uint r1 = night ? 0xFF7A1626u : 0xFFFFFAECu;
        uint r2 = night ? 0xFF651020u : 0xFFFFFAECu;
        uint r3 = night ? 0xFF3E0A14u : 0xFFE3B565u;
        uint g = night ? 0xFFB98A2Au : go2;
        uint rail = night ? r1 : red;
        uint baseCol = night ? r2 : red2;
        uint railTop = night ? r3 : red2;
        uint baseBot = night ? r3 : red3;

        Rect(px, w, h, 0, top - 44, w, 44, r1);
        Rect(px, w, h, 0, top - 47, w, 4, rail);
        Rect(px, w, h, 0, top - 47, w, 1, railTop);
        Rect(px, w, h, 0, top - 43, w, 1, g);
        for (int x = 8; x < w; x += 40)
        {
            Rect(px, w, h, x, top - 36, 28, 26, r3);
            Rect(px, w, h, x + 1, top - 35, 27, 25, r2);
            Rect(px, w, h, x + 1, top - 35, 26, 1, g);
            Rect(px, w, h, x + 1, top - 35, 1, 24, g);
        }
        Rect(px, w, h, 0, top - 6, w, 6, baseCol);
        Rect(px, w, h, 0, top - 6, w, 1, g);
        Rect(px, w, h, 0, top - 1, w, 1, baseBot);

        uint f1 = night ? 0xFF5C3A33u : 0xFFC98F5Au;
        uint f2 = night ? 0xFF523229u : 0xFFBD8350u;
        uint f3 = night ? 0xFF3A211Cu : 0xFF94613Du;
        for (int j = 0, y = top; y < h; j++, y += 9)
        {
            Rect(px, w, h, 0, y, w, 9, j % 2 == 0 ? f1 : f2);
            Rect(px, w, h, 0, y + 8, w, 1, f3);
            for (int x = (j * 37) % 70; x < w; x += 70)
                Rect(px, w, h, x, y, 1, 8, f3);
        }

        return px;
    }

    public static void Save(string path, int pxW, int pxH, int floorPx, int scale, string wall, string floor, Dictionary<uint, uint>? colors = null)
    {
        if (pxW <= 0 || pxH <= 0) throw new ArgumentOutOfRangeException(nameof(pxW), "Image size must be positive.");
        scale = Math.Max(1, scale);

        int artW = (pxW + scale - 1) / scale;
        int artH = (pxH + scale - 1) / scale;
        int floorY = (int)Math.Round(floorPx / (double)scale, MidpointRounding.AwayFromZero);
        var art = Tint.Apply(Paint(artW, artH, floorY, wall, floor), colors);

        var scaled = new uint[pxW * pxH];
        for (int y = 0; y < pxH; y++)
        {
            int srcRow = y / scale * artW;
            int dstRow = y * pxW;
            for (int x = 0; x < pxW; x++)
                scaled[dstRow + x] = art[srcRow + x / scale];
        }

        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var bmp = BitmapSource.Create(pxW, pxH, 96, 96, PixelFormats.Bgra32, null, scaled, pxW * 4);
        bmp.Freeze();

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(path);
        encoder.Save(fs);
    }

    private static WallPalette GetWall(string? wall) => (wall ?? "").ToLowerInvariant() switch
    {
        "night" => new(0xFF5B5480, 0xFF544D78, 0xFF6A6292, 0xFF7A71A3, 0xFF655D8C, 0xFF3E3960),
        "pink" => DeriveWall(0xFFF9D5DC),
        "mint" => DeriveWall(0xFFD5EBDD),
        "lavender" => DeriveWall(0xFFD8CBEE),
        _ => new(0xFFFBF1E4, 0xFFF6E7D5, 0xFFF0D6C6, 0xFFFFFAF2, 0xFFE3CDB8, 0xFFC9A88C),
    };

    private static WallPalette DeriveWall(uint baseCol) => new(
        A: baseCol,
        B: Scale(baseCol, 0.96),
        Dot: Scale(baseCol, 0.90),
        Wains: Mix(baseCol, 0xFFFFFFFFu, 0.65),
        Wd: Scale(baseCol, 0.87),
        Ol: Scale(baseCol, 0.74));

    private static FloorPalette GetFloor(string? floor, bool night)
    {
        switch ((floor ?? "").ToLowerInvariant())
        {
            case "birch": return DeriveFloor(0xFFEAD9BF, night);
            case "tile": return DeriveFloor(0xFFC9D6E3, night);
            case "rose": return DeriveFloor(0xFFC98F9E, night);
            default:
                return night
                    ? new(0xFF6B5270, 0xFF604967, 0xFF4B3853)
                    : new(0xFFD9A877, 0xFFCF9C6A, 0xFFB07C4E);
        }
    }

    private static FloorPalette DeriveFloor(uint baseCol, bool night)
    {
        uint f1 = baseCol;
        uint f2 = Scale(f1, 0.94);
        uint f3 = Scale(f1, 0.78);
        if (night)
        {
            const uint dusk = 0xFF28204Eu;
            f1 = Mix(f1, dusk, 0.56);
            f2 = Mix(f2, dusk, 0.56);
            f3 = Mix(f3, dusk, 0.56);
        }
        return new(f1, f2, f3);
    }

    private static uint Scale(uint argb, double factor)
    {
        int r = ClampByte(((argb >> 16) & 0xFF) * factor);
        int g = ClampByte(((argb >> 8) & 0xFF) * factor);
        int b = ClampByte((argb & 0xFF) * factor);
        return 0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | (uint)b;
    }

    private static uint Mix(uint c1, uint c2, double t)
    {
        double u = 1.0 - t;
        int r = ClampByte(((c1 >> 16) & 0xFF) * u + ((c2 >> 16) & 0xFF) * t);
        int g = ClampByte(((c1 >> 8) & 0xFF) * u + ((c2 >> 8) & 0xFF) * t);
        int b = ClampByte((c1 & 0xFF) * u + (c2 & 0xFF) * t);
        return 0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | (uint)b;
    }

    private static int ClampByte(double v) => Math.Clamp((int)Math.Round(v), 0, 255);

    private static void Rect(uint[] px, int w, int h, int x, int y, int rw, int rh, uint color)
    {
        if (rw <= 0 || rh <= 0) return;
        int x0 = Math.Max(0, x);
        int y0 = Math.Max(0, y);
        int x1 = Math.Min(w, x + rw);
        int y1 = Math.Min(h, y + rh);
        for (int py = y0; py < y1; py++)
        {
            int row = py * w;
            for (int pxX = x0; pxX < x1; pxX++)
                px[row + pxX] = color;
        }
    }

    private static void StampPaw(uint[] px, int w, int h, int x, int y, uint color)
    {
        for (int j = 0; j < Paw.Length; j++)
        {
            int py = y + j;
            if ((uint)py >= (uint)h) continue;
            string row = Paw[j];
            int offset = py * w;
            for (int i = 0; i < row.Length; i++)
            {
                if (row[i] != 'x') continue;
                int pxX = x + i;
                if ((uint)pxX < (uint)w) px[offset + pxX] = color;
            }
        }
    }

    private static void StampMai(uint[] px, int w, int h, int x, int y, uint petal, uint mid)
    {
        for (int j = 0; j < Mai.Length; j++)
        {
            int py = y + j;
            if ((uint)py >= (uint)h) continue;
            string row = Mai[j];
            int offset = py * w;
            for (int i = 0; i < row.Length; i++)
            {
                char ch = row[i];
                if (ch == '.') continue;
                int pxX = x + i;
                if ((uint)pxX < (uint)w) px[offset + pxX] = ch == 'y' ? petal : mid;
            }
        }
    }
}
