using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Rendering.Drawing;

namespace WalnutDesk.Rendering.Text;

public enum TextAlign { Left, Center, Right }

/// <summary>Measuring, wrapping and drawing text. Glyphs are rasterized once per font, size and quarter-pixel position and kept.</summary>
public static class TextRenderer
{
    private sealed record Glyph(Coverage? Cover);

    private static readonly ConditionalWeakTable<FontFile, ConcurrentDictionary<long, Glyph>> Caches = new();
    private static readonly byte[] Gamma = BuildGamma();

    private static byte[] BuildGamma()
    {
        var t = new byte[256];
        for (var i = 0; i < 256; i++) t[i] = (byte)Math.Clamp((int)Math.Round(255.0 * Math.Pow(i / 255.0, 0.82)), 0, 255);
        return t;
    }

    // ------------------------------------------------------------------------------------------------ measuring

    public static float Measure(Font font, float size, string text, float letterSpacing = 0f)
    {
        var w = 0f;
        foreach (var rune in Runes(text))
        {
            if (Skip(rune.Value)) continue;
            var f = font.For(MapSpace(rune.Value));
            w += f.Advance(f.GlyphIndex(MapSpace(rune.Value))) * size + letterSpacing;
        }
        return w;
    }

    public static float LineHeight(Font font, float size) => font.File.LineHeight * size;
    public static float Ascent(Font font, float size) => font.File.Ascent * size;
    public static float Descent(Font font, float size) => -font.File.Descent * size;

    /// <summary>The text cut to fit <paramref name="maxWidth"/>, ending in an ellipsis when it had to be shortened.</summary>
    public static string Fit(Font font, float size, string text, float maxWidth)
    {
        if (Measure(font, size, text) <= maxWidth) return text;
        const string ellipsis = "…";
        var budget = maxWidth - Measure(font, size, ellipsis);
        if (budget <= 0) return string.Empty;
        var sb = new StringBuilder();
        var w = 0f;
        foreach (var rune in Runes(text))
        {
            var s = rune.ToString();
            var cw = Measure(font, size, s);
            if (w + cw > budget) break;
            sb.Append(s);
            w += cw;
        }
        return sb.ToString().TrimEnd() + ellipsis;
    }

    /// <summary>
    /// Breaks text into lines no wider than <paramref name="maxWidth"/> at spaces. A word that is too wide for a line (a folder path, say) is broken after a slash, dot,
    /// hyphen or underscore where it can be, and between characters where it cannot. New lines in the text are kept.
    /// </summary>
    public static IReadOnlyList<string> Wrap(Font font, float size, string text, float maxWidth)
    {
        var lines = new List<string>();
        foreach (var paragraph in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            if (paragraph.Length == 0) { lines.Add(string.Empty); continue; }
            var line = new StringBuilder();
            var lineWidth = 0f;
            foreach (var word in SplitKeepingSpaces(paragraph))
            {
                var ww = Measure(font, size, word);
                if (lineWidth + ww <= maxWidth || line.Length == 0 && ww <= maxWidth)
                {
                    line.Append(word);
                    lineWidth += ww;
                    continue;
                }
                if (line.Length > 0 && ww <= maxWidth)
                {
                    lines.Add(line.ToString().TrimEnd());
                    line.Clear();
                    lineWidth = 0;
                    var trimmed = word.TrimStart();
                    line.Append(trimmed);
                    lineWidth = Measure(font, size, trimmed);
                    continue;
                }
                // a single word wider than the line: it starts a line of its own and is broken where it has a separator, and by characters where a piece is still too wide
                if (line.Length > 0) { lines.Add(line.ToString().TrimEnd()); line.Clear(); lineWidth = 0; }
                foreach (var piece in SplitAfterSeparators(word.TrimStart()))
                {
                    var pw = Measure(font, size, piece);
                    if (lineWidth + pw <= maxWidth) { line.Append(piece); lineWidth += pw; continue; }
                    if (pw <= maxWidth) { lines.Add(line.ToString()); line.Clear(); line.Append(piece); lineWidth = pw; continue; }
                    foreach (var rune in Runes(piece))
                    {
                        var s = rune.ToString();
                        var cw = Measure(font, size, s);
                        if (lineWidth + cw > maxWidth && line.Length > 0) { lines.Add(line.ToString()); line.Clear(); lineWidth = 0; }
                        line.Append(s);
                        lineWidth += cw;
                    }
                }
            }
            lines.Add(line.ToString().TrimEnd());
        }
        return lines;
    }

    /// <summary>Cuts a long word into pieces that each end just after a backslash, slash, dot, hyphen or underscore (the last piece may end without one).</summary>
    private static IEnumerable<string> SplitAfterSeparators(string word)
    {
        var start = 0;
        for (var i = 0; i < word.Length; i++)
        {
            if (word[i] is not ('\\' or '/' or '.' or '-' or '_') || i == word.Length - 1) continue;
            yield return word[start..(i + 1)];
            start = i + 1;
        }
        if (start < word.Length) yield return word[start..];
    }

    private static IEnumerable<string> SplitKeepingSpaces(string s)
    {
        var sb = new StringBuilder();
        var inSpace = false;
        foreach (var c in s)
        {
            var isSpace = c == ' ' || c == '\t';
            if (sb.Length > 0 && isSpace != inSpace && !isSpace) { yield return sb.ToString(); sb.Clear(); }
            sb.Append(c);
            inSpace = isSpace;
        }
        if (sb.Length > 0) yield return sb.ToString();
    }

    // ------------------------------------------------------------------------------------------------ drawing

