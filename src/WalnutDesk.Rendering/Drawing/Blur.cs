namespace WalnutDesk.Rendering.Drawing;

/// <summary>Soft blurring of a field of numbers (a shadow's coverage), by three passes of a box filter, which closely follows a Gaussian.</summary>
public static class Blur
{
    /// <summary>Blurs <paramref name="data"/> (width x height) in place; <paramref name="radius"/> is about the shadow's softness in pixels.</summary>
    public static void Apply(float[] data, int width, int height, float radius)
    {
        if (radius < 0.5f || width == 0 || height == 0) return;
        var sigma = radius / 2f;
        var ideal = MathF.Sqrt(12f * sigma * sigma / 3f + 1f);
        var lower = (int)MathF.Floor(ideal);
        if (lower % 2 == 0) lower--;
        var upper = lower + 2;
        var m = (12f * sigma * sigma - 3f * lower * lower - 12f * lower - 9f) / (-4f * lower - 12f);
        var mRound = (int)MathF.Round(m);
        var tmp = new float[data.Length];
        for (var pass = 0; pass < 3; pass++)
        {
            var size = pass < mRound ? lower : upper;
            var r = Math.Max(0, (size - 1) / 2);
            if (r == 0) continue;
            BoxHorizontal(data, tmp, width, height, r);
            BoxVertical(tmp, data, width, height, r);
        }
    }

    private static void BoxHorizontal(float[] src, float[] dst, int w, int h, int r)
    {
        var scale = 1f / (2 * r + 1);
        for (var y = 0; y < h; y++)
        {
            var row = y * w;
            var sum = 0f;
            for (var x = 0; x <= r && x < w; x++) sum += src[row + x];
            for (var x = 0; x < w; x++)
            {
                dst[row + x] = sum * scale;
                var add = x + r + 1;
                var sub = x - r;
                if (add < w) sum += src[row + add];
                if (sub >= 0) sum -= src[row + sub];
            }
        }
    }

    private static void BoxVertical(float[] src, float[] dst, int w, int h, int r)
    {
        var scale = 1f / (2 * r + 1);
        for (var x = 0; x < w; x++)
        {
            var sum = 0f;
            for (var y = 0; y <= r && y < h; y++) sum += src[y * w + x];
            for (var y = 0; y < h; y++)
            {
                dst[y * w + x] = sum * scale;
                var add = y + r + 1;
                var sub = y - r;
                if (add < h) sum += src[add * w + x];
                if (sub >= 0) sum -= src[sub * w + x];
            }
        }
    }
}
