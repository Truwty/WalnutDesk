using System.Numerics;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Rendering.Drawing;
using WalnutDesk.Rendering.Text;

namespace WalnutDesk.Desktop.Paper;

/// <summary>
/// Paints the corner of a sheet that turns back: a small folded mark at rest and, when the pointer stays on it, the paper behind the fold drawn out along the
/// header strip with Fold, Unfold (or Refold) and Discard printed on it. It is a picture only: the program's own window is never drawn or copied, and in the header
/// strip the picture ends exactly at the window's top edge, so it never lies over the program's own title bar or its buttons.
/// </summary>
public static class CornerPainter
{
    public static PixelBuffer Paint(FrameGeometry g, FrameMetrics m, PaperStyle st, float lift, int hoverRow, IReadOnlyList<string> labels, Font font, bool discarding)
    {
        var box = PaperLayout.CornerBox(g, m);
        var pic = new PixelBuffer(Math.Max(1, box.Width), Math.Max(1, box.Height));
        if (!g.HasCorner) return pic;
        var canvas = new Canvas(pic);
        var anchor = PaperLayout.CornerAnchorInBox(g, m);
        var sgn = g.AtBottom ? -1f : 1f;
        Vector2 P(float x, float y) => new(anchor.X + x, anchor.Y + y * sgn);

        var t = PaperLayout.TrayAt(g, m, lift);
        var scale = Math.Max(0.6f, m.Dog / 22f);
        var curl = Mathx.Clamp01(lift);
        var reach = t.Width - t.Cap;
        var round = Math.Min(3.5f * scale, Math.Max(0f, reach * 0.5f));

        // the paper behind the fold: a band with a slanted end (the fold itself), a little rounded where it was torn from the sheet's line
        var a = P(t.A.X, t.A.Y);
        var c = P(t.C.X, t.C.Y);
        var bp = P(-t.Cap, t.Cap);
        var start = P(-t.Width + round, 0);
        var lowerLeft = P(-t.Width + round, t.Cap);
        var cornerControl = P(-t.Width, t.Cap);
        var cornerEnd = P(-t.Width, t.Cap - round);
        var upperLeft = P(-t.Width, round);
        var upperControl = P(-t.Width, 0);
        var band = new VectorPath().MoveTo(start.X, start.Y).LineTo(a.X, a.Y).LineTo(c.X, c.Y).LineTo(lowerLeft.X, lowerLeft.Y)
            .QuadTo(cornerControl.X, cornerControl.Y, cornerEnd.X, cornerEnd.Y).LineTo(upperLeft.X, upperLeft.Y)
            .QuadTo(upperControl.X, upperControl.Y, start.X, start.Y).Close();

        if (!st.HighContrast)
        {
            // the shadow falls on the sheet; in the header strip the picture ends at the window's edge, so it never reaches the window
            var d = st.ShadowDir * ((1.5f + 3.5f * curl) * scale);
            canvas.DropShadow(band, d.X, d.Y, (2.5f + 3f * curl) * scale, Rgba.Black.WithAlpha(0.40f * Math.Clamp(st.Shadow, 0.3f, 1.5f)));
        }
        var middle = anchor.Y + sgn * t.Cap * 0.5f;
        var fill = st.HighContrast || reach < 2f
            ? Brush.Solid(st.Back)
            : Brush.Linear(new Vector2(anchor.X - t.Width, middle), new Vector2(anchor.X - t.Cap * 0.5f, middle), (0f, st.Back.Scaled(0.93f)), (1f, st.Back.Scaled(1.05f)));
        canvas.Fill(band, fill);
        canvas.Stroke(band, 1f, Brush.Solid(st.Edge), LineCap.Round);
        if (!st.HighContrast)
        {
            // the bright edge of the fold, and a faint second crease where the band leaves it
            canvas.Stroke(new VectorPath().MoveTo(a.X, a.Y).LineTo(c.X, c.Y), Math.Max(1f, 1.2f * scale), Brush.Solid(Rgba.White.WithAlpha(0.55f)), LineCap.Round);
            if (reach >= 2f)
                canvas.Stroke(new VectorPath().MoveTo(a.X, a.Y).LineTo(bp.X, bp.Y), 1f, Brush.Solid(st.Edge.WithAlpha(0.30f)), LineCap.Round);
        }

        var opacity = Mathx.SmoothStep(0.6f, 0.95f, lift);
        if (opacity > 0.01f) PaintSlots(canvas, g, m, st, anchor, sgn, hoverRow, labels, font, opacity, scale, discarding);
        return pic;
    }

