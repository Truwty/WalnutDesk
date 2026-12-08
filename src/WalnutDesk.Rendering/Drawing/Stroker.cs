using System.Numerics;

namespace WalnutDesk.Rendering.Drawing;

public enum LineCap { Butt, Round, Square }

/// <summary>
/// Turns a line of a given width into one outline that can be filled: the left and right edges of the line, joined round at the corners (on the outside of
/// each turn; on the inside the edge passes through the corner point so that nothing is cut away) and capped at the ends.
/// </summary>
public static class Stroker
{
    public static IReadOnlyList<Contour> Stroke(IReadOnlyList<Contour> lines, float width, LineCap cap = LineCap.Round, bool roundJoins = true)
    {
        var h = MathF.Max(width, 0.01f) / 2f;
        var output = new List<Contour>();
        foreach (var line in lines)
        {
            var pts = Dedupe(line.Points, line.Closed);
            if (pts.Count == 1)
            {
                if (cap == LineCap.Round || line.Closed) output.Add(Disc(pts[0], h));
                continue;
            }
            if (pts.Count == 0) continue;

            var left = new List<Vector2>(pts.Count * 2);
            var right = new List<Vector2>(pts.Count * 2);
            if (line.Closed && pts.Count >= 3)
            {
                var n = pts.Count;
                for (var i = 0; i < n; i++)
                {
                    var prev = pts[(i - 1 + n) % n];
                    var next = pts[(i + 1) % n];
                    Join(pts[i], Vector2.Normalize(pts[i] - prev), Vector2.Normalize(next - pts[i]), h, left, right, roundJoins);
                }
                output.Add(new Contour(left.ToArray(), true));
                right.Reverse();
                output.Add(new Contour(right.ToArray(), true));
                continue;
            }

            if (line.Closed) pts.Add(pts[0]);                // two points that are a closed line: a there-and-back line
            var d0 = Vector2.Normalize(pts[1] - pts[0]);
            left.Add(pts[0] + Normal(d0) * h);
            right.Add(pts[0] - Normal(d0) * h);
            for (var i = 1; i < pts.Count - 1; i++)
                Join(pts[i], Vector2.Normalize(pts[i] - pts[i - 1]), Vector2.Normalize(pts[i + 1] - pts[i]), h, left, right, roundJoins);
            var dn = Vector2.Normalize(pts[^1] - pts[^2]);
            left.Add(pts[^1] + Normal(dn) * h);
            right.Add(pts[^1] - Normal(dn) * h);

            var poly = new List<Vector2>(left);
            AddCap(poly, pts[^1], dn, h, cap);                       // from the left side round the end to the right side
            right.Reverse();
            poly.AddRange(right);
            AddCap(poly, pts[0], -d0, h, cap);                       // and round the start back to the beginning
            output.Add(new Contour(poly.ToArray(), true));
        }
        return output;
    }

    private static Vector2 Normal(Vector2 d) => new(-d.Y, d.X);

    private static void Join(Vector2 v, Vector2 d0, Vector2 d1, float h, List<Vector2> left, List<Vector2> right, bool round)
    {
        var n0 = Normal(d0);
        var n1 = Normal(d1);
        var cross = d0.X * d1.Y - d0.Y * d1.X;
        var dot = Vector2.Dot(d0, d1);
        if (MathF.Abs(cross) < 1e-4f && dot > 0)
        {
            left.Add(v + n0 * h);
            right.Add(v - n0 * h);
            return;
        }

        var sweep = MathF.Atan2(cross, dot);                          // the turn from the incoming to the outgoing direction
        if (cross > 0)
        {
            // turning towards the left: the left edge is the inside of the turn
            left.Add(v + n0 * h); left.Add(v); left.Add(v + n1 * h);
            ArcPoints(right, v, -n0 * h, sweep, round);
        }
        else
        {
            right.Add(v - n0 * h); right.Add(v); right.Add(v - n1 * h);
            ArcPoints(left, v, n0 * h, sweep, round);
        }
    }

    /// <summary>Adds the corner points of an outside join: from <paramref name="from"/> (relative to the centre) turned by <paramref name="sweep"/>.</summary>
    private static void ArcPoints(List<Vector2> into, Vector2 centre, Vector2 from, float sweep, bool round)
    {
        var steps = round ? Math.Max(1, (int)MathF.Ceiling(MathF.Abs(sweep) / (MathF.PI / 12f))) : 1;
        for (var k = 0; k <= steps; k++)
        {
            var a = sweep * k / steps;
            var (s, c) = MathF.SinCos(a);
            into.Add(centre + new Vector2(from.X * c - from.Y * s, from.X * s + from.Y * c));
        }
    }

    private static void AddCap(List<Vector2> poly, Vector2 end, Vector2 forward, float h, LineCap cap)
    {
        var n = Normal(forward);
        switch (cap)
        {
            case LineCap.Square:
                poly.Add(end + n * h + forward * h);
                poly.Add(end - n * h + forward * h);
                break;
            case LineCap.Round:
            {
                var steps = Math.Max(3, (int)MathF.Ceiling(MathF.PI * h / 2f));
                steps = Math.Min(steps, 24);
                for (var k = 1; k < steps; k++)
                {
                    var a = -MathF.PI * k / steps;                  // from the left side, through the front, to the right side
                    var (s, c) = MathF.SinCos(a);
                    var v = n * h;
                    poly.Add(end + new Vector2(v.X * c - v.Y * s, v.X * s + v.Y * c));
                }
                break;
            }
        }
    }

    private static List<Vector2> Dedupe(Vector2[] points, bool closed)
    {
        var list = new List<Vector2>(points.Length);
        foreach (var p in points)
            if (list.Count == 0 || Vector2.DistanceSquared(list[^1], p) > 1e-8f) list.Add(p);
        if (closed && list.Count > 1 && Vector2.DistanceSquared(list[0], list[^1]) <= 1e-8f) list.RemoveAt(list.Count - 1);
        return list;
    }

    private static Contour Disc(Vector2 c, float r)
    {
        var n = Math.Clamp((int)(r * 3f) + 8, 8, 48);
        var pts = new Vector2[n];
        for (var i = 0; i < n; i++)
        {
            var a = MathF.Tau * i / n;
            pts[i] = c + new Vector2(MathF.Cos(a), MathF.Sin(a)) * r;
        }
        return new Contour(pts, true);
    }
}
