using System.Numerics;
using WalnutDesk.Core.Geometry;

namespace WalnutDesk.Rendering.Drawing;

/// <summary>How much of each pixel of an area a shape covers, 0 (none) to 255 (all).</summary>
public sealed class Coverage
{
    public Coverage(RectI area)
    {
        Area = area;
        Values = new byte[Math.Max(0, area.Width) * Math.Max(0, area.Height)];
    }

    public RectI Area { get; }
    public byte[] Values { get; }
    public byte this[int x, int y] => Values[(y - Area.Top) * Area.Width + (x - Area.Left)];
}

/// <summary>
/// Turns outlines into coverage with exact area anti-aliasing: each edge adds the signed area it sweeps to the pixels it crosses, and a running sum along
/// each row gives the coverage. Outlines wound the same way add up (and are capped at full coverage); outlines wound the opposite way cut holes.
/// </summary>
public static class Rasterizer
{
    /// <summary>Rasterizes closed outlines into the part of <paramref name="clip"/> they touch. Returns null when nothing is covered.</summary>
    public static Coverage? Fill(IReadOnlyList<Contour> contours, RectI clip)
    {
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        var any = false;
        foreach (var c in contours)
        {
            if (c.Points.Length < 2) continue;
            foreach (var p in c.Points)
            {
                if (float.IsNaN(p.X) || float.IsNaN(p.Y) || float.IsInfinity(p.X) || float.IsInfinity(p.Y)) return null;
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
                any = true;
            }
        }
        if (!any) return null;

        var area = RectI.FromLtrb((int)MathF.Floor(MathF.Max(min.X, -1e6f)), (int)MathF.Floor(MathF.Max(min.Y, -1e6f)), (int)MathF.Ceiling(MathF.Min(max.X, 1e6f)), (int)MathF.Ceiling(MathF.Min(max.Y, 1e6f))).Intersect(clip);
        if (area.IsEmpty) return null;

        var w = area.Width;
        var h = area.Height;
        var acc = new float[(w + 2) * h];
        var stride = w + 2;
        foreach (var c in contours)
        {
            var pts = c.Points;
            if (pts.Length < 2) continue;
            for (var i = 0; i < pts.Length; i++)
            {
                var a = pts[i];
                var b = pts[(i + 1) % pts.Length];
                if (i == pts.Length - 1 && !c.Closed) { /* an open outline is closed for filling */ }
                Edge(acc, stride, w, h, a.X - area.X, a.Y - area.Y, b.X - area.X, b.Y - area.Y);
            }
        }

        var cov = new Coverage(area);
        var any2 = false;
        for (var y = 0; y < h; y++)
        {
            var sum = 0f;
            var row = y * stride;
            var o = y * w;
            for (var x = 0; x < w; x++)
            {
                sum += acc[row + x];
                var v = MathF.Abs(sum);
                if (v > 1f) v = 1f;
                var b = (byte)(v * 255f + 0.5f);
                cov.Values[o + x] = b;
                if (b != 0) any2 = true;
            }
        }
        return any2 ? cov : null;
    }

    private static void Edge(float[] acc, int stride, int w, int h, float x0, float y0, float x1, float y1)
    {
        if (y0 == y1) return;
        float dir = 1f;
        if (y0 > y1) { (x0, y0, x1, y1) = (x1, y1, x0, y0); dir = -1f; }
        if (y1 <= 0 || y0 >= h) return;
        var dxdy = (x1 - x0) / (y1 - y0);
        var x = x0;
        if (y0 < 0) { x -= y0 * dxdy; y0 = 0; }
        var yStart = (int)y0;
        var yEnd = Math.Min(h, (int)MathF.Ceiling(y1));
        for (var y = yStart; y < yEnd; y++)
        {
            var row = y * stride;
            var dy = MathF.Min(y + 1, y1) - MathF.Max(y, y0);
            var xNext = x + dxdy * dy;
            var d = dy * dir;
            var xa = Math.Clamp(x, 0f, w);
            var xb = Math.Clamp(xNext, 0f, w);
            var lo = MathF.Min(xa, xb);
            var hi = MathF.Max(xa, xb);
            var lo0 = MathF.Floor(lo);
            var i0 = (int)lo0;
            var hiCeil = MathF.Ceiling(hi);
            var i1 = (int)hiCeil;
            if (i1 <= i0 + 1)
            {
                var xmf = 0.5f * (xa + xb) - lo0;
                acc[row + i0] += d - d * xmf;
                acc[row + i0 + 1] += d * xmf;
            }
            else
            {
                var s = 1f / (hi - lo);
                var x0f = lo - lo0;
                var a0 = 0.5f * s * (1f - x0f) * (1f - x0f);
                var x1f = hi - hiCeil + 1f;
                var am = 0.5f * s * x1f * x1f;
                acc[row + i0] += d * a0;
                if (i1 == i0 + 2) acc[row + i0 + 1] += d * (1f - a0 - am);
                else
                {
                    var a1 = s * (1.5f - x0f);
                    acc[row + i0 + 1] += d * (a1 - a0);
                    for (var xi = i0 + 2; xi < i1 - 1; xi++) acc[row + xi] += d * s;
                    var a2 = a1 + (i1 - i0 - 3) * s;
                    acc[row + i1 - 1] += d * (1f - a2 - am);
                }
                acc[row + i1] += d * am;
            }
            x = xNext;
        }
    }
}
