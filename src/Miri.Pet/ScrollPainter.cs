using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Miri.Pet;

/// <summary>Renders and saves Tết calligraphy scrolls (1080×1440 at 96 dpi) using Charm Bold.</summary>
public static class ScrollPainter
{
    private const int CanvasWidth = 1080;
    private const int CanvasHeight = 1440;
    private const double Dpi = 96.0;
    private const double CenterX = CanvasWidth / 2.0;
    private const double SafeLeft = 96.0;
    private const double SafeRight = 984.0;
    private const double SideMargin = 40.0;
    private const double SafeTop = 96.0;
    private const double YearBottom = 1334.0;
    private const double MinFontSize = 8.0;

    private static readonly Rect PawRect = new(884, 1252, 72, 72);

    private static readonly SolidColorBrush PaperBrush = FreezeBrush(0xFF, 0xB0, 0x18, 0x20);
    private static readonly SolidColorBrush BorderBrush = FreezeBrush(0xFF, 0xE8, 0xB8, 0x4A);
    private static readonly SolidColorBrush PhraseBrush = FreezeBrush(0xFF, 0xFF, 0xD6, 0x5A);
    private static readonly SolidColorBrush[] FleckBrushes =
    [
        FreezeBrush(0x20, 0xE8, 0xB8, 0x4A),
        FreezeBrush(0x30, 0xE8, 0xB8, 0x4A),
        FreezeBrush(0x42, 0xE8, 0xB8, 0x4A),
    ];

    private static readonly Pen OuterBorderPen = FreezePen(BorderBrush, 4.0);
    private static readonly Pen InnerBorderPen = FreezePen(BorderBrush, 2.0);
    private static readonly Pen PawSealPen = FreezePen(BorderBrush, 2.5);

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    private static readonly Lazy<(Typeface Typeface, GlyphTypeface Glyph)> LoadedFont = new(LoadFont);

    internal static GlyphTypeface Font => LoadedFont.Value.Glyph;

    internal static Rect TextBounds(string phrase, string? forName, string yearLine)
        => ComputeLayout(phrase, forName, yearLine).UnionBounds;

    /// <summary>Paints the calligraphy scroll and returns a frozen 1080×1440 BitmapSource.</summary>
    public static BitmapSource Paint(string phrase, string? forName, string yearLine)
    {
        var layout = ComputeLayout(phrase, forName, yearLine);

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(PaperBrush, null, new Rect(0, 0, CanvasWidth, CanvasHeight));
            DrawFlecks(dc);

            dc.DrawRectangle(null, OuterBorderPen, new Rect(36, 36, 1008, 1368));
            dc.DrawRectangle(null, InnerBorderPen, new Rect(52, 52, 976, 1336));

            DrawPawStamp(dc);

            foreach (var item in layout.Items)
                dc.DrawText(item.Text, item.Origin);
        }

        var bitmap = new RenderTargetBitmap(CanvasWidth, CanvasHeight, Dpi, Dpi, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    /// <summary>Saves the scroll as a non-overwriting PNG in <paramref name="folder"/> and returns its full path.</summary>
    public static string Save(BitmapSource image, string folder, string phrase, DateTime now)
    {
        Directory.CreateDirectory(folder);
        var slug = MakeSlug(phrase);
        var baseName = $"Miri-{slug}-{now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}";

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));

