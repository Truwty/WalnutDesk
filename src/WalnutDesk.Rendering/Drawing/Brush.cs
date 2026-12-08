using System.Numerics;
using System.Runtime.CompilerServices;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;

namespace WalnutDesk.Rendering.Drawing;

/// <summary>What a shape is filled with: a colour for each pixel (premultiplied).</summary>
public abstract class Brush
{
    public abstract uint Sample(int x, int y);
    public virtual bool IsSolid => false;

    public static Brush Solid(Rgba color) => new SolidBrush(color);
    public static Brush Solid(uint hex) => new SolidBrush(Rgba.FromHex(hex));
    public static Brush Linear(Vector2 from, Vector2 to, params (float At, Rgba Color)[] stops) => new LinearBrush(from, to, stops);
    public static Brush Radial(Vector2 center, float radius, params (float At, Rgba Color)[] stops) => new RadialBrush(center, radius, stops);
    public static Brush FromFunc(Func<int, int, uint> sample) => new FuncBrush(sample);
}

public sealed class SolidBrush : Brush
{
    private readonly uint _value;
    public SolidBrush(Rgba color) { _value = color.ToPremultiplied(); Color = color; }
    public Rgba Color { get; }
    public override bool IsSolid => true;
    public override uint Sample(int x, int y) => _value;
}

public sealed class FuncBrush : Brush
{
    private readonly Func<int, int, uint> _f;
    public FuncBrush(Func<int, int, uint> f) { _f = f; }
    public override uint Sample(int x, int y) => _f(x, y);
}

internal abstract class GradientBrush : Brush
{
    private readonly (float At, Rgba Color)[] _stops;
    private readonly uint[] _lut = new uint[257];

    protected GradientBrush((float At, Rgba Color)[] stops)
    {
        _stops = stops.Length == 0 ? new[] { (0f, Rgba.Transparent) } : stops.OrderBy(s => s.At).ToArray();
        for (var i = 0; i <= 256; i++) _lut[i] = ColorAt(i / 256f).ToPremultiplied();
    }

    private Rgba ColorAt(float t)
    {
        if (t <= _stops[0].At) return _stops[0].Color;
        for (var i = 1; i < _stops.Length; i++)
        {
            if (t <= _stops[i].At)
            {
                var span = _stops[i].At - _stops[i - 1].At;
                var k = span <= 0 ? 1f : (t - _stops[i - 1].At) / span;
                return Rgba.Lerp(_stops[i - 1].Color, _stops[i].Color, k);
            }
        }
        return _stops[^1].Color;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    protected uint Lookup(float t) => _lut[(int)(Mathx.Clamp01(t) * 256f + 0.5f)];
}

internal sealed class LinearBrush : GradientBrush
{
    private readonly Vector2 _from;
    private readonly Vector2 _axis;
    private readonly float _invLen2;

    public LinearBrush(Vector2 from, Vector2 to, (float At, Rgba Color)[] stops) : base(stops)
    {
        _from = from;
        _axis = to - from;
        var l2 = _axis.LengthSquared();
        _invLen2 = l2 < 1e-9f ? 0 : 1f / l2;
    }

    public override uint Sample(int x, int y) => Lookup(Vector2.Dot(new Vector2(x + 0.5f, y + 0.5f) - _from, _axis) * _invLen2);
}

internal sealed class RadialBrush : GradientBrush
{
    private readonly Vector2 _center;
    private readonly float _invR;

    public RadialBrush(Vector2 center, float radius, (float At, Rgba Color)[] stops) : base(stops)
    {
        _center = center;
        _invR = radius <= 1e-6f ? 0 : 1f / radius;
    }

    public override uint Sample(int x, int y) => Lookup(Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), _center) * _invR);
}
