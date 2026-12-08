using System.Numerics;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;

namespace WalnutDesk.Rendering.Drawing;

/// <summary>
/// The painter: draws shapes, lines, shadows, pictures and (with <see cref="Text.TextRenderer"/>) text onto a <see cref="PixelBuffer"/>, in software, so a picture
/// is the same on every machine. Coordinates are pixels; (0,0) is the top left.
/// </summary>
public sealed class Canvas
{
    private readonly Stack<RectI> _clips = new();

    public Canvas(PixelBuffer target)
    {
        Target = target;
        Clip = target.Bounds;
    }

    public PixelBuffer Target { get; }
    public RectI Clip { get; private set; }
    public int Width => Target.Width;
    public int Height => Target.Height;

    public void PushClip(RectI area)
    {
        _clips.Push(Clip);
        Clip = Clip.Intersect(area);
    }

    public void PopClip()
    {
        if (_clips.Count > 0) Clip = _clips.Pop();
    }

    // ------------------------------------------------------------------------------------------------ fills

    public void Fill(VectorPath path, Brush brush, float opacity = 1f) => Fill(path.Flatten(), brush, opacity);

    public void Fill(IReadOnlyList<Contour> contours, Brush brush, float opacity = 1f)
    {
        var cov = Rasterizer.Fill(contours, Clip);
        if (cov is not null) Composite(cov, brush, opacity);
    }

