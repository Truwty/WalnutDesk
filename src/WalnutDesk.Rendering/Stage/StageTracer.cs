using System.Numerics;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Rendering.Materials;
using WalnutDesk.Rendering.Room;

namespace WalnutDesk.Rendering.Stage;

/// <summary>A drawn scene: the picture (with a see-through background, and the soft shadows the furniture throws on the desk), and which body is under each pixel.</summary>
public sealed class StageImage
{
    internal StageImage(PixelBuffer picture, ushort[] owners, StageCamera camera, IReadOnlyDictionary<int, RectI> bounds)
    {
        Picture = picture;
        Owners = owners;
        Camera = camera;
        Bounds = bounds;
    }

    public PixelBuffer Picture { get; }
    /// <summary>For every pixel the <see cref="StageBody.Id"/> of the body seen there, 0 for none.</summary>
    public ushort[] Owners { get; }
    public StageCamera Camera { get; }
    public IReadOnlyDictionary<int, RectI> Bounds { get; }
    public int Width => Picture.Width;
    public int Height => Picture.Height;

    public int BodyAt(int x, int y) => x < 0 || y < 0 || x >= Width || y >= Height ? 0 : Owners[y * Width + x];
}

/// <summary>
/// Draws a <see cref="StageScene"/>: a sight line from the eye through every pixel is walked through the shapes (sphere tracing), and what it meets is lit by one warm
/// lamp with soft shadows, a gentle fill from the front, the glow of the room and a darkening wherever two things meet. Metals mirror a made-up room. Glass lets the
/// sight line go on through. It runs on the processor, in parallel, with no help from the graphics card, and the picture is made once and kept.
/// </summary>
public sealed class StageTracer
{
    private sealed class Compiled
    {
        public int Id;
        public string Name = string.Empty;
        public StagePart[] Adds = Array.Empty<StagePart>();
        public StagePart[] Carves = Array.Empty<StagePart>();
        public StageDecal[] Decals = Array.Empty<StageDecal>();
        public Vector3[] DecalNormals = Array.Empty<Vector3>();
        public Vector3 Min, Max;
        public bool Glass;
    }

    private readonly struct Sample
    {
        public Sample(Vector3 colour, float alpha, ushort owner, float depth)
        {
            Colour = colour;
            Alpha = alpha;
            Owner = owner;
            Depth = depth;
        }
        public readonly Vector3 Colour;       // linear light, already multiplied by Alpha
        public readonly float Alpha;
        public readonly ushort Owner;
        public readonly float Depth;
    }

    private const int MaxNear = 56;

    private readonly StageScene _scene;
    private readonly StageLook _look;
    private readonly StageCamera _camera;
    private readonly Compiled[] _bodies;
    private readonly StageMaterial[] _mats;
    private readonly WoodMaterial _wood;
    private readonly float _upc;
    private readonly float _sharp;
    private readonly Vector3 _fillDir;
    private readonly Vector3 _keyColour;
    private readonly float _keyNorm;
    private readonly Vector3 _keyDirFromCentre;
    private readonly Vector3 _ambientColour = new(1.00f, 0.88f, 0.74f);