    /// <summary>Draws one line of text with its left end (or centre, or right end) at <paramref name="x"/> and its baseline at <paramref name="baseline"/>.</summary>
    public static void Draw(Canvas canvas, string text, Font font, float size, float x, float baseline, Brush brush, TextAlign align = TextAlign.Left, float opacity = 1f, float letterSpacing = 0f)
    {
        if (string.IsNullOrEmpty(text) || size <= 0.5f) return;
        if (align != TextAlign.Left)
        {
            var width = Measure(font, size, text, letterSpacing);
            x -= align == TextAlign.Center ? width / 2f : width;
        }

        var y = (int)MathF.Round(baseline);
        foreach (var rune in Runes(text))
        {
            var cp = rune.Value;
            if (Skip(cp)) continue;
            cp = MapSpace(cp);
            var f = font.For(cp);
            var gid = f.GlyphIndex(cp);
            var xi = (int)MathF.Floor(x);
            var phase = (int)MathF.Round((x - xi) * 4f);
            if (phase == 4) { phase = 0; xi++; }
            if (gid != 0 || cp > 0x20)
            {
                var glyph = GlyphFor(f, gid, size, phase);
                if (glyph.Cover is { } cov) FillCoverage(canvas, cov, xi, y, brush, opacity);
            }
            x += f.Advance(gid) * size + letterSpacing;
        }
    }

    /// <summary>Draws a line of text centred in <paramref name="box"/> (across and up and down, on the middle of the lower-case letters).</summary>
    public static void DrawCentered(Canvas canvas, string text, Font font, float size, RectF box, Brush brush, float opacity = 1f, float letterSpacing = 0f)
    {
        var asc = Ascent(font, size);
        var desc = Descent(font, size);
        var baseline = box.Y + (box.Height - (asc + desc)) / 2f + asc;
        Draw(canvas, text, font, size, box.X + box.Width / 2f, baseline, brush, TextAlign.Center, opacity, letterSpacing);
    }

    /// <summary>Draws wrapped text starting at the top left of <paramref name="box"/>; returns the lines drawn and the height used.</summary>
    public static (int Lines, float Height) DrawWrapped(Canvas canvas, string text, Font font, float size, RectF box, Brush brush, float lineSpacing = 1.25f, float opacity = 1f, int maxLines = int.MaxValue)
    {
        var lines = Wrap(font, size, text, box.Width);
        var step = size * lineSpacing;
        var y = box.Y + Ascent(font, size) + (step - LineHeight(font, size)) / 2f;
        var n = 0;
        foreach (var line in lines)
        {
            if (n >= maxLines || y - Ascent(font, size) > box.Bottom) break;
            Draw(canvas, line, font, size, box.X, y, brush, TextAlign.Left, opacity);
            y += step;
            n++;
        }
        return (n, n * step);
    }

    private static void FillCoverage(Canvas canvas, Coverage cov, int ox, int oy, Brush brush, float opacity)
    {
        var shifted = new RectI(cov.Area.X + ox, cov.Area.Y + oy, cov.Area.Width, cov.Area.Height);
        var area = shifted.Intersect(canvas.Clip);
        if (area.IsEmpty) return;
        var op = (int)(Mathx.Clamp01(opacity) * 256f + 0.5f);
        var px = canvas.Target.Pixels;
        var w = canvas.Target.Width;
        var solid = brush.IsSolid;
        var solidValue = solid ? brush.Sample(0, 0) : 0u;
        for (var y = area.Top; y < area.Bottom; y++)
        {
            var src = (y - shifted.Top) * cov.Area.Width - shifted.Left;
            for (var x = area.Left; x < area.Right; x++)
            {
                var c = cov.Values[src + x];
                if (c == 0) continue;
                var k = (Gamma[c] * op) >> 8;
                var s = solid ? solidValue : brush.Sample(x, y);
                px[y * w + x] = PixelBuffer.Over(px[y * w + x], PixelBuffer.Scale(s, k >= 255 ? 256 : k + (k >> 7)));
            }
        }
    }

    private static Glyph GlyphFor(FontFile font, int gid, float size, int phase)
    {
        var cache = Caches.GetValue(font, _ => new ConcurrentDictionary<long, Glyph>());
        var key = ((long)gid << 24) | ((long)(int)MathF.Round(size * 8f) << 3) | (uint)phase;
        return cache.GetOrAdd(key, _ => Rasterize(font, gid, size, phase));
    }

    private static Glyph Rasterize(FontFile font, int gid, float size, int phase)
    {
        var outline = font.Outline(gid);
        if (outline is null) return new Glyph(null);
        var s = size / font.UnitsPerEm;
        var m = Matrix3x2.CreateScale(s, -s) * Matrix3x2.CreateTranslation(phase / 4f, 0);
        var contours = outline.Transformed(m).Flatten(0.04f);
        return new Glyph(Rasterizer.Fill(contours, new RectI(-2048, -2048, 4096, 4096)));
    }

    // ------------------------------------------------------------------------------------------------ characters

    private static bool Skip(int cp) => cp < 0x20 || cp == 0x7F || cp is 0x200B or 0x200C or 0x200D or 0x200E or 0x200F or 0xFEFF or 0x2060 || (cp >= 0xFE00 && cp <= 0xFE0F) || (cp >= 0x0300 && cp <= 0x036F && false);

    private static int MapSpace(int cp) => cp is 0x00A0 or 0x2007 or 0x202F ? 0x20 : cp == 0x09 ? 0x20 : cp;

    private static IEnumerable<Rune> Runes(string s)
    {
        for (var i = 0; i < s.Length;)
        {
            if (Rune.TryGetRuneAt(s, i, out var r)) { yield return r; i += r.Utf16SequenceLength; }
            else { yield return Rune.ReplacementChar; i++; }
        }
    }
}