    private static void PaintSlots(Canvas canvas, FrameGeometry g, FrameMetrics m, PaperStyle st, Vector2 anchor, float sgn, int hoverRow, IReadOnlyList<string> labels,
        Font font, float opacity, float scale, bool discarding)
    {
        var size = m.Row * 0.52f;
        for (var i = 0; i < PaperLayout.RowCount && i < labels.Count; i++)
        {
            var r = PaperLayout.Slot(g, m, i);
            var top = sgn > 0 ? anchor.Y + r.Top : anchor.Y - r.Bottom;
            var rect = new RectF(anchor.X + r.X, top, r.Width, r.Height);
            var colour = i == 2 ? st.Accent : st.Ink;
            if (i > 0)
                canvas.Line(rect.X, rect.Y + rect.Height * 0.24f, rect.X, rect.Bottom - rect.Height * 0.24f, 1f, Brush.Solid(st.InkMuted.WithAlpha(0.35f * opacity)));
            if (i == 2 && discarding)
                canvas.FillRoundRect(rect.Inflate(-1.5f * scale), 4f, Brush.Solid(st.Accent.WithAlpha(0.14f)), opacity);
            if (i == hoverRow)
                canvas.FillRoundRect(rect.Inflate(-1.5f * scale), 4f, Brush.Solid(colour.WithAlpha(st.HighContrast ? 0.25f : 0.11f)), opacity);
            var cy = rect.Y + rect.Height / 2f;
            var glyph = i == 0 ? Glyph.Fold : i == 1 ? (g.Maximized ? Glyph.Refold : Glyph.Unfold) : Glyph.Discard;
            if (g.Labelled)
            {
                DrawGlyph(canvas, glyph, rect.X + size * 1.0f, cy, size, Brush.Solid(colour), opacity);
                var left = rect.X + size * 2.0f;
                var room = rect.Right - left - size * 0.35f;
                var textSize = size;
                var width = TextRenderer.Measure(font, textSize, labels[i]);
                if (width > room && width > 0f) textSize = Math.Max(size * 0.7f, textSize * room / width);
                TextRenderer.Draw(canvas, labels[i], font, textSize, left, cy + textSize * 0.34f, Brush.Solid(colour), TextAlign.Left, opacity);
            }
            else
            {
                DrawGlyph(canvas, glyph, rect.X + rect.Width / 2f, cy, size * 1.2f, Brush.Solid(colour), opacity);
            }
        }
    }

    public enum Glyph { Fold, Unfold, Refold, Discard }

    /// <summary>The small printed pictures beside the words: a page with a turned corner, corners moving out, corners moving in, and a mark in a ring.</summary>
    public static void DrawGlyph(Canvas c, Glyph glyph, float cx, float cy, float s, Brush brush, float opacity = 1f)
    {
        var w = Math.Max(1.1f, s * 0.1f);
        switch (glyph)
        {
            case Glyph.Fold:
            {
                var p = new VectorPath().MoveTo(cx - .34f * s, cy - .46f * s).LineTo(cx + .08f * s, cy - .46f * s).LineTo(cx + .34f * s, cy - .2f * s)
                    .LineTo(cx + .34f * s, cy + .46f * s).LineTo(cx - .34f * s, cy + .46f * s).Close();
                c.Stroke(p, w, brush, LineCap.Round, opacity);
                c.Stroke(new VectorPath().MoveTo(cx + .08f * s, cy - .46f * s).LineTo(cx + .08f * s, cy - .2f * s).LineTo(cx + .34f * s, cy - .2f * s), w, brush, LineCap.Round, opacity);
                break;
            }
            case Glyph.Unfold:
                foreach (var (dx, dy) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) })
                    c.Stroke(new VectorPath().MoveTo(cx + dx * .44f * s, cy + dy * .2f * s).LineTo(cx + dx * .44f * s, cy + dy * .44f * s).LineTo(cx + dx * .2f * s, cy + dy * .44f * s),
                        w, brush, LineCap.Round, opacity);
                break;
            case Glyph.Refold:
                foreach (var (dx, dy) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) })
                    c.Stroke(new VectorPath().MoveTo(cx + dx * .44f * s, cy + dy * .16f * s).LineTo(cx + dx * .16f * s, cy + dy * .16f * s).LineTo(cx + dx * .16f * s, cy + dy * .44f * s),
                        w, brush, LineCap.Round, opacity);
                break;
            default:
                c.StrokeCircle(cx, cy, .42f * s, w, brush, opacity);
                c.Stroke(new VectorPath().MoveTo(cx - .17f * s, cy - .17f * s).LineTo(cx + .17f * s, cy + .17f * s), w, brush, LineCap.Round, opacity);
                c.Stroke(new VectorPath().MoveTo(cx + .17f * s, cy - .17f * s).LineTo(cx - .17f * s, cy + .17f * s), w, brush, LineCap.Round, opacity);
                break;
        }
    }
}
