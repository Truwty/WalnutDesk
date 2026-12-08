namespace WalnutDesk.Core.Geometry;

/// <summary>Small float helpers used by the animation and drawing code.</summary>
public static class Mathx
{
    public static float Clamp01(float v) => v < 0 ? 0 : v > 1 ? 1 : v;
    public static float Lerp(float a, float b, float t) => a + (b - a) * t;
    public static double Lerp(double a, double b, double t) => a + (b - a) * t;

    public static float SmoothStep(float edge0, float edge1, float x)
    {
        if (edge1 == edge0) return x < edge0 ? 0 : 1;
        var t = Clamp01((x - edge0) / (edge1 - edge0));
        return t * t * (3 - 2 * t);
    }

    public static float Remap(float v, float inMin, float inMax, float outMin, float outMax)
    {
        if (inMax == inMin) return outMin;
        return outMin + (v - inMin) / (inMax - inMin) * (outMax - outMin);
    }

    /// <summary>Whether two floats are the same to within a small tolerance (for tests and change detection).</summary>
    public static bool Near(float a, float b, float tolerance = 1e-4f) => MathF.Abs(a - b) <= tolerance;
}

/// <summary>Scaling of pixel values between the 96-dpi reference and a monitor's own dpi.</summary>
public static class Dpi
{
    public const uint Reference = 96;

    public static int Scale(int pixelsAt96, uint dpi) => (int)Math.Round(pixelsAt96 * (double)Math.Clamp(dpi, 48u, 960u) / Reference, MidpointRounding.AwayFromZero);
    public static float Scale(float pixelsAt96, uint dpi) => pixelsAt96 * Math.Clamp(dpi, 48u, 960u) / Reference;
    public static float Factor(uint dpi) => Math.Clamp(dpi, 48u, 960u) / (float)Reference;
}

/// <summary>One display: where it is on the virtual screen, how much of it the taskbar leaves, and how sharp it is.</summary>
public sealed record MonitorInfo(nint Handle, string Name, RectI Bounds, RectI WorkArea, uint Dpi, bool IsPrimary)
{
    public float Scale => Geometry.Dpi.Factor(Dpi);
}
