using System.Numerics;

namespace WalnutDesk.Core.Geometry;

/// <summary>An integer rectangle in pixels (x, y, width, height). Width and height are never negative.</summary>
/// <summary>A width and a height in whole pixels.</summary>
public readonly record struct SizeI(int Width, int Height)
{
    public static readonly SizeI Zero = new(0, 0);
    public bool IsEmpty => Width <= 0 || Height <= 0;
}

public readonly record struct RectI(int X, int Y, int Width, int Height)
{
    public static readonly RectI Empty = new(0, 0, 0, 0);

    public int Left => X;
    public int Top => Y;
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public bool IsEmpty => Width <= 0 || Height <= 0;
    public long Area => IsEmpty ? 0 : (long)Width * Height;
    public int CenterX => X + Width / 2;
    public int CenterY => Y + Height / 2;

    public static RectI FromLtrb(int left, int top, int right, int bottom) => new(left, top, Math.Max(0, right - left), Math.Max(0, bottom - top));

    public bool Contains(int px, int py) => px >= X && py >= Y && px < Right && py < Bottom;
    public bool Contains(RectI other) => !other.IsEmpty && other.X >= X && other.Y >= Y && other.Right <= Right && other.Bottom <= Bottom;
    public bool IntersectsWith(RectI other) => !IsEmpty && !other.IsEmpty && other.X < Right && other.Right > X && other.Y < Bottom && other.Bottom > Y;

    public RectI Intersect(RectI other)
    {
        var l = Math.Max(X, other.X);
        var t = Math.Max(Y, other.Y);
        var r = Math.Min(Right, other.Right);
        var b = Math.Min(Bottom, other.Bottom);
        return r <= l || b <= t ? Empty : new RectI(l, t, r - l, b - t);
    }

    public RectI Union(RectI other)
    {
        if (IsEmpty) return other;
        if (other.IsEmpty) return this;
        return FromLtrb(Math.Min(X, other.X), Math.Min(Y, other.Y), Math.Max(Right, other.Right), Math.Max(Bottom, other.Bottom));
    }

    public RectI Offset(int dx, int dy) => new(X + dx, Y + dy, Width, Height);

    /// <summary>Grows the rectangle by the given amounts on each side (negative values shrink it; it never goes below nothing).</summary>
    public RectI Inflate(int left, int top, int right, int bottom) => FromLtrb(X - left, Y - top, Right + right, Bottom + bottom);

    public RectI Inflate(int amount) => Inflate(amount, amount, amount, amount);

    public RectI WithSize(int width, int height) => new(X, Y, Math.Max(0, width), Math.Max(0, height));

    /// <summary>The rectangle moved (not resized) so that it lies inside <paramref name="area"/> as far as it can; one larger than the area is aligned to its top left.</summary>
    public RectI KeepInside(RectI area)
    {
        var x = Width >= area.Width ? area.X : Math.Clamp(X, area.X, area.Right - Width);
        var y = Height >= area.Height ? area.Y : Math.Clamp(Y, area.Y, area.Bottom - Height);
        return new RectI(x, y, Width, Height);
    }

    public RectF ToF() => new(X, Y, Width, Height);

    public override string ToString() => $"({X},{Y} {Width}x{Height})";
}

/// <summary>A rectangle in floating point (x, y, width, height).</summary>
public readonly record struct RectF(float X, float Y, float Width, float Height)
{
    public float Left => X;
    public float Top => Y;
    public float Right => X + Width;
    public float Bottom => Y + Height;
    public Vector2 Center => new(X + Width * 0.5f, Y + Height * 0.5f);
    public bool IsEmpty => Width <= 0 || Height <= 0;

    public static RectF FromLtrb(float l, float t, float r, float b) => new(l, t, MathF.Max(0, r - l), MathF.Max(0, b - t));

    public bool Contains(float px, float py) => px >= X && py >= Y && px < Right && py < Bottom;
    public bool Contains(Vector2 p) => Contains(p.X, p.Y);
    public RectF Inflate(float amount) => FromLtrb(X - amount, Y - amount, Right + amount, Bottom + amount);
    public RectF Offset(float dx, float dy) => new(X + dx, Y + dy, Width, Height);

    /// <summary>The smallest integer rectangle that holds this one.</summary>
    public RectI Outer() => RectI.FromLtrb((int)MathF.Floor(X), (int)MathF.Floor(Y), (int)MathF.Ceiling(Right), (int)MathF.Ceiling(Bottom));

    public RectI Rounded() => new((int)MathF.Round(X), (int)MathF.Round(Y), (int)MathF.Round(Width), (int)MathF.Round(Height));
}
