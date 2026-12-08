using System.Numerics;
using WalnutDesk.Core.Geometry;

namespace WalnutDesk.Rendering.Drawing;

/// <summary>A run of connected points, closed or open.</summary>
public sealed record Contour(Vector2[] Points, bool Closed);

/// <summary>A shape described by lines and curves. Curves are turned into short straight pieces when the path is drawn.</summary>
public sealed class VectorPath
{
    private enum Op : byte { Move, Line, Quad, Cubic, Close }

    private readonly List<Op> _ops = new();
    private readonly List<Vector2> _pts = new();

    public bool IsEmpty => _ops.Count == 0;

    public VectorPath MoveTo(float x, float y) { _ops.Add(Op.Move); _pts.Add(new Vector2(x, y)); return this; }
    public VectorPath LineTo(float x, float y) { EnsureStart(x, y); _ops.Add(Op.Line); _pts.Add(new Vector2(x, y)); return this; }

    public VectorPath QuadTo(float cx, float cy, float x, float y)
    {
        EnsureStart(cx, cy);
        _ops.Add(Op.Quad); _pts.Add(new Vector2(cx, cy)); _pts.Add(new Vector2(x, y));
        return this;
    }

    public VectorPath CubicTo(float c1x, float c1y, float c2x, float c2y, float x, float y)
    {
        EnsureStart(c1x, c1y);
        _ops.Add(Op.Cubic); _pts.Add(new Vector2(c1x, c1y)); _pts.Add(new Vector2(c2x, c2y)); _pts.Add(new Vector2(x, y));
        return this;
    }

    public VectorPath Close() { if (_ops.Count > 0 && _ops[^1] != Op.Close) _ops.Add(Op.Close); return this; }

    private void EnsureStart(float x, float y)
    {
        if (_ops.Count == 0 || _ops[^1] == Op.Close) MoveTo(x, y);
    }

    // ------------------------------------------------------------------------------------------------ shapes

    public static VectorPath Rect(float x, float y, float w, float h) => new VectorPath().MoveTo(x, y).LineTo(x + w, y).LineTo(x + w, y + h).LineTo(x, y + h).Close();
    public static VectorPath Rect(RectF r) => Rect(r.X, r.Y, r.Width, r.Height);

    public static VectorPath RoundRect(RectF r, float radius) => RoundRect(r, radius, radius, radius, radius);

    /// <summary>A rectangle with the given radius at each corner (top left, top right, bottom right, bottom left).</summary>
    public static VectorPath RoundRect(RectF r, float tl, float tr, float br, float bl)
    {
        var max = MathF.Min(r.Width, r.Height) / 2;
        tl = Math.Clamp(tl, 0, max); tr = Math.Clamp(tr, 0, max); br = Math.Clamp(br, 0, max); bl = Math.Clamp(bl, 0, max);
        const float k = 0.5522847498f;
        var p = new VectorPath();
        p.MoveTo(r.X + tl, r.Y);
        p.LineTo(r.Right - tr, r.Y);
        if (tr > 0) p.CubicTo(r.Right - tr + tr * k, r.Y, r.Right, r.Y + tr - tr * k, r.Right, r.Y + tr);
        p.LineTo(r.Right, r.Bottom - br);
        if (br > 0) p.CubicTo(r.Right, r.Bottom - br + br * k, r.Right - br + br * k, r.Bottom, r.Right - br, r.Bottom);
        p.LineTo(r.X + bl, r.Bottom);
        if (bl > 0) p.CubicTo(r.X + bl - bl * k, r.Bottom, r.X, r.Bottom - bl + bl * k, r.X, r.Bottom - bl);
        p.LineTo(r.X, r.Y + tl);
        if (tl > 0) p.CubicTo(r.X, r.Y + tl - tl * k, r.X + tl - tl * k, r.Y, r.X + tl, r.Y);
        return p.Close();
    }

    public static VectorPath Ellipse(float cx, float cy, float rx, float ry)
    {
        const float k = 0.5522847498f;
        return new VectorPath().MoveTo(cx + rx, cy)
            .CubicTo(cx + rx, cy + ry * k, cx + rx * k, cy + ry, cx, cy + ry)
            .CubicTo(cx - rx * k, cy + ry, cx - rx, cy + ry * k, cx - rx, cy)
            .CubicTo(cx - rx, cy - ry * k, cx - rx * k, cy - ry, cx, cy - ry)
            .CubicTo(cx + rx * k, cy - ry, cx + rx, cy - ry * k, cx + rx, cy)
            .Close();
    }

