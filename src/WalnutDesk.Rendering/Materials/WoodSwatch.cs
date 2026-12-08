using System.Numerics;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Rendering.Room;

namespace WalnutDesk.Rendering.Materials;

/// <summary>Which way the grain of a swatch of wood runs.</summary>
public enum GrainDirection { Vertical, Horizontal }

/// <summary>
/// A piece of the desk's own walnut as a flat picture, for the wooden frames of the drawer and the shelf, so the things on the desk look cut from the same boards.
/// It is lit from above (lighter at the top, darker at the bottom). Making one takes a moment (every pixel is worked out from the wood's grain), so the pictures are
/// kept: opening the drawer a second time costs nothing. A picture handed out is shared and must only be read, never drawn on.
/// </summary>
public static class WoodSwatch
{
    /// <summary>The most memory the kept pictures may use. The newest is always kept, however big.</summary>
    internal static long Budget { get; set; } = 48L * 1024 * 1024;

    private readonly record struct Key(int Width, int Height, float PixelsPerCm, int Seed, float Tone, float Grain, GrainDirection Direction, float TopLight, float BottomLight, float Exposure);

    private static readonly object Gate = new();
    private static readonly List<(Key Key, PixelBuffer Picture)> Kept = new();

    public static PixelBuffer Render(int width, int height, float pixelsPerCm = 22f, int seed = 20260, float tone = 0.45f, float grain = 1f, GrainDirection direction = GrainDirection.Horizontal,
        float topLight = 1.12f, float bottomLight = 0.78f, float exposure = 0.9f)
    {
        width = Math.Clamp(width, 1, 8192);
        height = Math.Clamp(height, 1, 8192);
        var key = new Key(width, height, pixelsPerCm, seed, tone, grain, direction, topLight, bottomLight, exposure);
        lock (Gate)
        {
            var at = Kept.FindIndex(k => k.Key == key);
            if (at >= 0)
            {
                var hit = Kept[at];
                Kept.RemoveAt(at);
                Kept.Insert(0, hit);
                return hit.Picture;
            }
        }

        var picture = Make(key);
        lock (Gate)
        {
            // another thread may have made the same one while this was being made: keep one
            var at = Kept.FindIndex(k => k.Key == key);
            if (at >= 0) return Kept[at].Picture;
            Kept.Insert(0, (key, picture));
            long total = 0;
            for (var i = 0; i < Kept.Count; i++)
            {
                total += (long)Kept[i].Picture.Width * Kept[i].Picture.Height * 4;
                if (i > 0 && total > Budget)
                {
                    Kept.RemoveRange(i, Kept.Count - i);
                    break;
                }
            }
        }
        return picture;
    }

    /// <summary>Lets go of every kept picture (the wood's look changed, or memory is wanted).</summary>
    public static void ForgetAll()
    {
        lock (Gate) Kept.Clear();
    }

    /// <summary>How many pictures are kept now (for tests).</summary>
    public static int KeptCount
    {
        get { lock (Gate) return Kept.Count; }
    }

    private static PixelBuffer Make(Key k)
    {
        var width = k.Width;
        var height = k.Height;
        var wood = new WoodMaterial(k.Seed, 13f, Math.Max(width, height) / k.PixelsPerCm + 20f, k.Tone, k.Grain, stainRings: false);
        var picture = new PixelBuffer(width, height);
        var footprint = 1f / k.PixelsPerCm;
        var pixels = picture.Pixels;

        void Row(int y)
        {
            var across = (y - height / 2f) / k.PixelsPerCm;
            var light = k.Exposure * Lerp(k.TopLight, k.BottomLight, height <= 1 ? 0f : y / (float)(height - 1));
            for (var x = 0; x < width; x++)
            {
                var along = (x - width / 2f) / k.PixelsPerCm;
                // the boards run along z, so for a horizontal grain the picture is turned a quarter
                var s = k.Direction == GrainDirection.Vertical ? wood.Sample(along, across, footprint) : wood.Sample(across, along, footprint);
                var c = s.Albedo * (light * s.Occlusion);
                pixels[y * width + x] = Rgba.Pack(1f, Encode(c.X), Encode(c.Y), Encode(c.Z));
            }
        }

        // the material is read-only once made, so rows can be worked out on all the cores at once
        if ((long)width * height >= 40_000) Parallel.For(0, height, Row);
        else
            for (var y = 0; y < height; y++) Row(y);
        return picture;
    }

    private static float Encode(float linear) => Math.Clamp(Srgb.Encode(Math.Max(0f, linear)), 0f, 1f);

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;
}