    public StageTracer(StageScene scene)
    {
        _scene = scene;
        _look = scene.Look;
        _camera = scene.Camera;
        _upc = Math.Max(0.5f, _look.UnitsPerCm);
        _sharp = RoomTracer.SharpnessFor(_look.ShadowSoftness);
        _fillDir = Vector3.Normalize(_look.FillDirection);
        _keyColour = _look.KeyColor;
        var centre = new Vector3(_camera.Width * 0.5f, _camera.Height * 0.5f, 0f);
        var toKey = _look.KeyPosition - centre;
        _keyNorm = Math.Max(1f, toKey.LengthSquared());
        _keyDirFromCentre = Vector3.Normalize(toKey);
        _mats = scene.Materials.ToArray();
        _wood = new WoodMaterial(_look.Seed + 7, 14f, 200f, _look.WoodTone, _look.Grain, false);

        var list = new List<Compiled>();
        foreach (var b in scene.Bodies)
        {
            if (b.Hidden || b.Adds.Count == 0) continue;
            var c = new Compiled { Id = b.Id, Name = b.Name, Adds = b.Adds.ToArray(), Carves = b.Carves.ToArray(), Decals = b.Decals.ToArray() };
            var lo = new Vector3(float.MaxValue);
            var hi = new Vector3(float.MinValue);
            foreach (var a in c.Adds)
            {
                lo = Vector3.Min(lo, a.Min);
                hi = Vector3.Max(hi, a.Max);
                if (_mats[a.Material].Alpha < 0.999f) c.Glass = true;
            }
            var margin = new Vector3(0.05f * _upc);
            c.Min = lo - margin;
            c.Max = hi + margin;
            c.DecalNormals = c.Decals.Select(d => d.Normal).ToArray();
            list.Add(c);
        }
        _bodies = list.ToArray();
    }

    // ================================================================================================================ the whole picture

