namespace Miri.Pet;

/// <summary>
/// An invisible 1-pixel rim for the rendered sprite. A layered window drops mouse presses on alpha-0 pixels before
/// WM_NCHITTEST, so without it the grab tolerance around thin parts (tail, ear tips) never applies.
/// </summary>
public static class SpriteHalo
{
    private const uint Halo = 0x01000000;   // alpha 1: unseen, but it receives the mouse

    /// <summary>A copy of the BGRA pixels in which every fully transparent pixel touching a drawn one (alpha &gt; 1,
    /// 8 neighbours) has alpha 1.</summary>
    public static uint[] Add(uint[] pixels, int width, int height)
    {
        var result = (uint[])pixels.Clone();
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                if (pixels[y * width + x] >> 24 == 0 && TouchesDrawn(pixels, width, height, x, y))
                    result[y * width + x] = Halo;
        return result;
    }

    private static bool TouchesDrawn(uint[] pixels, int width, int height, int x, int y)
    {
        for (int ny = Math.Max(0, y - 1); ny <= Math.Min(height - 1, y + 1); ny++)
            for (int nx = Math.Max(0, x - 1); nx <= Math.Min(width - 1, x + 1); nx++)
                if (pixels[ny * width + nx] >> 24 > 1) return true;
        return false;
    }
}
