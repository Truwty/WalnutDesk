using System.Numerics;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Rendering.Drawing;
using WalnutDesk.Rendering.Text;

namespace WalnutDesk.Desktop.Paper;

public readonly record struct SheetState(string Title, bool Focused, bool Discarding, bool DogEar);

/// <summary>
/// Paints the margin of paper round a window: a header strip with the window's title, narrow sides, a soft shadow on the desk, and a hole where the program's own
/// window shows through. Only the ring round the window is ever worked on, so a big window costs little more than a small one.
/// </summary>
public static class SheetPainter
{
    public static PixelBuffer Paint(FrameGeometry g, FrameMetrics m, PaperStyle st, SheetState state, Font titleFont)
    {
        var o = g.Overlay;
        var pic = new PixelBuffer(Math.Max(1, o.Width), Math.Max(1, o.Height));
        if (!g.HasSheet) return pic;
        var canvas = new Canvas(pic);
        var sheet = Local(g.Sheet, o);
        var hole = Local(g.Window, o);
        var scale = Math.Max(0.5f, m.Side / 7f);
        var focus = state.Focused ? 1f : 0.7f;

        PaintShadow(pic, sheet, m.Radius, st, focus, scale, m.ShadowReach);
        PaintPaper(canvas, sheet, hole, m, st, state, focus);

        // the window sits in the paper: a fine line round it, then the window's own opening (the program shows through there)
        canvas.StrokeRoundRect(hole.Inflate(0.5f), m.HoleRadius, 1f, Brush.Solid(st.Edge.WithAlpha(st.HighContrast ? 1f : 0.35f)));
        if (m.HoleRadius >= 1) canvas.Erase(hole, m.HoleRadius);
        else canvas.Erase(new RectI((int)hole.X, (int)hole.Y, (int)hole.Width, (int)hole.Height));

        var cornerOnSheet = state.DogEar && g.HasCorner;
        if (cornerOnSheet) CutCorner(pic, sheet, m.Dog, g.AtBottom);
        PaintTitle(canvas, sheet, m, st, state, titleFont, cornerOnSheet && !g.AtBottom);
        return pic;
    }

    private static RectF Local(RectI r, RectI origin) => new(r.X - origin.X, r.Y - origin.Y, r.Width, r.Height);

    // ------------------------------------------------------------------------------------------------------------------------------- the shadow

    private static void PaintShadow(PixelBuffer pic, RectF sheet, int radius, PaperStyle st, float focus, float scale, int reach)
    {
        if (st.HighContrast || st.Shadow <= 0.01f) return;
        // a sheet lying flat throws a short shadow; one that is being used (in front) is a little raised
        var offset = (1.5f + 3f * focus) * scale;
        var centre = sheet.Center + st.ShadowDir * offset;
        var half = new Vector2(sheet.Width / 2f, sheet.Height / 2f);
        var sigma = reach / 2.4f;
        var strength = 0.34f * st.Shadow * focus;
        var w = pic.Width;
        var h = pic.Height;
        var px = pic.Pixels;
        var left = (int)MathF.Floor(sheet.Left);
        var right = (int)MathF.Ceiling(sheet.Right);
        var top = (int)MathF.Floor(sheet.Top);
        var bottom = (int)MathF.Ceiling(sheet.Bottom);
        for (var y = 0; y < h; y++)
        {
            var inside = y >= top && y < bottom;
            for (var x = 0; x < w; x++)
            {
                if (inside && x >= left && x < right) { x = right - 1; continue; }   // under the paper: nothing to draw
                var d = RoundedBox(new Vector2(x + 0.5f, y + 0.5f) - centre, half, radius);
                var a = strength * (1f - Mathx.SmoothStep(-sigma * 0.4f, sigma * 2.4f, d));
                if (a < 0.004f) continue;
                px[y * w + x] = (uint)(a * 255f + 0.5f) << 24;
            }
        }
    }

