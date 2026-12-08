using System.Numerics;
using WalnutDesk.Core.Geometry;

namespace WalnutDesk.Rendering.Materials;

/// <summary>What a surface looks like at one point: its colour (linear light), how glossy it is, and a small height for bumps.</summary>
public struct SurfaceSample
{
    public Vector3 Albedo;
    public float Gloss;           // 0 = matt, 1 = mirror-like varnish
    public float Height;          // in centimetres, tiny
    public float Occlusion;       // 1 = open, 0 = deep in a crack
}

/// <summary>
/// The walnut of the desk, made by rule rather than from a picture: planks laid side by side along the desk, each with its own tone, growth rings bent by
/// slow waves, fine pores along the grain, an occasional knot, the seams between planks, and the marks of use (cup rings, scratches, worn places). Everything
/// is worked out from where on the desk the point is (in centimetres), so the grain keeps its size at any screen resolution and never repeats.
/// </summary>
public sealed class WoodMaterial
{
    private static readonly Vector3 Dark = new(0.100f, 0.062f, 0.034f);
    private static readonly Vector3 Mid = new(0.232f, 0.150f, 0.088f);
    private static readonly Vector3 Light = new(0.312f, 0.207f, 0.125f);

    private readonly int _seed;
    private readonly float _plankWidth;
    private readonly float[] _edges;
    private readonly int _planks;
    private readonly float _tone;
    private readonly float _grain;
    private readonly bool _rings;
    private readonly (float X, float Z, float R, float Squash, float A)[] _stains;
    private readonly (float X0, float Z0, float X1, float Z1, float A)[] _scratches;

    /// <param name="plankWidth">How wide each plank is, in centimetres.</param>
    /// <param name="width">How wide the whole desk is, in centimetres.</param>
    public WoodMaterial(int seed, float plankWidth, float width, float tone, float grain, bool stainRings)
    {
        _seed = seed;
        _plankWidth = Math.Clamp(plankWidth, 6f, 40f);
        _planks = Math.Max(3, (int)MathF.Ceiling(width / _plankWidth));
        // planks are not all the same width: each is up to a fifth wider or narrower than the average, and the row is centred on the middle of the desk
        var widthRnd = new Random(seed ^ 0x91A5);
        var widths = new float[_planks];
        var total = 0f;
        for (var i = 0; i < _planks; i++)
        {
            widths[i] = _plankWidth * (0.82f + 0.36f * (float)widthRnd.NextDouble());
            total += widths[i];
        }
        _edges = new float[_planks + 1];
        _edges[0] = -total / 2f + (float)(widthRnd.NextDouble() - 0.5) * _plankWidth * 0.8f;
        for (var i = 0; i < _planks; i++) _edges[i + 1] = _edges[i] + widths[i];
        _tone = Math.Clamp(tone, 0f, 1f);
        _grain = Math.Clamp(grain, 0f, 2f);
        _rings = stainRings;

        var rnd = new Random(seed ^ 0x5EED);
        _stains = stainRings
            ? new[]
            {
                (Lerp(rnd, -8, 14), Lerp(rnd, 10, 28), 3.6f + (float)rnd.NextDouble() * 0.8f, 0.82f, 0.5f),
                (Lerp(rnd, 22, 34), Lerp(rnd, 0, 14), 3.0f + (float)rnd.NextDouble() * 0.6f, 0.9f, 0.38f),
                (Lerp(rnd, -34, -20), Lerp(rnd, -8, 6), 2.6f + (float)rnd.NextDouble() * 0.5f, 0.86f, 0.3f),
            }
            : Array.Empty<(float, float, float, float, float)>();
        _scratches = new (float, float, float, float, float)[26];
        for (var i = 0; i < _scratches.Length; i++)
        {
            var x = Lerp(rnd, -70f, 70f);
            var z = Lerp(rnd, -45f, 45f);
            var a = (float)(rnd.NextDouble() * Math.PI);
            var len = 1.5f + (float)rnd.NextDouble() * 7f;
            _scratches[i] = (x, z, x + MathF.Cos(a) * len, z + MathF.Sin(a) * len, 0.05f + (float)rnd.NextDouble() * 0.12f);
        }
    }

    private static float Lerp(Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);

    /// <summary>The plank a point lies on (counting from the left) and how far across it the point is, in centimetres.</summary>
    public (int Index, float U, float Width) PlankAt(float x)
    {
        var i = 0;
        // the rows are few (a dozen or so), so a plain walk is as quick as anything cleverer
        while (i < _planks - 1 && x >= _edges[i + 1]) i++;
        return (i, x - _edges[i], _edges[i + 1] - _edges[i]);
    }

