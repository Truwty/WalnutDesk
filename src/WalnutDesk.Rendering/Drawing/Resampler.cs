using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;

namespace WalnutDesk.Rendering.Drawing;

/// <summary>
/// Stretches a part of one picture over the whole of another, smoothly (bilinear). It is what shows the room at the size of the screen, and moves the camera over it:
/// it is quick (no turning, only scaling and moving), so it can be done for every frame of a camera move.
/// </summary>
public static class Resampler
{
    /// <summary>
    /// Fills <paramref name="dest"/> with <paramref name="source"/> (a rectangle of <paramref name="src"/>, in its pixels) stretched to the size of dest.
    /// Only the pixels inside <paramref name="area"/> are worked out when it is given (the rest of dest is left as it is); the picture they show is the same as when
    /// the whole thing is filled. A source rectangle that reaches beyond the picture repeats the picture's edge.
    /// </summary>
    public static void Fill(PixelBuffer src, RectF source, PixelBuffer dest, RectI? area = null)
    {
        var dw = dest.Width;
        var dh = dest.Height;
        var sw = src.Width;
        var sh = src.Height;
        if (dw <= 0 || dh <= 0 || sw <= 0 || sh <= 0) return;
        var region = (area ?? dest.Bounds).Intersect(dest.Bounds);
        if (region.IsEmpty) return;
        if (!(source.Width > 0.0001f) || !(source.Height > 0.0001f) || float.IsNaN(source.X) || float.IsNaN(source.Y))
            source = new RectF(0, 0, sw, sh);

        var stepX = source.Width / dw;
        var stepY = source.Height / dh;
        var x0 = new int[region.Width];
        var x1 = new int[region.Width];
        var tx = new uint[region.Width];
        for (var i = 0; i < region.Width; i++)
        {
            var fx = Math.Clamp(source.X + (region.X + i + 0.5f) * stepX - 0.5f, 0f, sw - 1f);
            var xi = (int)fx;
            x0[i] = xi;
            x1[i] = Math.Min(xi + 1, sw - 1);
            tx[i] = (uint)((fx - xi) * 256f);
        }

        var spx = src.Pixels;
        var dpx = dest.Pixels;
        void Row(int y)
        {
            var fy = Math.Clamp(source.Y + (y + 0.5f) * stepY - 0.5f, 0f, sh - 1f);
            var yi = (int)fy;
            var yj = Math.Min(yi + 1, sh - 1);
            var ty = (uint)((fy - yi) * 256f);
            var top = yi * sw;
            var bottom = yj * sw;
            var o = y * dw + region.X;
            for (var i = 0; i < region.Width; i++)
            {
                var a = spx[top + x0[i]];
                var b = spx[top + x1[i]];
                var c = spx[bottom + x0[i]];
                var d = spx[bottom + x1[i]];
                var w = tx[i];
                dpx[o + i] = Mix(Mix(a, b, w), Mix(c, d, w), ty);
            }
        }
        if ((long)region.Width * region.Height > 60000) Parallel.For(region.Top, region.Bottom, Row);
        else for (var y = region.Top; y < region.Bottom; y++) Row(y);
    }

    /// <summary>The mix of two pixels (all four channels at once): <paramref name="w"/> of 256 for the second.</summary>
    private static uint Mix(uint a, uint b, uint w)
    {
        var u = 256u - w;
        var rb = (((a & 0x00FF00FFu) * u + (b & 0x00FF00FFu) * w) >> 8) & 0x00FF00FFu;
        var ag = (((a >> 8) & 0x00FF00FFu) * u + ((b >> 8) & 0x00FF00FFu) * w) & 0xFF00FF00u;
        return rb | ag;
    }
}
