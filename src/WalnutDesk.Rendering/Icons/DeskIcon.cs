using System.Numerics;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Rendering.Drawing;

namespace WalnutDesk.Rendering.Icons;

/// <summary>
/// The program's own icon, painted in code so that the picture in the program file, in the notification area and in the installer all come from one place: a tile of
/// walnut with a sheet of cream paper lying crooked on it, one corner folded over, and the warm pool of a lamp at the lower right. The shadow falls up and to the left,
/// the way the room's own shadows do. It is an original design; nothing in it comes from another project.
/// </summary>
public static class DeskIcon
{
    /// <summary>The sizes held in the icon file (Windows picks the nearest to what it needs).</summary>
    public static readonly IReadOnlyList<int> Sizes = new[] { 16, 20, 24, 32, 40, 48, 64, 96, 128, 256 };

    /// <summary>The icon at a size in pixels (square, transparent outside the tile).</summary>
    public static PixelBuffer Paint(int size)
    {
        size = Math.Clamp(size, 8, 512);
        var pic = new PixelBuffer(size, size);
        var c = new Canvas(pic);
        var s = (float)size;
        var small = size < 28;
        var detailed = size >= 40;

        // ---- the walnut tile
        var tile = new RectF(s * 0.035f, s * 0.035f, s * 0.93f, s * 0.93f);
        var radius = s * 0.2f;
        if (!small) c.DropShadow(tile, radius, 0f, s * 0.02f, s * 0.035f, Rgba.Black.WithAlpha(0.4f));
        c.FillRoundRect(tile, radius, Brush.Linear(new Vector2(s * 0.1f, s * 0.05f), new Vector2(s * 0.9f, s * 0.95f),
            (0f, Rgba.FromHex(0x82502c)), (0.55f, Rgba.FromHex(0x5a3419)), (1f, Rgba.FromHex(0x35200f))));

        if (detailed)
        {
            // the grain: long, gently wavy lines, some dark and a few light
            for (var i = 0; i < 9; i++)
            {
                var x0 = s * (0.12f + 0.095f * i);
                var wave = s * (0.012f + 0.006f * (i % 3));
                var phase = i * 1.7f;
                var path = new VectorPath();
                const int steps = 18;
                for (var k = 0; k <= steps; k++)
                {
                    var t = k / (float)steps;
                    var x = x0 + MathF.Sin(t * 5.2f + phase) * wave;
                    var y = s * (0.17f + 0.66f * t);        // short enough to stay inside the rounded corners
                    if (k == 0) path.MoveTo(x, y); else path.LineTo(x, y);
                }
                var dark = i % 3 != 1;
                c.Stroke(path, MathF.Max(1f, s * (dark ? 0.007f : 0.005f)), Brush.Solid(dark ? Rgba.FromHex(0x24120a).WithAlpha(0.32f) : Rgba.FromHex(0xc8905a).WithAlpha(0.16f)), LineCap.Round);
            }
        }

        // the pool of light from the lamp, low on the right
        c.FillRoundRect(tile, radius, Brush.Radial(new Vector2(s * 0.8f, s * 0.84f), s * 0.78f,
            (0f, Rgba.FromHex(0xffc774).WithAlpha(small ? 0.34f : 0.42f)), (0.55f, Rgba.FromHex(0xff9d3c).WithAlpha(0.12f)), (1f, Rgba.FromHex(0xff9d3c).WithAlpha(0f))));
        // a thin lit edge along the top and a darker one along the bottom, as on a bevel
        c.StrokeRoundRect(tile.Inflate(-s * 0.006f), radius, MathF.Max(1f, s * 0.012f), Brush.Linear(new Vector2(0, tile.Y), new Vector2(0, tile.Bottom),
            (0f, Rgba.FromHex(0xffe3b8).WithAlpha(0.4f)), (0.4f, Rgba.White.WithAlpha(0f)), (1f, Rgba.Black.WithAlpha(0.45f))));

        // ---- the sheet of paper
        var centre = new Vector2(s * 0.5f, s * 0.515f);
        var turn = -6f * MathF.PI / 180f;
        var cos = MathF.Cos(turn);
        var sin = MathF.Sin(turn);
        Vector2 At(float x, float y) => centre + new Vector2(x * cos - y * sin, x * sin + y * cos) * s;

        const float halfW = 0.255f;
        const float halfH = 0.315f;
        var fold = small ? 0.19f : 0.175f;
        var outline = new[]
        {
            At(-halfW, -halfH), At(halfW - fold, -halfH), At(halfW, -halfH + fold), At(halfW, halfH), At(-halfW, halfH),
        };
        var sheet = VectorPath.Polygon(outline);
        c.DropShadow(sheet, -s * 0.022f, -s * 0.026f, small ? s * 0.03f : s * 0.05f, Rgba.Black.WithAlpha(0.5f));
        c.Fill(sheet, Brush.Linear(At(-halfW, -halfH), At(halfW, halfH), (0f, Rgba.FromHex(0xfdf6e3)), (1f, Rgba.FromHex(0xe6d8b8))));
        c.Stroke(sheet, MathF.Max(1f, s * 0.008f), Brush.Solid(Rgba.FromHex(0x9c8a64).WithAlpha(0.85f)), LineCap.Round);

        // ruled lines of writing (fewer, and heavier, when the icon is tiny)
        var lines = small ? 3 : 5;
        var ink = Brush.Solid(Rgba.FromHex(0x6d5d3f).WithAlpha(small ? 0.75f : 0.62f));
        var lineWidth = MathF.Max(1f, s * (small ? 0.03f : 0.02f));
        for (var i = 0; i < lines; i++)
        {
            var y = -halfH + 0.2f + i * ((halfH * 2f - 0.3f) / (lines - 1));
            var right = i == lines - 1 ? 0.02f : halfW - 0.07f;
            var p0 = At(-halfW + 0.065f, y);
            var p1 = At(right, y);
            c.Line(p0.X, p0.Y, p1.X, p1.Y, lineWidth, ink, LineCap.Round);
        }

        // the folded corner: the flap lies over the sheet, a little darker where it turns
        var flap = VectorPath.Polygon(new[] { At(halfW - fold, -halfH), At(halfW, -halfH + fold), At(halfW - fold, -halfH + fold) });
        c.DropShadow(flap, -s * 0.008f, -s * 0.01f, s * 0.02f, Rgba.Black.WithAlpha(0.35f));
        c.Fill(flap, Brush.Linear(At(halfW - fold, -halfH), At(halfW - fold, -halfH + fold), (0f, Rgba.FromHex(0xf3e8cb)), (1f, Rgba.FromHex(0xd9c79c))));
        c.Stroke(flap, MathF.Max(1f, s * 0.007f), Brush.Solid(Rgba.FromHex(0x9c8a64).WithAlpha(0.8f)), LineCap.Round);
        return pic;
    }

    /// <summary>The contents of the icon file: every size in <see cref="Sizes"/>.</summary>
    public static byte[] IcoFile() => IcoEncoder.Encode(Sizes.Select(Paint).ToList());
}