    /// <param name="cancel">Stops the drawing early (the call then throws <see cref="OperationCanceledException"/>).</param>
    /// <param name="maxThreads">How many processors may work on it at once; 0 or less lets it use them all.</param>
    public StageImage Render(CancellationToken cancel = default, int maxThreads = 0)
    {
        var w = _camera.Width;
        var h = _camera.Height;
        var samples = new Sample[w * h];
        var options = new ParallelOptions { CancellationToken = cancel };
        if (maxThreads > 0) options.MaxDegreeOfParallelism = maxThreads;
        Parallel.For(0, h, options, y =>
        {
            for (var x = 0; x < w; x++) samples[y * w + x] = Trace(x + 0.5f, y + 0.5f);
        });

        var picture = new PixelBuffer(w, h);
        var owners = new ushort[w * h];
        var antialias = _look.Antialias;
        Parallel.For(0, h, options, y =>
        {
            for (var x = 0; x < w; x++)
            {
                var i = y * w + x;
                var s = samples[i];
                var colour = s.Colour;
                var alpha = s.Alpha;
                if (antialias && NeedsMore(samples, w, h, x, y))
                {
                    var n = 1f;
                    foreach (var (ox, oy) in Offsets)
                    {
                        var e = Trace(x + 0.5f + ox, y + 0.5f + oy);
                        colour += e.Colour;
                        alpha += e.Alpha;
                        n += 1f;
                    }
                    colour /= n;
                    alpha /= n;
                }
                owners[i] = s.Owner;
                picture.Pixels[i] = Pack(colour, alpha, x, y);
            }
        });

        var lo = new Dictionary<int, (int X, int Y)>();
        var hi = new Dictionary<int, (int X, int Y)>();
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                int id = owners[y * w + x];
                if (id == 0) continue;
                if (!lo.TryGetValue(id, out var a)) { lo[id] = (x, y); hi[id] = (x, y); continue; }
                var b = hi[id];
                lo[id] = (Math.Min(a.X, x), Math.Min(a.Y, y));
                hi[id] = (Math.Max(b.X, x), Math.Max(b.Y, y));
            }
        }
        var bounds = new Dictionary<int, RectI>();
        foreach (var kv in lo) bounds[kv.Key] = RectI.FromLtrb(kv.Value.X, kv.Value.Y, hi[kv.Key].X + 1, hi[kv.Key].Y + 1);
        return new StageImage(picture, owners, _camera, bounds);
    }

    private static readonly (float X, float Y)[] Offsets = { (-0.27f, -0.27f), (0.27f, -0.27f), (-0.27f, 0.27f), (0.27f, 0.27f) };

    private static bool NeedsMore(Sample[] s, int w, int h, int x, int y)
    {
        var c = s[y * w + x];
        if (x + 1 < w && Differs(c, s[y * w + x + 1])) return true;
        if (y + 1 < h && Differs(c, s[(y + 1) * w + x])) return true;
        if (x > 0 && Differs(c, s[y * w + x - 1])) return true;
        if (y > 0 && Differs(c, s[(y - 1) * w + x])) return true;
        return false;
    }

    private static bool Differs(Sample a, Sample b)
    {
        if (a.Owner != b.Owner) return true;
        if (MathF.Abs(a.Alpha - b.Alpha) > 0.15f) return true;
        if (a.Alpha > 0.5f && MathF.Abs(a.Depth - b.Depth) > 0.02f * a.Depth + 1.5f) return true;
        var la = a.Colour.X + a.Colour.Y + a.Colour.Z;
        var lb = b.Colour.X + b.Colour.Y + b.Colour.Z;
        return MathF.Abs(la - lb) > 0.22f * (0.5f + MathF.Min(la, lb));
    }

    private static Vector3 ToneMap(Vector3 c) => new(Shoulder(c.X), Shoulder(c.Y), Shoulder(c.Z));

    private static float Shoulder(float c)
    {
        if (c <= 0.82f) return c < 0f ? 0f : c;
        return 0.82f + 0.18f * (1f - MathF.Exp(-(c - 0.82f) / 0.18f));
    }

    private static uint Pack(Vector3 premultiplied, float alpha, int x, int y)
    {
        alpha = Math.Clamp(alpha, 0f, 1f);
        if (alpha < 0.002f) return 0u;
        var straight = ToneMap(premultiplied / alpha);
        var dither = (Noise.Cell(x, y, 3) + Noise.Cell(x, y, 5) - 1f) * (1f / 255f);
        var r = Math.Clamp(Srgb.EncodeFast(straight.X) + dither, 0f, 1f) * alpha;
        var g = Math.Clamp(Srgb.EncodeFast(straight.Y) + dither, 0f, 1f) * alpha;
        var b = Math.Clamp(Srgb.EncodeFast(straight.Z) + dither, 0f, 1f) * alpha;
        return ((uint)(alpha * 255f + 0.5f) << 24) | ((uint)(r * 255f + 0.5f) << 16) | ((uint)(g * 255f + 0.5f) << 8) | (uint)(b * 255f + 0.5f);
    }

    // ================================================================================================================ one sight line

    private Sample Trace(float px, float py)
    {
        var rd = _camera.Direction(px, py);
        var ro = _camera.Eye;
        var colour = Vector3.Zero;
        var weight = 1f;
        ushort owner = 0;
        var depth = 0f;
        var skip = -1;
        var first = true;
        for (var layer = 0; layer < 4; layer++)
        {
            if (!Nearest(ro, rd, skip, out var index, out var t))
            {
                // nothing more: the desk, which is not drawn, but takes the shadows
                var floor = FloorShadow(ro, rd, out var ft);
                if (floor > 0f)
                {
                    // the shadow is a dark, warm brown, never pure black
                    colour += weight * floor * new Vector3(0.012f, 0.006f, 0.003f);
                    weight *= 1f - floor;
                    if (first) depth = ft;
                }
                break;
            }
            var body = _bodies[index];
            var p = ro + rd * t;
            var c = ShadeBody(body, p, rd, out var alpha);
            if (first) { owner = (ushort)body.Id; depth = t; first = false; }
            colour += weight * alpha * c;
            weight *= 1f - alpha;
            if (weight < 0.02f) { weight = 0f; break; }
            skip = index;
            ro = p + rd * (0.04f * _upc);
        }
        return new Sample(colour, 1f - weight, owner, depth);
    }

    private bool Nearest(Vector3 ro, Vector3 rd, int skip, out int index, out float tHit)
    {
        index = -1;
        tHit = float.MaxValue;
        var inv = new Vector3(Reciprocal(rd.X), Reciprocal(rd.Y), Reciprocal(rd.Z));
        for (var i = 0; i < _bodies.Length; i++)
        {
            if (i == skip) continue;
            var b = _bodies[i];
            if (!Slab(b.Min, b.Max, ro, inv, out var t0, out var t1) || t0 >= tHit) continue;
            if (March(b, ro, rd, t0, t1, out var t) && t < tHit) { tHit = t; index = i; }
        }
        return index >= 0;
    }

    private static float Reciprocal(float v) => MathF.Abs(v) < 1e-8f ? (v < 0f ? -1e8f : 1e8f) : 1f / v;

    private static bool Slab(Vector3 min, Vector3 max, Vector3 o, Vector3 inv, out float tEnter, out float tExit)
    {
        var a = (min - o) * inv;
        var b = (max - o) * inv;
        var lo = Vector3.Min(a, b);
        var hi = Vector3.Max(a, b);
        tEnter = MathF.Max(0f, MathF.Max(lo.X, MathF.Max(lo.Y, lo.Z)));
        tExit = MathF.Min(hi.X, MathF.Min(hi.Y, hi.Z));
        return tEnter <= tExit;
    }

    private bool March(Compiled b, Vector3 ro, Vector3 rd, float tEnter, float tExit, out float tHit)
    {
        var t = tEnter;
        var d = 1f;
        for (var i = 0; i < 110; i++)
        {
            d = BodyDistance(b, ro + rd * t);
            if (d < 0.006f * _upc + 0.0002f * t) { tHit = t; return true; }
            t += d * 0.92f;
            if (t > tExit + 0.1f * _upc) break;
        }
        // a sight line skimming a side creeps forward in tiny steps: if it was still touching when the steps ran out, it counts
        if (d < 0.05f * _upc && t <= tExit + 0.2f * _upc) { tHit = t; return true; }
        tHit = 0f;
        return false;
    }

    private static float BodyDistance(Compiled b, Vector3 p)
    {
        var d = float.MaxValue;
        var adds = b.Adds;
        for (var i = 0; i < adds.Length; i++)
        {
            var di = adds[i].Distance(p);
            if (di < d) d = di;
        }
        var carves = b.Carves;
        for (var i = 0; i < carves.Length; i++)
        {
            var dc = -carves[i].Distance(p);
            if (dc > d) d = dc;
        }
        return d;
    }

    private static float BoxDistance(Compiled b, Vector3 p)
    {
        var dx = MathF.Max(MathF.Max(b.Min.X - p.X, p.X - b.Max.X), 0f);
        var dy = MathF.Max(MathF.Max(b.Min.Y - p.Y, p.Y - b.Max.Y), 0f);
        var dz = MathF.Max(MathF.Max(b.Min.Z - p.Z, p.Z - b.Max.Z), 0f);
        return MathF.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    private Vector3 NormalOf(Compiled b, Vector3 p)
    {
        var e = 0.05f * _upc;
        var dx = BodyDistance(b, p + new Vector3(e, 0, 0)) - BodyDistance(b, p - new Vector3(e, 0, 0));
        var dy = BodyDistance(b, p + new Vector3(0, e, 0)) - BodyDistance(b, p - new Vector3(0, e, 0));
        var dz = BodyDistance(b, p + new Vector3(0, 0, e)) - BodyDistance(b, p - new Vector3(0, 0, e));
        var n = new Vector3(dx, dy, dz);
        var l = n.Length();
        return l < 1e-6f ? Vector3.UnitZ : n / l;
    }

    // ================================================================================================================ light and shadow

    private int Near(Vector3 p, float radius, Span<int> list)
    {
        var n = 0;
        for (var i = 0; i < _bodies.Length && n < list.Length; i++)
            if (BoxDistance(_bodies[i], p) < radius) list[n++] = i;
        return n;
    }

    private int NearSegment(Vector3 p, Vector3 dir, float length, float margin, Span<int> list)
    {
        var n = 0;
        var inv = new Vector3(Reciprocal(dir.X), Reciprocal(dir.Y), Reciprocal(dir.Z));
        var m = new Vector3(margin);
        for (var i = 0; i < _bodies.Length && n < list.Length; i++)
        {
            var b = _bodies[i];
            if (Slab(b.Min - m, b.Max + m, p, inv, out var t0, out var t1) && t0 <= length && t1 >= 0f) list[n++] = i;
        }
        return n;
    }

    private float SceneDistance(Vector3 p, ReadOnlySpan<int> near)
    {
        var d = 1e6f;
        for (var k = 0; k < near.Length; k++)
        {
            var b = _bodies[near[k]];
            var bd = BoxDistance(b, p);
            var di = bd > 2.5f * _upc ? bd : BodyDistance(b, p);
            if (di < d) d = di;
        }
        return d;
    }

    /// <summary>How much of the lamp reaches a point: 1 in the open, 0 in shadow, in between at the soft edge of a shadow.</summary>
    private float Shadow(Vector3 p, Vector3 toLamp, float distance)
    {
        Span<int> near = stackalloc int[MaxNear];
        var count = NearSegment(p, toLamp, MathF.Min(distance, 200f * _upc), 3.4f * _upc, near);
        if (count == 0) return 1f;
        var list = near[..count];
        var res = 1f;
        var t = 0.05f * _upc;
        var limit = MathF.Min(distance, 220f * _upc);
        for (var i = 0; i < _look.ShadowSteps && t < limit; i++)
        {
            var h = SceneDistance(p + toLamp * t, list);
            if (h < 0.004f * _upc) return 0f;
            res = MathF.Min(res, _sharp * h / t);
            t += MathF.Max(h, 0.07f * _upc);
        }
        if (res >= 1f) return 1f;
        res = MathF.Max(res, 0f);
        return res * res * (3f - 2f * res);
    }

    private float Occlusion(Vector3 p, Vector3 n)
    {
        Span<int> near = stackalloc int[MaxNear];
        var count = Near(p, 3.6f * _upc, near);
        if (count == 0) return 1f;
        var list = near[..count];
        var occ = 0f;
        var weight = 1f;
        var total = 0f;
        Span<float> hs = stackalloc float[] { 0.15f, 0.5f, 1.1f, 2.0f };
        for (var i = 0; i < hs.Length; i++)
        {
            var hh = hs[i] * _upc;
            var d = SceneDistance(p + n * hh, list);
            occ += weight * MathF.Max(hh - d, 0f) / hh;
            total += weight;
            weight *= 0.7f;
        }
        return 1f - 0.82f * Math.Clamp(occ / total, 0f, 1f);
    }

    private float FloorShadow(Vector3 ro, Vector3 rd, out float t)
    {
        t = 0f;
        if (float.IsNaN(_look.FloorY) || rd.Y > -1e-4f) return 0f;
        t = (_look.FloorY - ro.Y) / rd.Y;
        if (t <= 0f) return 0f;
        var p = ro + rd * t;
        var toKey = _look.KeyPosition - p;
        var dist = toKey.Length();
        var l = toKey / dist;
        var up = new Vector3(0f, 1f, 0f);
        var lit = Shadow(p + up * (0.03f * _upc), l, dist);
        var ao = Occlusion(p + up * (0.02f * _upc), up);
        var dark = (1f - lit) * 0.82f + (1f - ao) * 0.6f;
        return Math.Clamp(dark * _look.FloorShadow, 0f, 0.92f);
    }

    private Vector3 Environment(Vector3 r)
    {
        var up = Math.Clamp(r.Y * 0.5f + 0.5f, 0f, 1f);
        var c = Vector3.Lerp(new Vector3(0.020f, 0.013f, 0.009f), new Vector3(0.34f, 0.25f, 0.17f), up * up);
        var lobe = MathF.Max(Vector3.Dot(r, _keyDirFromCentre), 0f);
        c += _keyColour * (MathF.Pow(lobe, 18f) * 0.8f);
        var side = MathF.Max(Vector3.Dot(r, _fillDir), 0f);
        c += _look.FillColor * (MathF.Pow(side, 6f) * 0.12f);
        return c;
    }

    // ================================================================================================================ surfaces

    private Vector3 ShadeBody(Compiled body, Vector3 p, Vector3 rd, out float alpha)
    {
        // the nearest of the solids is what the surface is made of
        var best = 0;
        var bestD = float.MaxValue;
        for (var i = 0; i < body.Adds.Length; i++)
        {
            var di = body.Adds[i].Distance(p);
            if (di < bestD) { bestD = di; best = i; }
        }
        var mat = _mats[body.Adds[best].Material];
        var n = NormalOf(body, p);
        var albedo = mat.Albedo;
        var specular = mat.Specular;
        var shininess = mat.Shininess;
        var metal = mat.Metal;
        var reflect = mat.Reflect;
        var emission = mat.Emission;
        alpha = mat.Alpha;

        Pattern(mat, p, ref n, ref albedo, ref specular);

        for (var i = 0; i < body.Decals.Length; i++)
        {
            var dc = body.Decals[i];
            var normal = body.DecalNormals[i];
            if (Vector3.Dot(n, normal) < 0.8f) continue;
            var rel = p - dc.Origin;
            if (MathF.Abs(Vector3.Dot(rel, normal)) > dc.Reach) continue;
            var u = Vector3.Dot(rel, dc.U) / dc.Width;
            var v = Vector3.Dot(rel, dc.V) / dc.Height;
            if (u < 0f || u >= 1f || v < 0f || v >= 1f) continue;
            var tex = dc.Texture.Sample(u, v);
            var a = tex.W;
            if (a <= 0f) continue;
            var pic = new Vector3(tex.X, tex.Y, tex.Z);
            albedo = albedo * (1f - a) + pic;
            if (dc.Material is { } dm)
            {
                var m2 = _mats[dm];
                specular += (m2.Specular - specular) * a;
                shininess += (m2.Shininess - shininess) * a;
                metal += (m2.Metal - metal) * a;
                reflect += (m2.Reflect - reflect) * a;
            }
            if (dc.Texture.Glows) emission += pic * dc.Texture.GlowStrength;
        }

        var v3 = -rd;
        var toKey = _look.KeyPosition - p;
        var d2 = MathF.Max(toKey.LengthSquared(), 1f);
        var dist = MathF.Sqrt(d2);
        var l = toKey / dist;
        var ndl = MathF.Max(Vector3.Dot(n, l), 0f);
        var irradiance = _look.KeyPower * (_keyNorm / d2) * ndl;
        var shadow = ndl > 0f ? Shadow(p + n * (0.04f * _upc), l, dist) : 0f;
        var ao = Occlusion(p + n * (0.02f * _upc), n);

        var fill = _look.FillPower * MathF.Max(Vector3.Dot(n, _fillDir), 0f);
        var ambient = _look.Ambient * (0.62f + 0.38f * n.Y);
        var diffuse = albedo * (_keyColour * (irradiance * shadow) + _look.FillColor * (fill * ao) + _ambientColour * (ambient * ao));

        var tint = Vector3.One;
        if (metal > 0f)
        {
            var peak = MathF.Max(albedo.X, MathF.Max(albedo.Y, MathF.Max(albedo.Z, 1e-3f)));
            tint = Vector3.Lerp(Vector3.One, albedo / peak, metal);
        }
        var hv = Vector3.Normalize(l + v3);
        var nh = MathF.Max(Vector3.Dot(n, hv), 0f);
        var shine = ndl > 0f ? MathF.Pow(nh, shininess) * specular * irradiance * shadow : 0f;
        var hf = Vector3.Normalize(_fillDir + v3);
        var shineFill = MathF.Pow(MathF.Max(Vector3.Dot(n, hf), 0f), shininess) * specular * fill * 0.5f;
        var spec = _keyColour * tint * (shine * 1.5f) + _look.FillColor * tint * shineFill;

        var mirror = reflect + metal * 0.55f;
        var refl = Vector3.Zero;
        if (mirror > 0.001f)
        {
            var facing = MathF.Max(Vector3.Dot(n, v3), 0f);
            var fresnel = 0.25f + 0.75f * MathF.Pow(1f - facing, 3f);
            var r = rd - 2f * Vector3.Dot(rd, n) * n;
            refl = Environment(r) * tint * (mirror * (0.45f + 0.55f * fresnel) * (0.35f + 0.65f * ao));
        }

        if (alpha < 0.999f)
        {
            // glass adds only what it reflects and the glint on it (light, not colour); the rest of the sight line goes on through
            var glint = spec + refl + diffuse * 0.25f;
            var cover = Math.Clamp(alpha + (1f - alpha) * MathF.Min(1f, (glint.X + glint.Y + glint.Z) * 0.35f), Math.Max(alpha, 0.02f), 0.97f);
            alpha = cover;
            return glint / cover;
        }
        return diffuse + spec + refl + emission;
    }

    private void Pattern(StageMaterial m, Vector3 p, ref Vector3 n, ref Vector3 albedo, ref float specular)
    {
        if (m.Pattern == StagePattern.None) return;
        var size = MathF.Max(0.2f, m.PatternSize);
        float along, across;
        Vector3 axisVec;
        switch (m.PatternAxis)
        {
            case StageAxis.X:
                along = p.X; across = MathF.Abs(n.Y) > MathF.Abs(n.Z) ? p.Z : p.Y; axisVec = Vector3.UnitX; break;
            case StageAxis.Z:
                along = p.Z; across = MathF.Abs(n.X) > MathF.Abs(n.Y) ? p.Y : p.X; axisVec = Vector3.UnitZ; break;
            default:
                along = p.Y; across = MathF.Abs(n.X) > MathF.Abs(n.Z) ? p.Z : p.X; axisVec = Vector3.UnitY; break;
        }
        switch (m.Pattern)
        {
            case StagePattern.Wood:
            {
                var s = _wood.Sample(across / _upc, along / _upc, 1f / _upc);
                albedo = s.Albedo * m.Albedo * 1.0f;
                specular = m.Specular * (0.5f + s.Gloss);
                break;
            }
            case StagePattern.Brushed:
            {
                var streak = Noise.Value(across / (size * 0.08f), along / (size * 9f), m.Seed) - 0.5f;
                var fine = Noise.Cell((int)MathF.Floor(across * 2.2f), 0, m.Seed + 5) - 0.5f;
                albedo *= 1f + (streak * 0.5f + fine * 0.5f) * m.PatternStrength;
                break;
            }
            case StagePattern.Grain:
            {
                var g = Noise.Fbm(across / size, along / size, 3, m.Seed) - 0.5f;
                albedo *= 1f + g * m.PatternStrength;
                break;
            }
            case StagePattern.Felt:
            {
                var g = Noise.Fbm(p.X / size + p.Z * 0.31f / size, p.Y / size + p.Z * 0.17f / size, 3, m.Seed) - 0.5f;
                var fine = Noise.Cell((int)MathF.Floor(p.X * 1.7f), (int)MathF.Floor((p.Y + p.Z) * 1.7f), m.Seed + 11) - 0.5f;
                albedo *= 1f + g * m.PatternStrength * 0.8f + fine * m.PatternStrength * 0.5f;
                specular *= 0.4f;
                break;
            }
            case StagePattern.Ridges:
            {
                var ph = along / size * (2f * MathF.PI);
                var s = MathF.Sin(ph);
                var c = MathF.Cos(ph);
                n = Vector3.Normalize(n + axisVec * (s * m.PatternStrength * 0.9f));
                var fibre = Noise.Fbm(across / (size * 1.6f), along / (size * 40f), 3, m.Seed) - 0.5f;
                albedo *= (1f - 0.16f * (0.5f - 0.5f * c) * m.PatternStrength * 2f) * (1f + fibre * 0.55f);
                break;
            }
            case StagePattern.Paper:
            {
                var g = Noise.Fbm(across / size, along / size, 2, m.Seed) - 0.5f;
                albedo *= 1f + g * m.PatternStrength * 0.25f;
                break;
            }
        }
    }
}