        for (var n = 1; ; n++)
        {
            var fileName = n == 1 ? $"{baseName}.png" : $"{baseName}-{n}.png";
            var fullPath = Path.Combine(folder, fileName);
            FileStream fs;
            try { fs = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None); }
            catch (IOException) when (File.Exists(fullPath)) { continue; }   // name taken: try the next one
            try
            {
                using (fs) encoder.Save(fs);
                return fullPath;
            }
            catch
            {
                try { File.Delete(fullPath); } catch (Exception) { }   // our own half-written file
                throw;
            }
        }
    }

    private static (Typeface Typeface, GlyphTypeface Glyph) LoadFont()
    {
        var fontPath = Path.Combine(AppContext.BaseDirectory, "assets", "fonts", "Charm-Bold.ttf");
        if (!File.Exists(fontPath))
            throw new FileNotFoundException("Missing Charm-Bold.ttf font asset.");

        var fileUri = new Uri(fontPath, UriKind.Absolute);
        var directGlyph = new GlyphTypeface(fileUri);
        var familyName = directGlyph.FamilyNames.Values.FirstOrDefault() ?? "";

        var dir = Path.GetDirectoryName(fontPath)!;
        if (!dir.EndsWith(Path.DirectorySeparatorChar))
            dir += Path.DirectorySeparatorChar;

        // Trailing separator keeps WPF from stripping the fonts directory segment.
        var family = new FontFamily(new Uri(dir, UriKind.Absolute), "./#" + familyName);
        var typeface = new Typeface(family, directGlyph.Style, directGlyph.Weight, directGlyph.Stretch);

        if (!typeface.TryGetGlyphTypeface(out var resolved)
            || !resolved.FamilyNames.Values.Any(v => v.Contains("Charm", StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("Charm font failed to resolve.");
        }

        return (typeface, resolved);
    }

    private static void DrawFlecks(DrawingContext dc)
    {
        var rng = new Random(20270206);
        for (var i = 0; i < 140; i++)
        {
            var x = rng.Next(48, CanvasWidth - 48);
            var y = rng.Next(48, CanvasHeight - 48);
            var w = 2.0 + rng.NextDouble() * 4.0;
            var h = 2.0 + rng.NextDouble() * 3.5;
            var angle = rng.NextDouble() * 180.0;
            var brush = FleckBrushes[rng.Next(FleckBrushes.Length)];

            dc.PushTransform(new RotateTransform(angle, x + w / 2.0, y + h / 2.0));
            dc.DrawRectangle(brush, null, new Rect(x, y, w, h));
            dc.Pop();
        }
    }

    private static void DrawPawStamp(DrawingContext dc)
    {
        dc.DrawRoundedRectangle(null, PawSealPen, new Rect(PawRect.X + 2, PawRect.Y + 2, 68, 68), 10, 10);

        var cx = PawRect.X + PawRect.Width / 2.0;
        var cy = PawRect.Y + PawRect.Height / 2.0;

        dc.DrawEllipse(BorderBrush, null, new Point(cx, cy + 9), 13, 10);

        DrawTiltedToe(dc, cx - 16, cy - 5, 5.2, 7.0, -28);
        DrawTiltedToe(dc, cx - 6, cy - 14, 5.2, 7.4, -10);
        DrawTiltedToe(dc, cx + 6, cy - 14, 5.2, 7.4, 10);
        DrawTiltedToe(dc, cx + 16, cy - 5, 5.2, 7.0, 28);
    }

    private static void DrawTiltedToe(DrawingContext dc, double x, double y, double rx, double ry, double angle)
    {
        dc.PushTransform(new RotateTransform(angle, x, y));
        dc.DrawEllipse(BorderBrush, null, new Point(x, y), rx, ry);
        dc.Pop();
    }

    private static LayoutResult ComputeLayout(string phrase, string? forName, string yearLine)
    {
        var typeface = LoadedFont.Value.Typeface;
        var items = new List<LayoutItem>();
        var union = Rect.Empty;
        var yearTop = double.PositiveInfinity;

        if (!string.IsNullOrWhiteSpace(yearLine))
        {
            var maxYearW = 2.0 * (PawRect.Left - 24.0 - CenterX);
            const double maxYearH = 76.0;
            var yearText = yearLine.Trim();
            var yearSize = 36.0;
            MeasuredText yearMeasured;

            while (true)
            {
                yearMeasured = Measure(yearText, typeface, yearSize, BorderBrush);
                if ((yearMeasured.Width <= maxYearW && yearMeasured.Height <= maxYearH) || yearSize <= MinFontSize)
                    break;
                yearSize = Math.Max(MinFontSize, yearSize * 0.92);
            }

            var visualCenterOffset = !yearMeasured.InkBounds.IsEmpty
                ? yearMeasured.InkBounds.Left + yearMeasured.InkBounds.Width / 2.0
                : yearMeasured.Text.Width / 2.0;

            var drawX = CenterX - visualCenterOffset;
            var rightLimit = PawRect.Left - 24.0;
            if (drawX + yearMeasured.LocalRight > rightLimit)
                drawX = rightLimit - yearMeasured.LocalRight;
            if (drawX + yearMeasured.LocalLeft < SafeLeft)
                drawX = SafeLeft - yearMeasured.LocalLeft;

            var drawY = YearBottom - yearMeasured.LocalBottom;
            var origin = new Point(drawX, drawY);
            var bounds = yearMeasured.Offset(origin);

            items.Add(new LayoutItem(yearMeasured.Text, origin, bounds));
            union = Rect.Union(union, bounds);
            yearTop = bounds.Top;
        }

        var boxBottom = Math.Min(PawRect.Top, yearTop) - 28.0;
        var maxW = SafeRight - SafeLeft - 2 * SideMargin;
        var maxH = Math.Max(0.0, boxBottom - SafeTop);

        var lines = Lines(phrase);
        var hasFor = !string.IsNullOrWhiteSpace(forName);
        var forText = hasFor ? $"Tặng {forName!.Trim()}" : null;

        if (lines.Count > 0 || forText != null)
        {
            var phraseSize = 420.0;

            List<MeasuredText> phraseMeasured;
            MeasuredText? forMeasured;
            double lineGap;
            double forGap;
            double totalHeight;

            while (true)
            {
                phraseMeasured = new List<MeasuredText>(lines.Count);
                var maxLineW = 0.0;
                double stackH = 0.0;
                lineGap = phraseSize * 0.08;

                foreach (var line in lines)
                {
                    var m = Measure(line, typeface, phraseSize, PhraseBrush);
                    phraseMeasured.Add(m);
                    if (m.Width > maxLineW)
                        maxLineW = m.Width;
                    stackH += m.Height;
                }
                if (phraseMeasured.Count > 1)
                    stackH += lineGap * (phraseMeasured.Count - 1);

                forMeasured = null;
                forGap = 0.0;
                if (forText != null)
                {
                    var forSize = Math.Min(46.0, Math.Max(14.0, phraseSize * 0.46));
                    while (true)
                    {
                        forMeasured = Measure(forText, typeface, forSize, BorderBrush);
                        if (forMeasured.Width <= maxW || forSize <= MinFontSize)
                            break;
                        forSize = Math.Max(MinFontSize, forSize * 0.92);
                    }
                    if (forMeasured.Width > maxLineW)
                        maxLineW = forMeasured.Width;

                    forGap = phraseMeasured.Count > 0 ? Math.Clamp(phraseSize * 0.28, 28.0, 72.0) : 0.0;
                    stackH += forGap + forMeasured.Height;
                }

                totalHeight = stackH;
                if ((maxLineW <= maxW && totalHeight <= maxH) || phraseSize <= MinFontSize)
                    break;
                phraseSize = Math.Max(MinFontSize, phraseSize * 0.92);
            }

            var cursorY = SafeTop + Math.Max(0.0, (maxH - totalHeight) / 2.0);
            for (var i = 0; i < phraseMeasured.Count; i++)
            {
                var m = phraseMeasured[i];
                var origin = CenterItem(m, cursorY);
                var bounds = m.Offset(origin);
                items.Add(new LayoutItem(m.Text, origin, bounds));
                union = Rect.Union(union, bounds);
                cursorY += m.Height + (i < phraseMeasured.Count - 1 ? lineGap : 0.0);
            }

            if (forMeasured != null)
            {
                cursorY += forGap;
                var origin = CenterItem(forMeasured, cursorY);
                var bounds = forMeasured.Offset(origin);
                items.Add(new LayoutItem(forMeasured.Text, origin, bounds));
                union = Rect.Union(union, bounds);
            }
        }

        return new LayoutResult(items, union);
    }

    private static Point CenterItem(MeasuredText m, double topY)
    {
        var midX = (m.LocalLeft + m.LocalRight) / 2.0;
        return new Point(CenterX - midX, topY - m.LocalTop);
    }

    private static MeasuredText Measure(string text, Typeface typeface, double fontSize, Brush brush)
    {
        var ft = new FormattedText(
            text,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            typeface,
            fontSize,
            brush,
            1.0);

        // Calligraphic slant and tall Vietnamese marks can extend beyond layout width/height.
        var ink = ft.BuildGeometry(new Point(0, 0)).Bounds;
        var box = new Rect(0, 0, ft.Width, ft.Height);
        var combined = ink.IsEmpty ? box : Rect.Union(ink, box);

        return new MeasuredText(ft, ink, combined.Left, combined.Top, combined.Right, combined.Bottom);
    }

    internal static IReadOnlyList<string> Lines(string phrase)
    {
        var words = (phrase ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var lines = new List<string>();
        int start = 0;
        for (int i = 0; i < words.Length; i++)
        {
            if (i < words.Length - 1 && !EndsWithPunctuation(words[i])) continue;
            for (int j = start; j <= i;)
            {
                int take = i - j + 1 <= 3 ? i - j + 1 : 2;
                lines.Add(string.Join(" ", words, j, take));
                j += take;
            }
            start = i + 1;
        }
        return lines;
    }

    private static bool EndsWithPunctuation(string word)
        => word.Length > 0 && word[^1] is ',' or ';' or '.' or '!' or '?';

    private static string MakeSlug(string phrase)
    {
        var decomposed = (phrase ?? "").Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(Math.Min(decomposed.Length, 40));
        var needDash = false;

        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
                continue;

            var mapped = ch is 'đ' or 'Đ' ? 'd' : char.ToLowerInvariant(ch);
            if (mapped is (>= 'a' and <= 'z') or (>= '0' and <= '9'))
            {
                if (needDash && sb.Length > 0)
                    sb.Append('-');
                sb.Append(mapped);
                needDash = false;
            }
            else if (sb.Length > 0)
            {
                needDash = true;
            }
        }

        var slug = sb.ToString().Trim('-');
        if (slug.Length > 40)
            slug = slug[..40].TrimEnd('-');

        if (slug.Length == 0 || ReservedNames.Contains(slug))
            return "tet";
        return slug;
    }

    private static SolidColorBrush FreezeBrush(byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromArgb(a, r, g, b));
        brush.Freeze();
        return brush;
    }

    private static Pen FreezePen(Brush brush, double thickness)
    {
        var pen = new Pen(brush, thickness);
        pen.Freeze();
        return pen;
    }

    private sealed record MeasuredText(
        FormattedText Text,
        Rect InkBounds,
        double LocalLeft,
        double LocalTop,
        double LocalRight,
        double LocalBottom)
    {
        public double Width => LocalRight - LocalLeft;
        public double Height => LocalBottom - LocalTop;
        public Rect Offset(Point origin) => new(origin.X + LocalLeft, origin.Y + LocalTop, Width, Height);
    }

    private sealed record LayoutItem(FormattedText Text, Point Origin, Rect Bounds);

    private sealed record LayoutResult(List<LayoutItem> Items, Rect UnionBounds);
}
