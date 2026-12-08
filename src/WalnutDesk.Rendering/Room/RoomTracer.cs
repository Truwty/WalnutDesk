using System.Numerics;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Rendering.Materials;

namespace WalnutDesk.Rendering.Room;

/// <summary>
/// Draws the room: the walnut desk lit by one lamp, and the things that stand on it, with soft shadows, darkened corners where things meet the desk, and a map of
/// which thing is under every pixel. It follows a sight line through every pixel (not every frame: the picture is made once, kept, and made again only when the
/// screen or the settings change), working on the processor, in parallel, with no help from the graphics card.
/// </summary>
public sealed class RoomTracer
{
    private const float ObjectFill = 0.62f;
    private static readonly Vector3 FillDirection = Vector3.Normalize(new Vector3(0.18f, 0.55f, 0.82f));
    private static readonly (float X, float Y)[] SamplePattern = { (0.375f, 0.125f), (0.875f, 0.375f), (0.125f, 0.625f), (0.625f, 0.875f) };

    private readonly RoomScene _scene;
    private readonly RoomTextures _textures;
    private readonly RoomLook _look;
    private readonly RoomView _view;
    private readonly Vector3 _dir;
    private readonly Vector3 _toEye;
    private readonly float _yStart;
    private readonly float _footprint;
    private readonly float _invPpc;
    private readonly float _halfW;
    private readonly float _halfH;
    private readonly float _k;
    private readonly Vector3 _lampColor;
    private readonly float _lampPower;
    private readonly float _lampH2;
    private readonly Vector3 _ambient;
    private readonly float _shadowSharpness;
    private readonly float _woodFootprint;

    /// <summary>The size of a shadow's soft edge: how fast the light fades with the gap to what casts it (a bigger number is a sharper shadow). 0.6 gives 4.5.</summary>
    public static float SharpnessFor(float softness)
    {
        if (float.IsNaN(softness)) softness = 0.6f;
        return Math.Clamp(60f * MathF.Pow(0.075f, Math.Clamp(softness, 0f, 1f) / 0.6f), 1.2f, 60f);
    }

    public RoomTracer(RoomView view, RoomLook look, RoomTextures textures)
    {
        _view = view;
        _look = look;
        _textures = textures;
        _scene = RoomScene.Build(view, look);
        _k = view.Shear;
        var norm = MathF.Sqrt(1f + _k * _k);
        _dir = new Vector3(0f, -1f / norm, -_k / norm);
        _toEye = -_dir;
        _yStart = _scene.MaxHeight + 3f;
        _invPpc = 1f / view.PixelsPerCm;
        _footprint = _invPpc;
        _halfW = view.Width * 0.5f;
        _halfH = view.Height * 0.5f;
        var warm = Math.Clamp(look.LampWarmth, 0f, 1f);
        _lampColor = Vector3.Lerp(new Vector3(1.00f, 0.95f, 0.90f), new Vector3(1.00f, 0.76f, 0.48f), warm);
        _lampPower = 1.7f * Math.Clamp(look.LampIntensity, 0f, 3f);
        _lampH2 = _scene.Lamp.Y * _scene.Lamp.Y;
        _ambient = new Vector3(1.0f, 0.90f, 0.80f) * (0.085f * Math.Clamp(look.Ambient, 0f, 1f));
        _shadowSharpness = look.SoftShadows ? SharpnessFor(look.ShadowSoftness) : 60f;
        // the fibres of the wood are finer than 3 millimetres: asking for a coarser footprint leaves them out
        _woodFootprint = look.FineDetail ? _footprint : MathF.Max(_footprint, 0.3f);
    }

    public RoomView View => _view;

    /// <summary>Where the lamp is, for drawing things over the room that should be lit the same way.</summary>
    public RoomLighting Lighting
    {
        get
        {
            var l = _scene.Lamp;
            var away = new Vector2(_view.CenterX - l.X, _view.CenterZ - l.Z);
            if (away.LengthSquared() < 1e-4f) away = new Vector2(-1f, -1f);
            return new RoomLighting(l, Vector2.Normalize(away), l.Y);
        }
    }

    // ================================================================================================================ the whole picture

