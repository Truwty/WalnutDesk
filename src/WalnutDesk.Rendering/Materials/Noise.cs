using System.Runtime.CompilerServices;

namespace WalnutDesk.Rendering.Materials;

/// <summary>Repeatable random patterns: the same seed and place always give the same value, on every machine.</summary>
public static class Noise
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint Hash(int x, int y, int seed)
    {
        unchecked
        {
            var h = (uint)seed * 0x9E3779B1u;
            h ^= (uint)x * 0x85EBCA6Bu;
            h = (h << 13) | (h >> 19);
            h *= 0xC2B2AE35u;
            h ^= (uint)y * 0x27D4EB2Fu;
            h = (h << 15) | (h >> 17);
            h *= 0x165667B1u;
            h ^= h >> 15;
            h *= 0x85EBCA77u;
            h ^= h >> 13;
            return h;
        }
    }

    /// <summary>A value between 0 and 1 for a grid point.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Cell(int x, int y, int seed) => (Hash(x, y, seed) >> 8) * (1f / 16777216f);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);

    /// <summary>Smooth value noise, 0..1, with features about one unit wide.</summary>
    public static float Value(float x, float y, int seed)
    {
        var xi = (int)MathF.Floor(x);
        var yi = (int)MathF.Floor(y);
        var tx = Fade(x - xi);
        var ty = Fade(y - yi);
        var a = Cell(xi, yi, seed);
        var b = Cell(xi + 1, yi, seed);
        var c = Cell(xi, yi + 1, seed);
        var d = Cell(xi + 1, yi + 1, seed);
        return a + (b - a) * tx + (c - a) * ty + (a - b - c + d) * tx * ty;
    }

    /// <summary>Several layers of value noise, each finer and fainter than the last; 0..1. Layers finer than <paramref name="footprint"/> (the size of a pixel, in the same units as x and y) are left out.</summary>
    public static float Fbm(float x, float y, int octaves, int seed, float footprint = 0f)
    {
        var sum = 0f;
        var amp = 0.5f;
        var norm = 0f;
        var freq = 1f;
        for (var i = 0; i < octaves; i++)
        {
            if (footprint > 0 && freq * footprint > 0.7f) break;
            sum += amp * Value(x * freq, y * freq, seed + i * 101);
            norm += amp;
            amp *= 0.5f;
            freq *= 2.03f;
        }
        return norm > 0 ? sum / norm : 0.5f;
    }

    public static float Smooth(float edge0, float edge1, float x)
    {
        var t = Math.Clamp((x - edge0) / (edge1 - edge0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }
}