    public void FillRect(RectF r, Brush brush, float opacity = 1f)
    {
        if (r.IsEmpty) return;
        var whole = r.X == MathF.Floor(r.X) && r.Y == MathF.Floor(r.Y) && r.Width == MathF.Floor(r.Width) && r.Height == MathF.Floor(r.Height);
        if (!whole) { Fill(VectorPath.Rect(r), brush, opacity); return; }
        var area = new RectI((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height).Intersect(Clip);
        var k = (int)(Mathx.Clamp01(opacity) * 256f + 0.5f);
        if (area.IsEmpty || k == 0) return;
        var px = Target.Pixels;
        for (var y = area.Top; y < area.Bottom; y++)
        {
            var row = y * Target.Width;
            for (var x = area.Left; x < area.Right; x++)
            {
                var s = brush.Sample(x, y);
                px[row + x] = PixelBuffer.Over(px[row + x], k == 256 ? s : PixelBuffer.Scale(s, k));
            }
        }
    }

    public void FillRoundRect(RectF r, float radius, Brush brush, float opacity = 1f) => Fill(VectorPath.RoundRect(r, radius), brush, opacity);
    public void FillEllipse(float cx, float cy, float rx, float ry, Brush brush, float opacity = 1f) => Fill(VectorPath.Ellipse(cx, cy, rx, ry), brush, opacity);
    public void FillCircle(float cx, float cy, float r, Brush brush, float opacity = 1f) => Fill(VectorPath.Ellipse(cx, cy, r, r), brush, opacity);

    // ------------------------------------------------------------------------------------------------ lines

    public void Stroke(VectorPath path, float width, Brush brush, LineCap cap = LineCap.Round, float opacity = 1f)
    {
        var outline = Stroker.Stroke(path.Flatten(), width, cap);
        Fill(outline, brush, opacity);
    }

    public void Line(float x0, float y0, float x1, float y1, float width, Brush brush, LineCap cap = LineCap.Butt, float opacity = 1f) =>
        Stroke(VectorPath.Line(x0, y0, x1, y1), width, brush, cap, opacity);

    public void StrokeRoundRect(RectF r, float radius, float width, Brush brush, float opacity = 1f) =>
        Stroke(VectorPath.RoundRect(r, radius), width, brush, LineCap.Butt, opacity);

    public void StrokeRect(RectF r, float width, Brush brush, float opacity = 1f) => Stroke(VectorPath.Rect(r), width, brush, LineCap.Butt, opacity);

    public void StrokeCircle(float cx, float cy, float r, float width, Brush brush, float opacity = 1f) => Stroke(VectorPath.Ellipse(cx, cy, r, r), width, brush, LineCap.Butt, opacity);

    // ------------------------------------------------------------------------------------------------ shadows

    /// <summary>A soft shadow of a shape: the shape, moved by (dx, dy), blurred, in the given colour. Draw the shape itself afterwards.</summary>
    public void DropShadow(VectorPath shape, float dx, float dy, float blur, Rgba color, float spread = 0f)
    {
        if (color.A <= 0f) return;
        var margin = (int)MathF.Ceiling(blur * 1.6f + MathF.Abs(spread)) + 2;
        var contours = shape.Translated(dx, dy).Flatten();
        if (spread != 0)
        {
            // grow or shrink by drawing the outline's offset ring (a stroke of twice the spread) over the fill
            contours = contours.Concat(Stroker.Stroke(contours, MathF.Abs(spread) * 2f, LineCap.Butt)).ToList();
        }
        var area = Clip.Inflate(margin);
        var cov = Rasterizer.Fill(contours, area);
        if (cov is null) return;
        var padded = cov.Area.Inflate(margin);
        var field = new float[padded.Width * padded.Height];
        for (var y = 0; y < cov.Area.Height; y++)
            for (var x = 0; x < cov.Area.Width; x++)
                field[(y + margin) * padded.Width + x + margin] = cov.Values[y * cov.Area.Width + x] / 255f;
        Blur.Apply(field, padded.Width, padded.Height, blur);

        var visible = padded.Intersect(Clip);
        var px = Target.Pixels;
        for (var y = visible.Top; y < visible.Bottom; y++)
        {
            for (var x = visible.Left; x < visible.Right; x++)
            {
                var v = field[(y - padded.Top) * padded.Width + (x - padded.Left)] * color.A;
                if (v < 1f / 512f) continue;
                var src = new Rgba(color.R, color.G, color.B, v).ToPremultiplied();
                var i = y * Target.Width + x;
                px[i] = PixelBuffer.Over(px[i], src);
            }
        }
    }

    public void DropShadow(RectF r, float radius, float dx, float dy, float blur, Rgba color, float spread = 0f) =>
        DropShadow(VectorPath.RoundRect(r, radius), dx, dy, blur, color, spread);

    // ------------------------------------------------------------------------------------------------ pictures

    public void Draw(PixelBuffer image, int x, int y, float opacity = 1f)
    {
        if (Clip == Target.Bounds) { Target.Composite(image, x, y, opacity); return; }
        var area = new RectI(x, y, image.Width, image.Height).Intersect(Clip);
        var k = (int)(Mathx.Clamp01(opacity) * 256f + 0.5f);
        for (var yy = area.Top; yy < area.Bottom; yy++)
            for (var xx = area.Left; xx < area.Right; xx++)
            {
                var s = image.Pixels[(yy - y) * image.Width + (xx - x)];
                Target.Pixels[yy * Target.Width + xx] = PixelBuffer.Over(Target.Pixels[yy * Target.Width + xx], k == 256 ? s : PixelBuffer.Scale(s, k));
            }
    }

    /// <summary>Draws a picture stretched into <paramref name="dest"/> (bilinear).</summary>
    public void DrawScaled(PixelBuffer image, RectI dest, float opacity = 1f)
    {
        if (dest.IsEmpty || image.Width == 0) return;
        var scaled = dest.Width == image.Width && dest.Height == image.Height ? image : image.Resize(dest.Width, dest.Height);
        Draw(scaled, dest.X, dest.Y, opacity);
    }

    /// <summary>
    /// Draws a picture moved, scaled and turned by <paramref name="imageToTarget"/> (bilinear, soft edges). Used for the camera moving over the room and for sheets
    /// lying at an angle.
    /// </summary>
    public void DrawTransformed(PixelBuffer image, Matrix3x2 imageToTarget, float opacity = 1f)
    {
        if (image.Width == 0 || image.Height == 0 || !Matrix3x2.Invert(imageToTarget, out var inverse)) return;
        var corners = new[]
        {
            Vector2.Transform(new Vector2(0, 0), imageToTarget), Vector2.Transform(new Vector2(image.Width, 0), imageToTarget),
            Vector2.Transform(new Vector2(0, image.Height), imageToTarget), Vector2.Transform(new Vector2(image.Width, image.Height), imageToTarget),
        };
        var lo = new Vector2(corners.Min(c => c.X), corners.Min(c => c.Y));
        var hi = new Vector2(corners.Max(c => c.X), corners.Max(c => c.Y));
        var area = RectI.FromLtrb((int)MathF.Floor(lo.X), (int)MathF.Floor(lo.Y), (int)MathF.Ceiling(hi.X), (int)MathF.Ceiling(hi.Y)).Intersect(Clip);
        if (area.IsEmpty) return;
        var k = (int)(Mathx.Clamp01(opacity) * 256f + 0.5f);
        var src = image.Pixels;
        var sw = image.Width;
        var sh = image.Height;
        var dst = Target.Pixels;
        var tw = Target.Width;
        void Row(int y)
        {
            for (var x = area.Left; x < area.Right; x++)
            {
                var p = Vector2.Transform(new Vector2(x + 0.5f, y + 0.5f), inverse);
                // a half pixel of slack on each side lets the picture's edge fade instead of stepping
                if (p.X < -0.5f || p.Y < -0.5f || p.X > sw + 0.5f || p.Y > sh + 0.5f) continue;
                var fx = p.X - 0.5f;
                var fy = p.Y - 0.5f;
                var x0 = (int)MathF.Floor(fx);
                var y0 = (int)MathF.Floor(fy);
                var tx = (int)((fx - x0) * 256f);
                var ty = (int)((fy - y0) * 256f);
                var c00 = Fetch(src, sw, sh, x0, y0);
                var c10 = Fetch(src, sw, sh, x0 + 1, y0);
                var c01 = Fetch(src, sw, sh, x0, y0 + 1);
                var c11 = Fetch(src, sw, sh, x0 + 1, y0 + 1);
                var top = Mix(c00, c10, tx);
                var bottom = Mix(c01, c11, tx);
                var s = Mix(top, bottom, ty);
                if (k != 256) s = PixelBuffer.Scale(s, k);
                var i = y * tw + x;
                dst[i] = PixelBuffer.Over(dst[i], s);
            }
        }
        if (area.Area > 40000) Parallel.For(area.Top, area.Bottom, Row);
        else for (var y = area.Top; y < area.Bottom; y++) Row(y);
    }

    private static uint Fetch(uint[] px, int w, int h, int x, int y)
    {
        if (x < 0 || y < 0 || x >= w || y >= h) return 0u;   // outside the picture is clear, so its edge fades out
        return px[y * w + x];
    }

    /// <summary>The weighted mix of two premultiplied pixels (t of 256 for the second).</summary>
    private static uint Mix(uint a, uint b, int t)
    {
        var w = (uint)t;
        var u = 256u - w;
        var A = (((a >> 24) & 255u) * u + ((b >> 24) & 255u) * w) >> 8;
        var R = (((a >> 16) & 255u) * u + ((b >> 16) & 255u) * w) >> 8;
        var G = (((a >> 8) & 255u) * u + ((b >> 8) & 255u) * w) >> 8;
        var B = ((a & 255u) * u + (b & 255u) * w) >> 8;
        return (A << 24) | (R << 16) | (G << 8) | B;
    }

    /// <summary>Makes a rectangle completely clear (a hole in the picture, through which whatever is beneath shows).</summary>
    public void Erase(RectI area)
    {
        var a = area.Intersect(Clip);
        for (var y = a.Top; y < a.Bottom; y++) Array.Clear(Target.Pixels, y * Target.Width + a.Left, a.Width);
    }

    /// <summary>Makes the inside of a rounded rectangle clear, with a soft edge.</summary>
    public void Erase(RectF area, float radius)
    {
        var contours = VectorPath.RoundRect(area, radius).Flatten();
        var cov = Rasterizer.Fill(contours, Clip);
        if (cov is null) return;
        var a = cov.Area.Intersect(Clip);
        var px = Target.Pixels;
        for (var y = a.Top; y < a.Bottom; y++)
        {
            var o = (y - cov.Area.Top) * cov.Area.Width - cov.Area.Left;
            for (var x = a.Left; x < a.Right; x++)
            {
                var c = cov.Values[o + x];
                if (c == 0) continue;
                px[y * Target.Width + x] = c >= 255 ? 0u : PixelBuffer.Scale(px[y * Target.Width + x], 256 - (c * 256 / 255));
            }
        }
    }

    // ------------------------------------------------------------------------------------------------ helpers

    private void Composite(Coverage cov, Brush brush, float opacity)
    {
        var op = (int)(Mathx.Clamp01(opacity) * 256f + 0.5f);
        if (op == 0) return;
        var area = cov.Area.Intersect(Clip);
        var px = Target.Pixels;
        var solid = brush.IsSolid;
        var solidValue = solid ? brush.Sample(0, 0) : 0u;
        for (var y = area.Top; y < area.Bottom; y++)
        {
            var o = (y - cov.Area.Top) * cov.Area.Width - cov.Area.Left;
            var row = y * Target.Width;
            for (var x = area.Left; x < area.Right; x++)
            {
                var c = cov.Values[o + x];
                if (c == 0) continue;
                var k = op == 256 ? c * 256 / 255 : c * op / 255;
                var s = solid ? solidValue : brush.Sample(x, y);
                px[row + x] = PixelBuffer.Over(px[row + x], k >= 256 ? s : PixelBuffer.Scale(s, k));
            }
        }
    }
}