    /// <param name="cancel">Stops the drawing early (the call then throws <see cref="OperationCanceledException"/>): for a picture nobody wants any more.</param>
    /// <param name="maxThreads">How many processors may work on it at once; 0 or less lets it use them all. The desk leaves one free so that the machine stays responsive.</param>
    public RoomImage Render(CancellationToken cancel = default, int maxThreads = 0)
    {
        var w = _view.Width;
        var h = _view.Height;
        var picture = new PixelBuffer(w, h);
        var owners = new ushort[w * h];
        var options = new ParallelOptions { CancellationToken = cancel };
        if (maxThreads > 0) options.MaxDegreeOfParallelism = maxThreads;
        Parallel.For(0, h, options, y => RenderRow(y, 0, w, picture, owners));

        var bounds = new Dictionary<RoomObject, RectI>();
        var lo = new Dictionary<ushort, (int X, int Y)>();
        var hi = new Dictionary<ushort, (int X, int Y)>();
        for (var y = 0; y < h; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var id = owners[y * w + x];
                if (id == 0) continue;
                if (!lo.TryGetValue(id, out var a)) { lo[id] = (x, y); hi[id] = (x, y); continue; }
                var b = hi[id];
                lo[id] = (Math.Min(a.X, x), Math.Min(a.Y, y));
                hi[id] = (Math.Max(b.X, x), Math.Max(b.Y, y));
            }
        }
        foreach (var kv in lo) bounds[(RoomObject)kv.Key] = RectI.FromLtrb(kv.Value.X, kv.Value.Y, hi[kv.Key].X + 1, hi[kv.Key].Y + 1);