    private static float RoundedBox(Vector2 p, Vector2 half, float r)
    {
        var q = Vector2.Abs(p) - half + new Vector2(r);
        return MathF.Min(MathF.Max(q.X, q.Y), 0f) + Vector2.Max(q, Vector2.Zero).Length() - r;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the paper

    private static void PaintPaper(Canvas canvas, RectF sheet, RectF hole, FrameMetrics m, PaperStyle st, SheetState state, float focus)
    {
        var dim = state.Focused ? 1f : 0.955f;
        var centre = sheet.Center;
        var span = Math.Max(1f, sheet.Width + sheet.Height);
        var toLamp = -st.ShadowDir;
        var front = st.Front;
        var plain = st.HighContrast;
        var brush = Brush.FromFunc((x, y) =>
        {
            var shade = dim;
            if (!plain)
            {
                // paper nearer the lamp is a little brighter, and it has a fine grain
                var t = ((x - centre.X) * toLamp.X + (y - centre.Y) * toLamp.Y) / span;
                shade *= 1f + 0.07f * t;
                shade *= 1f + (((Hash(x, y) & 255u) / 255f) - 0.5f) * 0.03f;
            }
            return Pack(front.R * shade, front.G * shade, front.B * shade);
        });

        var strips = new List<RectI>
        {
            new RectI((int)sheet.X, (int)sheet.Y, (int)sheet.Width, (int)(hole.Y - sheet.Y)),
            new RectI((int)sheet.X, (int)hole.Bottom, (int)sheet.Width, (int)(sheet.Bottom - hole.Bottom) + 1),
            new RectI((int)sheet.X, (int)hole.Y, (int)(hole.X - sheet.X), (int)hole.Height),
            new RectI((int)hole.Right, (int)hole.Y, (int)(sheet.Right - hole.Right) + 1, (int)hole.Height),
        };
        if (m.HoleRadius >= 1)
        {
            // a window with round corners leaves a little paper showing in each corner of its opening
            var r = m.HoleRadius + 1;
            strips.Add(new RectI((int)hole.X, (int)hole.Y, r, r));
            strips.Add(new RectI((int)hole.Right - r, (int)hole.Y, r, r));
            strips.Add(new RectI((int)hole.X, (int)hole.Bottom - r, r, r));
            strips.Add(new RectI((int)hole.Right - r, (int)hole.Bottom - r, r, r));
        }
        foreach (var strip in strips)
        {
            if (strip.IsEmpty) continue;
            canvas.PushClip(strip);
            canvas.FillRoundRect(sheet, m.Radius, brush);
            canvas.PopClip();
        }
        canvas.StrokeRoundRect(sheet.Inflate(-0.5f), m.Radius, 1f, Brush.Solid(st.Edge));
        if (state.Discarding)
        {
            // asked to close: the sheet takes on a faint red while it waits for the program's answer
            foreach (var strip in strips)
            {
                if (strip.IsEmpty) continue;
                canvas.PushClip(strip);
                canvas.FillRoundRect(sheet, m.Radius, Brush.Solid(st.Accent.WithAlpha(0.14f)));
                canvas.PopClip();
            }
        }
    }

    private static uint Hash(int x, int y)
    {
        var h = (uint)x * 374761393u + (uint)y * 668265263u;
        h = (h ^ (h >> 13)) * 1274126177u;
        return h ^ (h >> 16);
    }

    private static uint Pack(float r, float g, float b) =>
        0xFF000000u | ((uint)Math.Clamp((int)(r * 255f + 0.5f), 0, 255) << 16) | ((uint)Math.Clamp((int)(g * 255f + 0.5f), 0, 255) << 8) | (uint)Math.Clamp((int)(b * 255f + 0.5f), 0, 255);

    /// <summary>Cuts a corner of the paper off along a diagonal (the corner that turns back), so the desk shows there: the top right one, or the lower right one when the corner is at the lower edge.</summary>
    private static void CutCorner(PixelBuffer pic, RectF sheet, int size, bool atBottom)
    {
        var right = (int)MathF.Round(sheet.Right);
        var top = (int)MathF.Round(sheet.Top);
        var bottom = (int)MathF.Round(sheet.Bottom);
        for (var v = 0; v < size; v++)
        {
            for (var u = 0; u < size; u++)
            {
                var x = right - size + u;
                var y = atBottom ? bottom - 1 - v : top + v;
                if (x < 0 || y < 0 || x >= pic.Width || y >= pic.Height) continue;
                // the diagonal runs from the top left of the box to its bottom right; the part above and to the right of it goes
                var cover = Mathx.Clamp01(0.5f + (u - v) * 0.7071f);
                if (cover <= 0f) continue;
                var i = y * pic.Width + x;
                pic.Pixels[i] = cover >= 1f ? 0u : PixelBuffer.Scale(pic.Pixels[i], 256 - (int)(cover * 256f));
            }
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the title

    private static void PaintTitle(Canvas canvas, RectF sheet, FrameMetrics m, PaperStyle st, SheetState state, Font font, bool roomForCorner)
    {
        if (string.IsNullOrWhiteSpace(state.Title)) return;
        var size = m.Header * 0.46f;
        var margin = m.Side + m.Header * 0.2f;
        var avail = sheet.Width - margin * 2f - (roomForCorner ? m.Dog : 0f);
        if (avail < size * 3f) return;
        var text = TextRenderer.Fit(font, size, state.Title.Trim(), avail);
        var ink = state.Discarding ? st.Accent : state.Focused ? st.Ink : st.InkMuted;
        var width = TextRenderer.Measure(font, size, text);
        var cx = sheet.X + margin + avail / 2f;
        var baseline = sheet.Y + m.Header * 0.5f + size * 0.34f;
        TextRenderer.Draw(canvas, text, font, size, cx, baseline, Brush.Solid(ink), TextAlign.Center);
        if (state.Discarding) canvas.Line(cx - width / 2f, baseline - size * 0.3f, cx + width / 2f, baseline - size * 0.3f, Math.Max(1f, size * 0.09f), Brush.Solid(st.Accent));
    }
}