    public static VectorPath Polygon(IEnumerable<Vector2> points)
    {
        var p = new VectorPath();
        var first = true;
        foreach (var v in points)
        {
            if (first) { p.MoveTo(v.X, v.Y); first = false; }
            else p.LineTo(v.X, v.Y);
        }
        return p.Close();
    }

    public static VectorPath Line(float x0, float y0, float x1, float y1) => new VectorPath().MoveTo(x0, y0).LineTo(x1, y1);

    /// <summary>An arc of a circle (angles in radians, 0 to the right, increasing clockwise on screen), as an open path.</summary>
    public static VectorPath Arc(float cx, float cy, float r, float startAngle, float endAngle)
    {
        var p = new VectorPath();
        var steps = Math.Max(4, (int)(MathF.Abs(endAngle - startAngle) * r / 3f) + 4);
        for (var i = 0; i <= steps; i++)
        {
            var a = startAngle + (endAngle - startAngle) * i / steps;
            var x = cx + MathF.Cos(a) * r;
            var y = cy + MathF.Sin(a) * r;
            if (i == 0) p.MoveTo(x, y); else p.LineTo(x, y);
        }
        return p;
    }

    // ------------------------------------------------------------------------------------------------ geometry

    public VectorPath Transformed(Matrix3x2 m)
    {
        var copy = new VectorPath();
        copy._ops.AddRange(_ops);
        foreach (var v in _pts) copy._pts.Add(Vector2.Transform(v, m));
        return copy;
    }

    public VectorPath Translated(float dx, float dy) => Transformed(Matrix3x2.CreateTranslation(dx, dy));

    /// <summary>The path as straight pieces no more than <paramref name="tolerance"/> pixels from the true curve.</summary>
    public IReadOnlyList<Contour> Flatten(float tolerance = 0.15f)
    {
        var result = new List<Contour>();
        var cur = new List<Vector2>();
        var pi = 0;
        var start = Vector2.Zero;
        var last = Vector2.Zero;

        void Finish(bool closed)
        {
            if (cur.Count > 1 || (cur.Count == 1 && closed)) result.Add(new Contour(cur.ToArray(), closed));
            cur = new List<Vector2>();
        }

        foreach (var op in _ops)
        {
            switch (op)
            {
                case Op.Move:
                    Finish(false);
                    start = last = _pts[pi++];
                    cur.Add(start);
                    break;
                case Op.Line:
                    last = _pts[pi++];
                    cur.Add(last);
                    break;
                case Op.Quad:
                {
                    var c = _pts[pi++];
                    var e = _pts[pi++];
                    var dd = Vector2.Distance(last, c) + Vector2.Distance(c, e);
                    var n = Math.Clamp((int)MathF.Ceiling(MathF.Sqrt(dd / (tolerance * 4f))), 2, 40);
                    for (var i = 1; i <= n; i++)
                    {
                        var t = i / (float)n;
                        var u = 1 - t;
                        cur.Add(u * u * last + 2 * u * t * c + t * t * e);
                    }
                    last = e;
                    break;
                }
                case Op.Cubic:
                {
                    var c1 = _pts[pi++];
                    var c2 = _pts[pi++];
                    var e = _pts[pi++];
                    var dd = Vector2.Distance(last, c1) + Vector2.Distance(c1, c2) + Vector2.Distance(c2, e);
                    var n = Math.Clamp((int)MathF.Ceiling(MathF.Sqrt(dd / (tolerance * 3f))), 3, 60);
                    for (var i = 1; i <= n; i++)
                    {
                        var t = i / (float)n;
                        var u = 1 - t;
                        cur.Add(u * u * u * last + 3 * u * u * t * c1 + 3 * u * t * t * c2 + t * t * t * e);
                    }
                    last = e;
                    break;
                }
                case Op.Close:
                    Finish(true);
                    last = start;
                    break;
            }
        }
        Finish(false);
        return result;
    }

    public RectF Bounds()
    {
        if (_pts.Count == 0) return default;
        var min = new Vector2(float.MaxValue);
        var max = new Vector2(float.MinValue);
        foreach (var p in _pts) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
        return RectF.FromLtrb(min.X, min.Y, max.X, max.Y);
    }
}
