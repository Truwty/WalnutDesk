using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using WalnutDesk.Core.Geometry;

namespace WalnutDesk.Core.Imaging;

/// <summary>A colour with straight (not premultiplied) alpha, each part 0..1.</summary>
public readonly record struct Rgba(float R, float G, float B, float A = 1f)
{
    public static readonly Rgba Transparent = new(0, 0, 0, 0);
    public static readonly Rgba Black = new(0, 0, 0, 1);
    public static readonly Rgba White = new(1, 1, 1, 1);

    public static Rgba FromBytes(byte r, byte g, byte b, byte a = 255) => new(r / 255f, g / 255f, b / 255f, a / 255f);

    /// <summary>From 0xRRGGBB (opaque) or 0xAARRGGBB when <paramref name="withAlpha"/> is set.</summary>
    public static Rgba FromHex(uint hex, bool withAlpha = false) =>
        withAlpha ? FromBytes((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex, (byte)(hex >> 24)) : FromBytes((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex);

    public Rgba WithAlpha(float a) => this with { A = a };
    public Rgba Scaled(float k) => new(R * k, G * k, B * k, A);
    public static Rgba Lerp(Rgba a, Rgba b, float t) => new(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t, a.A + (b.A - a.A) * t);

    /// <summary>0xAARRGGBB with the colour parts multiplied by alpha: the form every <see cref="PixelBuffer"/> holds.</summary>
    public uint ToPremultiplied()
    {
        var a = Mathx.Clamp01(A);
        return Pack(a, Mathx.Clamp01(R) * a, Mathx.Clamp01(G) * a, Mathx.Clamp01(B) * a);
    }

    public static uint Pack(float a, float r, float g, float b) =>
        ((uint)(a * 255f + 0.5f) << 24) | ((uint)(r * 255f + 0.5f) << 16) | ((uint)(g * 255f + 0.5f) << 8) | (uint)(b * 255f + 0.5f);

    public static Rgba FromPremultiplied(uint p)
    {
        var a = (p >> 24) / 255f;
        if (a <= 0f) return Transparent;
        return new Rgba(((p >> 16) & 255) / 255f / a, ((p >> 8) & 255) / 255f / a, (p & 255) / 255f / a, a);
    }
}

/// <summary>
/// A picture held as 32-bit pixels, 0xAARRGGBB with the colour parts premultiplied by alpha (the form Windows wants for a layered window, and the form
/// that blends correctly). On a little-endian machine the bytes in memory are blue, green, red, alpha.
/// </summary>
public sealed class PixelBuffer
{
    public PixelBuffer(int width, int height)
    {
        if (width < 0 || height < 0 || (long)width * height > 1 << 28) throw new ArgumentOutOfRangeException(nameof(width), "The picture is too large.");
        Width = width;
        Height = height;
        Pixels = new uint[width * height];
    }

    public int Width { get; }
    public int Height { get; }
    public uint[] Pixels { get; }
    public int Stride => Width * 4;
    public RectI Bounds => new(0, 0, Width, Height);
    public Span<byte> Bytes => MemoryMarshal.AsBytes(Pixels.AsSpan());

    public uint this[int x, int y]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)] get => Pixels[y * Width + x];
        [MethodImpl(MethodImplOptions.AggressiveInlining)] set => Pixels[y * Width + x] = value;
    }

    public void Clear(uint premultiplied = 0) => Array.Fill(Pixels, premultiplied);

    public void Fill(RectI area, uint premultiplied)
    {
        var r = area.Intersect(Bounds);
        for (var y = r.Top; y < r.Bottom; y++) Array.Fill(Pixels, premultiplied, y * Width + r.Left, r.Width);
    }

    public PixelBuffer Clone()
    {
        var copy = new PixelBuffer(Width, Height);
        Array.Copy(Pixels, copy.Pixels, Pixels.Length);
        return copy;
    }

    /// <summary>Copies the pixels of <paramref name="src"/> over this picture at (dx, dy) without blending.</summary>
    public void CopyFrom(PixelBuffer src, int dx, int dy)
    {
        var area = new RectI(dx, dy, src.Width, src.Height).Intersect(Bounds);
        for (var y = area.Top; y < area.Bottom; y++)
            Array.Copy(src.Pixels, (y - dy) * src.Width + (area.Left - dx), Pixels, y * Width + area.Left, area.Width);
    }

    /// <summary>Lays <paramref name="src"/> over this picture at (dx, dy) the way a sheet of glass is laid over another (source over), scaled by <paramref name="opacity"/>.</summary>
    public void Composite(PixelBuffer src, int dx, int dy, float opacity = 1f)
    {
        var area = new RectI(dx, dy, src.Width, src.Height).Intersect(Bounds);
        var k = (int)(Mathx.Clamp01(opacity) * 256f + 0.5f);
        if (k <= 0) return;
        for (var y = area.Top; y < area.Bottom; y++)
        {
            var si = (y - dy) * src.Width + (area.Left - dx);
            var di = y * Width + area.Left;
            for (var x = 0; x < area.Width; x++, si++, di++) Pixels[di] = Over(Pixels[di], k == 256 ? src.Pixels[si] : Scale(src.Pixels[si], k));
        }
    }

    /// <summary>Source-over of two premultiplied pixels.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint Over(uint dst, uint src)
    {
        var sa = src >> 24;
        if (sa == 255 || dst == 0) return sa == 0 ? dst : src;
        if (sa == 0) return dst;
        var inv = 255 - sa;
        var a = sa + (((dst >> 24) * inv + 127) / 255);
        var r = ((src >> 16) & 255) + ((((dst >> 16) & 255) * inv + 127) / 255);
        var g = ((src >> 8) & 255) + ((((dst >> 8) & 255) * inv + 127) / 255);
        var b = (src & 255) + (((dst & 255) * inv + 127) / 255);
        return (Math.Min(a, 255u) << 24) | (Math.Min(r, 255u) << 16) | (Math.Min(g, 255u) << 8) | Math.Min(b, 255u);
    }

    /// <summary>A premultiplied pixel with every part multiplied by k/256.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint Scale(uint p, int k256)
    {
        var a = (uint)(((p >> 24) * k256) >> 8);
        var r = (uint)((((p >> 16) & 255) * k256) >> 8);
        var g = (uint)((((p >> 8) & 255) * k256) >> 8);
        var b = (uint)(((p & 255) * k256) >> 8);
        return (a << 24) | (r << 16) | (g << 8) | b;
    }

    /// <summary>A piece of this picture as a new one (the part outside the picture is left transparent).</summary>
    public PixelBuffer Crop(RectI area)
    {
        var copy = new PixelBuffer(Math.Max(0, area.Width), Math.Max(0, area.Height));
        var inside = area.Intersect(Bounds);
        for (var y = inside.Top; y < inside.Bottom; y++)
            Array.Copy(Pixels, y * Width + inside.Left, copy.Pixels, (y - area.Top) * copy.Width + (inside.Left - area.Left), inside.Width);
        return copy;
    }

    /// <summary>The picture at another size by bilinear sampling (premultiplied, so edges stay clean).</summary>
    public PixelBuffer Resize(int width, int height)
    {
        var dst = new PixelBuffer(width, height);
        if (width == 0 || height == 0 || Width == 0 || Height == 0) return dst;
        var sx = (float)Width / width;
        var sy = (float)Height / height;
        Parallel.For(0, height, y =>
        {
            var fy = (y + 0.5f) * sy - 0.5f;
            var y0 = (int)MathF.Floor(fy);
            var ty = fy - y0;
            var ya = Math.Clamp(y0, 0, Height - 1);
            var yb = Math.Clamp(y0 + 1, 0, Height - 1);
            for (var x = 0; x < width; x++)
            {
                var fx = (x + 0.5f) * sx - 0.5f;
                var x0 = (int)MathF.Floor(fx);
                var tx = fx - x0;
                var xa = Math.Clamp(x0, 0, Width - 1);
                var xb = Math.Clamp(x0 + 1, 0, Width - 1);
                dst.Pixels[y * width + x] = Bilinear(Pixels[ya * Width + xa], Pixels[ya * Width + xb], Pixels[yb * Width + xa], Pixels[yb * Width + xb], tx, ty);
            }
        });
        return dst;
    }

    private static uint Bilinear(uint p00, uint p10, uint p01, uint p11, float tx, float ty)
    {
        var w00 = (1 - tx) * (1 - ty);
        var w10 = tx * (1 - ty);
        var w01 = (1 - tx) * ty;
        var w11 = tx * ty;
        uint Channel(int shift) =>
            (uint)Math.Min(255, (int)(((p00 >> shift) & 255) * w00 + ((p10 >> shift) & 255) * w10 + ((p01 >> shift) & 255) * w01 + ((p11 >> shift) & 255) * w11 + 0.5f));
        return (Channel(24) << 24) | (Channel(16) << 16) | (Channel(8) << 8) | Channel(0);
    }

    /// <summary>The pixels as straight-alpha bytes in red, green, blue, alpha order (what PNG files hold).</summary>
    public byte[] ToStraightRgba()
    {
        var bytes = new byte[Pixels.Length * 4];
        for (var i = 0; i < Pixels.Length; i++)
        {
            var p = Pixels[i];
            var a = p >> 24;
            uint r = (p >> 16) & 255, g = (p >> 8) & 255, b = p & 255;
            if (a != 0 && a != 255)
            {
                r = Math.Min(255, (r * 255 + a / 2) / a);
                g = Math.Min(255, (g * 255 + a / 2) / a);
                b = Math.Min(255, (b * 255 + a / 2) / a);
            }
            bytes[i * 4] = (byte)r;
            bytes[i * 4 + 1] = (byte)g;
            bytes[i * 4 + 2] = (byte)b;
            bytes[i * 4 + 3] = (byte)a;
        }
        return bytes;
    }

    /// <summary>A picture from straight-alpha red, green, blue, alpha bytes.</summary>
    public static PixelBuffer FromStraightRgba(int width, int height, ReadOnlySpan<byte> rgba)
    {
        if (rgba.Length < width * height * 4) throw new ArgumentException("Not enough pixel data.", nameof(rgba));
        var buffer = new PixelBuffer(width, height);
        for (var i = 0; i < buffer.Pixels.Length; i++)
        {
            uint a = rgba[i * 4 + 3];
            uint r = rgba[i * 4], g = rgba[i * 4 + 1], b = rgba[i * 4 + 2];
            if (a != 255)
            {
                r = (r * a + 127) / 255;
                g = (g * a + 127) / 255;
                b = (b * a + 127) / 255;
            }
            buffer.Pixels[i] = (a << 24) | (r << 16) | (g << 8) | b;
        }
        return buffer;
    }
}