    /// <param name="x">Across the desk, in centimetres (0 in the middle).</param>
    /// <param name="z">Along the desk, in centimetres (0 in the middle).</param>
    /// <param name="footprint">The size of a screen pixel on the desk, in centimetres, so that detail finer than that is left out instead of shimmering.</param>
    public SurfaceSample Sample(float x, float z, float footprint)
    {
        var (index, u, w) = PlankAt(x);
        var s = _seed + index * 7919;
        var h1 = Noise.Cell(index, 3, _seed);
        var h2 = Noise.Cell(index, 5, _seed);
        var h3 = Noise.Cell(index, 7, _seed);

        // growth rings seen at a slant: thin dark lines that run along the plank, close together, each a little different from the next,
        // drifting sideways slowly over the length of the plank and wiggling a little faster on top of that
        var along = z + h3 * 300f;
        var drift = MathF.Sin(along * 0.045f + h1 * 6.28f) * 0.9f + (Noise.Fbm(along * 0.02f, u * 0.08f, 3, s + 11, footprint * 0.02f) - 0.5f) * 4.2f;
        var wiggle = (Noise.Fbm(along * 0.13f, u * 0.40f, 3, s + 17, footprint * 0.3f) - 0.5f) * 0.42f;
        var pith = (h2 - 0.5f) * 30f;
        var warped = (u - w * 0.5f) + pith + drift + wiggle;
        var ringSpacing = 0.34f + h1 * 0.18f;
        var ringPhase = warped / ringSpacing;
        var ringIndex = MathF.Floor(ringPhase);
        var ring = ringPhase - ringIndex;
        var strength = 0.55f + 0.50f * Noise.Cell((int)ringIndex, index, _seed + 29);
        var soft = MathF.Max(0.05f, footprint / ringSpacing);
        var near = MathF.Abs(ring - 0.18f);
        var band = (1f - Noise.Smooth(0.025f, 0.12f + soft, near)) * strength;
        if (footprint > ringSpacing * 0.55f) band = 0.22f;                        // too fine to show: use the average

        var figure = Noise.Fbm(u * 0.35f + h2 * 20f, along * 0.015f, 4, s + 23, footprint * 0.4f);
        var cloud = Noise.Fbm(x * 0.04f, z * 0.018f, 3, _seed + 91, footprint * 0.05f);
        var streak = Noise.Fbm(u * 4.2f, along * 0.07f, 3, s + 37, footprint * 4f);

        var baseT = Math.Clamp(0.40f + 1.5f * (figure - 0.5f) + 0.30f * (streak - 0.5f) * _grain, 0f, 1f);
        var baseColor = Vector3.Lerp(Mid, Light, baseT);
        // fine fibres: very narrow streaks that run the length of the plank
        if (footprint < 0.3f)
        {
            var fibre = Noise.Value(u * 11f, along * 0.5f, s + 43) - 0.5f;
            var fibre2 = Noise.Value(u * 27f, along * 0.9f, s + 47) - 0.5f;
            baseColor *= 1f + (fibre * 0.16f + fibre2 * 0.10f * (1f - footprint / 0.3f)) * _grain;
        }
        var color = Vector3.Lerp(baseColor, Dark, Math.Clamp(band * _grain * 0.85f, 0f, 1f));

        // each plank is a little lighter or darker, a little redder or browner
        var plankTone = 0.86f + h1 * 0.30f;
        color *= plankTone * (0.92f + 0.16f * cloud);
        color = new Vector3(color.X * (0.96f + h3 * 0.1f), color.Y, color.Z * (1.06f - h3 * 0.1f));

        // pores: fine dark flecks that run along the grain
        var pores = 0f;
        if (footprint < 0.08f)
        {
            var fine = Noise.Value(u * 38f, along * 1.6f, s + 53);
            pores = Noise.Smooth(0.74f, 0.97f, fine) * 0.34f * _grain * (1f - Math.Clamp(footprint / 0.08f, 0f, 1f));
            var fine2 = Noise.Value(u * 95f, along * 3.1f, s + 59);
            pores += Noise.Smooth(0.82f, 0.99f, fine2) * 0.16f * _grain * (1f - Math.Clamp(footprint / 0.05f, 0f, 1f));
        }
        color *= 1f - pores;

        // a knot now and then
        var kx = Noise.Cell(index, 11, _seed);
        if (kx > 0.55f)
        {
            var ku = w * (0.25f + 0.5f * Noise.Cell(index, 13, _seed));
            var kz = (Noise.Cell(index, 17, _seed) - 0.5f) * 80f;
            var dx = u - ku;
            var dz = (z - kz) * 0.55f;
            var d = MathF.Sqrt(dx * dx + dz * dz);
            var radius = 0.9f + 1.0f * Noise.Cell(index, 19, _seed);
            if (d < radius * 3.2f)
            {
                var swirl = MathF.Sin(d * 5.5f / (0.5f + radius * 0.3f)) * 0.5f + 0.5f;
                var core = 1f - Noise.Smooth(radius * 0.4f, radius * 1.2f, d);
                var halo = 1f - Noise.Smooth(radius * 1.2f, radius * 3.2f, d);
                color = Vector3.Lerp(color, color * (0.55f + 0.25f * swirl), halo * 0.7f);
                color = Vector3.Lerp(color, Dark * 0.8f, core * 0.85f);
            }
        }

        var gloss = 0.55f + 0.25f * (1f - Math.Min(band, 1f) * 0.5f);
        var occlusion = 1f;
        float height = (band - 0.5f) * 0.01f - pores * 0.004f;

        // seams between planks: a bright hair-line where the rounded edges of two planks meet, with only a trace of darkness in the middle of it
        var edge = MathF.Min(u, w - u);
        if (edge < 0.5f)
        {
            var crack = 1f - Noise.Smooth(0.01f, 0.07f, edge);
            var rim = Noise.Smooth(0.04f, 0.12f, edge) * (1f - Noise.Smooth(0.12f, 0.45f, edge));
            var lit = u > w * 0.5f ? 1f : 0.7f;
            color *= 1f - 0.18f * crack;
            color += new Vector3(0.095f, 0.070f, 0.044f) * (rim * lit);
            occlusion = 1f - 0.3f * crack;
            gloss *= 1f - 0.4f * crack;
            height -= crack * 0.05f;
        }

        // a few dark spots, small pits and flecks in the grain
        if (footprint < 0.25f)
        {
            var gx = (int)MathF.Floor(x / 6f);
            var gz = (int)MathF.Floor(z / 9f);
            if (Noise.Cell(gx, gz, _seed + 401) > 0.80f)
            {
                var fx = (gx + Noise.Cell(gx, gz, _seed + 403)) * 6f;
                var fz = (gz + Noise.Cell(gx, gz, _seed + 407)) * 9f;
                var ex = (x - fx) / 0.17f;
                var ez = (z - fz) / 0.42f;
                var r2 = ex * ex + ez * ez;
                if (r2 < 6f) color *= 1f - 0.42f * MathF.Exp(-r2);
            }
        }

        // marks of use: worn places, cup rings, scratches
        var worn = Noise.Fbm(x * 0.07f + 5f, z * 0.07f - 3f, 4, _seed + 211, footprint * 0.07f);
        var wear = Noise.Smooth(0.58f, 0.82f, worn);
        color = Vector3.Lerp(color, color * 1.35f + new Vector3(0.012f, 0.006f, 0.002f), wear * 0.55f);
        gloss *= 1f - 0.35f * wear;

        if (_rings)
        {
            foreach (var st in _stains)
            {
                var sx = x - st.X;
                var sz = (z - st.Z) / st.Squash;
                var dist = MathF.Sqrt(sx * sx + sz * sz);
                var ringBand = MathF.Exp(-MathF.Pow((dist - st.R) / 0.80f, 2f));
                var inner = dist < st.R ? 0.10f * Noise.Smooth(st.R, st.R * 0.5f, dist) : 0f;
                var ragged = 0.55f + 0.9f * Noise.Value(MathF.Atan2(sz, sx) * 3.1f, dist * 0.5f, _seed + 301);
                var k = 1.35f * st.A * (ringBand * ragged + inner);
                color *= 1f - 0.55f * Math.Clamp(k, 0f, 1f);
                gloss *= 1f - 0.5f * Math.Clamp(k, 0f, 1f);
            }
        }

        foreach (var sc in _scratches)
        {
            var d = DistanceToSegment(x, z, sc.X0, sc.Z0, sc.X1, sc.Z1);
            if (d > 0.25f) continue;
            var k = MathF.Exp(-MathF.Pow(d / MathF.Max(0.05f, MathF.Max(0.05f, footprint) * 0.8f), 2f)) * sc.A;
            color += new Vector3(0.05f, 0.032f, 0.018f) * k;
            gloss *= 1f - 0.2f * k;
        }

        // overall tone setting: 0 is a lighter walnut, 1 a very dark one
        var toneScale = 1.45f - _tone * 0.95f;
        color *= toneScale;

        return new SurfaceSample { Albedo = color, Gloss = Math.Clamp(gloss, 0f, 1f), Height = height, Occlusion = occlusion };
    }

    private static float DistanceToSegment(float px, float pz, float ax, float az, float bx, float bz)
    {
        var abx = bx - ax;
        var abz = bz - az;
        var len2 = abx * abx + abz * abz;
        var t = len2 < 1e-6f ? 0f : Math.Clamp(((px - ax) * abx + (pz - az) * abz) / len2, 0f, 1f);
        var cx = ax + abx * t;
        var cz = az + abz * t;
        var dx = px - cx;
        var dz = pz - cz;
        return MathF.Sqrt(dx * dx + dz * dz);
    }
}