        var faces = new Dictionary<int, RectF>();
        foreach (var o in _scene.Objects)
            foreach (var d in o.Decals)
                faces[d.Slot] = d.OnScreen(_view);
        return new RoomImage(picture, owners, _view, bounds, faces, Lighting);
    }

    /// <summary>Draws a part of an already drawn room again, after a face picture (the console's clock, say) was replaced in the textures.</summary>
    public void Redraw(RoomImage image, RectI area)
    {
        area = area.Intersect(image.Picture.Bounds);
        if (area.IsEmpty) return;
        Parallel.For(area.Top, area.Bottom, y => RenderRow(y, area.Left, area.Right, image.Picture, image.Owners));
    }

    /// <summary>Draws again the part of the room that holds one face picture.</summary>
    public void RedrawFace(RoomImage image, int slot)
    {
        if (!image.Faces.TryGetValue(slot, out var r)) return;
        Redraw(image, r.Outer().Inflate(2));
    }

    // ================================================================================================================ rows and pixels

    private void RenderRow(int y, int x0, int x1, PixelBuffer picture, ushort[] owners)
    {
        var w = _view.Width;
        var objects = _scene.Objects;
        Span<ushort> own = stackalloc ushort[4];
        for (var x = x0; x < x1; x++)
        {
            var edge = false;
            if (_look.Antialias)
            {
                for (var i = 0; i < objects.Length; i++)
                {
                    var s = objects[i].Screen;
                    if (x >= s.Left && x < s.Right && y >= s.Top && y < s.Bottom) { edge = true; break; }
                }
            }

            Vector3 color;
            ushort owner;
            if (!edge)
            {
                color = Shade(x + 0.5f, y + 0.5f, out owner);
            }
            else
            {
                color = Vector3.Zero;
                for (var i = 0; i < 4; i++)
                {
                    var c = Shade(x + SamplePattern[i].X, y + SamplePattern[i].Y, out own[i]);
                    color += ToneMap(c);
                }
                color *= 0.25f;
                owner = Majority(own);
                picture.Pixels[y * w + x] = Pack(color, x, y);
                owners[y * w + x] = owner;
                continue;
            }
            picture.Pixels[y * w + x] = Pack(ToneMap(color), x, y);
            owners[y * w + x] = owner;
        }
    }

    private static ushort Majority(ReadOnlySpan<ushort> o)
    {
        var best = o[0];
        var bestCount = 0;
        for (var i = 0; i < o.Length; i++)
        {
            var n = 0;
            for (var j = 0; j < o.Length; j++) if (o[j] == o[i]) n++;
            if (n > bestCount) { bestCount = n; best = o[i]; }
        }
        return best;
    }

    private static Vector3 ToneMap(Vector3 c) => new(Shoulder(c.X), Shoulder(c.Y), Shoulder(c.Z));

    private static float Shoulder(float c)
    {
        if (c <= 0.82f) return c < 0f ? 0f : c;
        return 0.82f + 0.18f * (1f - MathF.Exp(-(c - 0.82f) / 0.18f));
    }

    private static uint Pack(Vector3 linear, int x, int y)
    {
        // a hair of noise before the last rounding keeps smooth dark gradients from showing steps
        var dither = (Noise.Cell(x, y, 3) + Noise.Cell(x, y, 5) - 1f) * (1f / 255f);
        var r = Math.Clamp(Srgb.EncodeFast(linear.X) + dither, 0f, 1f);
        var g = Math.Clamp(Srgb.EncodeFast(linear.Y) + dither, 0f, 1f);
        var b = Math.Clamp(Srgb.EncodeFast(linear.Z) + dither, 0f, 1f);
        return 0xFF000000u | ((uint)(r * 255f + 0.5f) << 16) | ((uint)(g * 255f + 0.5f) << 8) | (uint)(b * 255f + 0.5f);
    }

    // ================================================================================================================ one sight line

    private Vector3 Shade(float sx, float sy, out ushort owner)
    {
        var x = _view.CenterX + (sx - _halfW) * _invPpc;
        var z = _view.CenterZ + (sy - _halfH) * _invPpc;

        var objects = _scene.Objects;
        SceneObject? hitObject = null;
        var hitT = float.MaxValue;
        var origin = new Vector3(x, _yStart, z + _k * _yStart);
        for (var i = 0; i < objects.Length; i++)
        {
            var o = objects[i];
            var s = o.Screen;
            if (sx < s.Left || sx >= s.Right || sy < s.Top || sy >= s.Bottom) continue;
            if (!Slab(o, origin, out var t0, out var t1) || t0 >= hitT) continue;
            if (March(o, origin, t0, t1, out var t) && t < hitT) { hitT = t; hitObject = o; }
        }

        if (hitObject is null)
        {
            owner = (ushort)RoomObject.Desk;
            return ShadeDesk(x, z);
        }
        owner = (ushort)hitObject.Id;
        return ShadeObject(hitObject, origin + _dir * hitT);
    }

    /// <summary>Where the sight line enters and leaves the box that holds an object, as distances along the line.</summary>
    private bool Slab(SceneObject o, Vector3 origin, out float tEnter, out float tExit)
    {
        tEnter = 0f;
        tExit = float.MaxValue;
        if (origin.X < o.Min.X || origin.X > o.Max.X) return false;
        if (!Axis(origin.Y, _dir.Y, o.Min.Y, o.Max.Y, ref tEnter, ref tExit)) return false;
        if (!Axis(origin.Z, _dir.Z, o.Min.Z, o.Max.Z, ref tEnter, ref tExit)) return false;
        return tEnter <= tExit;
    }

    private static bool Axis(float o, float d, float lo, float hi, ref float tEnter, ref float tExit)
    {
        if (MathF.Abs(d) < 1e-6f) return o >= lo && o <= hi;
        var a = (lo - o) / d;
        var b = (hi - o) / d;
        if (a > b) (a, b) = (b, a);
        if (a > tEnter) tEnter = a;
        if (b < tExit) tExit = b;
        return tEnter <= tExit;
    }

    private bool March(SceneObject o, Vector3 origin, float tEnter, float tExit, out float tHit)
    {
        var t = MathF.Max(tEnter, 0f);
        var d = 1f;
        for (var i = 0; i < 96; i++)
        {
            d = o.Distance(origin + _dir * t);
            if (d < 0.0025f) { tHit = t; return true; }
            t += d;
            if (t > tExit + 0.05f) break;
        }
        // a sight line that skims along a side face creeps forward in tiny steps: if it was still touching when it ran out of steps, count it as a hit
        if (d < 0.04f && t <= tExit + 0.1f) { tHit = t; return true; }
        tHit = 0f;
        return false;
    }

    // ================================================================================================================ light and shadow

    private float SceneDistance(Vector3 p)
    {
        var d = 1000f;
        var objects = _scene.Objects;
        for (var i = 0; i < objects.Length; i++)
        {
            var o = objects[i];
            var b = o.BoxDistance(p);
            var di = b > 2.5f ? b : o.Distance(p);
            if (di < d) d = di;
        }
        return d;
    }

    /// <summary>How much of the lamp reaches a point: 1 in the open, 0 in the shadow of something, in between at the soft edge of a shadow.</summary>
    private float Shadow(Vector3 p, Vector3 toLamp, float distance, int steps)
    {
        // do the careful walk only when the way to the lamp passes close to something
        var objects = _scene.Objects;
        var near = false;
        for (var i = 0; i < objects.Length && !near; i++) near = PassesNear(objects[i], p, toLamp, distance, 3.2f);
        if (!near) return 1f;

        var res = 1f;
        var t = 0.05f;
        var limit = MathF.Min(distance, 140f);
        for (var i = 0; i < steps && t < limit; i++)
        {
            var h = SceneDistance(p + toLamp * t);
            if (h < 0.002f) return 0f;
            res = MathF.Min(res, _shadowSharpness * h / t);
            t += MathF.Max(h, 0.06f);
        }
        if (res >= 1f) return 1f;
        res = MathF.Max(res, 0f);
        return res * res * (3f - 2f * res);
    }

    private static bool PassesNear(SceneObject o, Vector3 p, Vector3 d, float length, float margin)
    {
        var tMin = 0f;
        var tMax = length;
        return SlabInflated(p.X, d.X, o.Min.X - margin, o.Max.X + margin, ref tMin, ref tMax)
            && SlabInflated(p.Y, d.Y, o.Min.Y - margin, o.Max.Y + margin, ref tMin, ref tMax)
            && SlabInflated(p.Z, d.Z, o.Min.Z - margin, o.Max.Z + margin, ref tMin, ref tMax);
    }

    private static bool SlabInflated(float o, float d, float lo, float hi, ref float tMin, ref float tMax)
    {
        if (MathF.Abs(d) < 1e-6f) return o >= lo && o <= hi;
        var a = (lo - o) / d;
        var b = (hi - o) / d;
        if (a > b) (a, b) = (b, a);
        if (a > tMin) tMin = a;
        if (b < tMax) tMax = b;
        return tMin <= tMax;
    }

    /// <summary>How open the space just above a surface is: darker in the corner where something meets the desk.</summary>
    private float Occlusion(Vector3 p, Vector3 n)
    {
        var objects = _scene.Objects;
        var near = false;
        for (var i = 0; i < objects.Length && !near; i++) near = objects[i].BoxDistance(p) < 3.5f;
        if (!near) return 1f;
        var occ = 0f;
        var weight = 1f;
        var total = 0f;
        Span<float> hs = stackalloc float[] { 0.15f, 0.5f, 1.1f, 2.0f };
        for (var i = 0; i < hs.Length; i++)
        {
            var d = SceneDistance(p + n * hs[i]);
            occ += weight * MathF.Max(hs[i] - d, 0f) / hs[i];
            total += weight;
            weight *= 0.7f;
        }
        return 1f - 0.8f * Math.Clamp(occ / total, 0f, 1f);
    }

    // ================================================================================================================ the desk

    private Vector3 ShadeDesk(float x, float z)
    {
        var s = _scene.Wood.Sample(x, z, _woodFootprint);
        var p = new Vector3(x, 0f, z);
        var toLamp = _scene.Lamp - p;
        var d2 = toLamp.LengthSquared();
        var distance = MathF.Sqrt(d2);
        var l = toLamp / distance;
        var irradiance = _lampPower * (_lampH2 / d2) * l.Y;

        var shadow = Shadow(p + new Vector3(0f, 0.02f, 0f), l, distance, _look.ShadowSteps);
        var ao = Occlusion(p, Vector3.UnitY);

        var lit = 0.12f + 0.88f * shadow;                       // light bounced off the lampshade and the walls reaches into shadows
        var light = _lampColor * (irradiance * lit * (0.5f + 0.5f * ao)) + _ambient * ao;
        var color = s.Albedo * light * s.Occlusion;

        // a faint sheen of varnish
        var h = Vector3.Normalize(l + _toEye);
        var sheen = MathF.Pow(MathF.Max(h.Y, 0f), 14f) * s.Gloss * 0.07f;
        color += _lampColor * (sheen * irradiance * shadow);
        return color;
    }

    // ================================================================================================================ the objects

    private Vector3 ShadeObject(SceneObject o, Vector3 p)
    {
        o.Nearest(p, out var mat, out var n);
        var info = Mats.Table[(int)mat];
        var albedo = info.Albedo;
        var shininess = info.Shininess;
        var specular = info.Specular;
        var metal = info.Metal;
        var emission = Vector3.Zero;

        if (mat == Mat.DrawerWood)
        {
            // the grain of a drawer front runs along it, across the grain of the desk top
            var w = _scene.Wood.Sample(p.Z * 1.2f + 11f, p.X * 0.9f, _woodFootprint);
            albedo = w.Albedo * 0.36f;
        }

        var decals = o.Decals;
        for (var i = 0; i < decals.Length; i++)
        {
            var dc = decals[i];
            float u, v;
            if (dc.Plane == DecalPlane.FrontZ)
            {
                if (n.Z < 0.85f || MathF.Abs(p.Z - dc.Coord) > 0.07f) continue;
                if (p.X < dc.A0 || p.X >= dc.A1 || p.Y < dc.B0 || p.Y >= dc.B1) continue;
                u = (p.X - dc.A0) / (dc.A1 - dc.A0);
                v = (dc.B1 - p.Y) / (dc.B1 - dc.B0);
            }
            else
            {
                if (n.Y < 0.85f || MathF.Abs(p.Y - dc.Coord) > 0.07f) continue;
                if (p.X < dc.A0 || p.X >= dc.A1 || p.Z < dc.B0 || p.Z >= dc.B1) continue;
                u = (p.X - dc.A0) / (dc.A1 - dc.A0);
                v = (p.Z - dc.B0) / (dc.B1 - dc.B0);
            }
            if (!_textures.TryGet(dc.Slot, out var tex)) continue;
            var t = tex.Sample(u, v);
            var a = t.W;
            if (a <= 0f) continue;
            var pic = new Vector3(t.X, t.Y, t.Z);
            albedo = albedo * (1f - a) + pic;
            if (dc.Material is { } dm)
            {
                var di = Mats.Table[(int)dm];
                shininess += (di.Shininess - shininess) * a;
                specular += (di.Specular - specular) * a;
                metal += (di.Metal - metal) * a;
            }
            if (tex.Glows) emission += pic * tex.GlowStrength;
        }

        var toLamp = _scene.Lamp - p;
        var d2 = toLamp.LengthSquared();
        var distance = MathF.Sqrt(d2);
        var l = toLamp / distance;
        var ndl = MathF.Max(Vector3.Dot(n, l), 0f);
        var irradiance = _lampPower * (_lampH2 / d2) * ndl;
        var shadow = ndl > 0f ? Shadow(p + n * 0.03f, l, distance, Math.Min(_look.ShadowSteps, 16)) : 0f;
        var ao = Occlusion(p + n * 0.01f, n);

        var fill = ObjectFill * MathF.Max(Vector3.Dot(n, FillDirection), 0f) * _lampPower * 0.6f;
        var ambient = _ambient * (0.6f + 0.4f * n.Y) * ao;
        var light = _lampColor * (irradiance * shadow) + new Vector3(1.0f, 0.94f, 0.86f) * (fill * ao) + ambient;
        var color = albedo * light;

        // the shine along a rounded edge or on a brass face
        var hv = Vector3.Normalize(l + _toEye);
        var nh = MathF.Max(Vector3.Dot(n, hv), 0f);
        var shine = ndl > 0f ? MathF.Pow(nh, shininess) * specular * irradiance * shadow : 0f;
        var tint = Vector3.One;
        if (metal > 0f)
        {
            var peak = MathF.Max(albedo.X, MathF.Max(albedo.Y, MathF.Max(albedo.Z, 1e-3f)));
            tint = Vector3.Lerp(Vector3.One, albedo / peak, metal);
        }
        color += _lampColor * tint * (shine * 1.6f);

        // and the fill from the room catches the same edges
        var hf = Vector3.Normalize(FillDirection + _toEye);
        var nhf = MathF.Max(Vector3.Dot(n, hf), 0f);
        color += new Vector3(1.0f, 0.94f, 0.86f) * tint * (MathF.Pow(nhf, shininess) * specular * fill * 0.5f);

        return color + emission;
    }
}
