using System.Numerics;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;

namespace WalnutDesk.Rendering.Room;

/// <summary>The things in the room a person can point at. A picture of the room comes with a map saying which of these is under each pixel.</summary>
public enum RoomObject : ushort
{
    Desk = 0,
    Console = 1,
    ControlPanel = 2,
    PostBox = 3,
    AllAppsPlate = 4,
    DrawerHandle = 5,
    /// <summary>The leather notebook lying on the left of the desk; it opens the settings.</summary>
    Notebook = 6,
}

/// <summary>How the room looks: the numbers behind the wood, the lamp and the amount of care taken.</summary>
public sealed record RoomLook
{
    public int Seed { get; init; } = 20260;
    public float PlankWidthCm { get; init; } = 17f;
    public float WoodTone { get; init; } = 0.45f;
    public float Grain { get; init; } = 1f;
    public bool StainRings { get; init; } = true;
    public float LampIntensity { get; init; } = 1f;
    /// <summary>0 is a nearly white lamp, 1 a deep amber one.</summary>
    public float LampWarmth { get; init; } = 0.42f;
    /// <summary>The lamp stands at the lower right of the view (shadows fall up and to the left), or at the lower left when this is false.</summary>
    public bool LampOnRight { get; init; } = true;
    /// <summary>How much light the room gives besides the lamp, 0..1.</summary>
    public float Ambient { get; init; } = 0.35f;
    public int ShadowSteps { get; init; } = 28;
    public bool SoftShadows { get; init; } = true;
    /// <summary>How soft the edges of shadows are when <see cref="SoftShadows"/> is on: 0 is nearly sharp, 1 is very soft. The usual look is 0.6.</summary>
    public float ShadowSoftness { get; init; } = 0.6f;
    /// <summary>Draws the fine fibres of the wood. Without them the grain is smoother (and a little quicker to draw).</summary>
    public bool FineDetail { get; init; } = true;
    public bool Antialias { get; init; } = true;
    /// <summary>The picture of the drawer's front and handle along the bottom edge of the desk.</summary>
    public bool ShowDrawer { get; init; } = true;
}

/// <summary>
/// A picture painted on one flat face of an object (a brass plate's lettering, the console's lit display). The tracer places it on the face, so it is lit and seen
/// in perspective like the face it is on. Where the picture is see-through the object's own surface shows.
/// </summary>
public sealed class FaceTexture
{
    private readonly Vector4[] _texels;

    public FaceTexture(PixelBuffer image, bool glows = false, float glowStrength = 1f)
    {
        Width = Math.Max(1, image.Width);
        Height = Math.Max(1, image.Height);
        Glows = glows;
        GlowStrength = glowStrength;
        _texels = new Vector4[Width * Height];
        var lut = Srgb.ToLinearTable;
        for (var i = 0; i < _texels.Length && i < image.Pixels.Length; i++)
        {
            var p = image.Pixels[i];
            var a = (int)(p >> 24);
            if (a == 0) continue;
            // the picture holds colour already multiplied by alpha; keep it that way, in linear light (so blending with the surface under it needs no division)
            var r = lut[Unpremultiply((int)((p >> 16) & 255), a)] * (a / 255f);
            var g = lut[Unpremultiply((int)((p >> 8) & 255), a)] * (a / 255f);
            var b = lut[Unpremultiply((int)(p & 255), a)] * (a / 255f);
            _texels[i] = new Vector4(r, g, b, a / 255f);
        }
    }

    public int Width { get; }
    public int Height { get; }
    /// <summary>The picture gives off light (a lit display) instead of being printed on the surface.</summary>
    public bool Glows { get; }
    public float GlowStrength { get; }

    private static int Unpremultiply(int c, int a) => Math.Min(255, (c * 255 + a / 2) / a);

    /// <summary>Colour (premultiplied, linear light) and alpha at a place on the picture, u and v each 0..1 from the top left.</summary>
    internal Vector4 Sample(float u, float v)
    {
        var x = u * Width - 0.5f;
        var y = v * Height - 0.5f;
        var x0 = (int)MathF.Floor(x);
        var y0 = (int)MathF.Floor(y);
        var fx = x - x0;
        var fy = y - y0;
        var a = Texel(x0, y0);
        var b = Texel(x0 + 1, y0);
        var c = Texel(x0, y0 + 1);
        var d = Texel(x0 + 1, y0 + 1);
        return (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy;
    }

    private Vector4 Texel(int x, int y)
    {
        x = Math.Clamp(x, 0, Width - 1);
        y = Math.Clamp(y, 0, Height - 1);
        return _texels[y * Width + x];
    }
}

/// <summary>Conversion between the colours in a picture and the light they stand for.</summary>
internal static class Srgb
{
    public static readonly float[] ToLinearTable = BuildToLinear();
    private static readonly byte[] FromLinear = BuildFromLinear();
    private const int Steps = 8192;

    private static float[] BuildToLinear()
    {
        var t = new float[256];
        for (var i = 0; i < 256; i++)
        {
            var c = i / 255f;
            t[i] = c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
        }
        return t;
    }

    private static byte[] BuildFromLinear()
    {
        var t = new byte[Steps + 1];
        for (var i = 0; i <= Steps; i++) t[i] = (byte)Math.Clamp((int)MathF.Round(Encode(i / (float)Steps) * 255f), 0, 255);
        return t;
    }

    public static float Encode(float l) => l <= 0.0031308f ? l * 12.92f : 1.055f * MathF.Pow(l, 1f / 2.4f) - 0.055f;

    /// <summary>Linear light 0..1 to a display colour 0..1 as a fine fraction (for dithering before the final rounding).</summary>
    public static float EncodeFast(float l)
    {
        l = Math.Clamp(l, 0f, 1f) * Steps;
        var i = (int)l;
        if (i >= Steps) return FromLinear[Steps] / 255f;
        var f = l - i;
        return (FromLinear[i] + (FromLinear[i + 1] - FromLinear[i]) * f) / 255f;
    }
}

/// <summary>The face pictures a room is drawn with, by slot.</summary>
public sealed class RoomTextures
{
    private readonly Dictionary<int, FaceTexture> _map = new();
    public static readonly RoomTextures None = new();

    public void Set(int slot, FaceTexture texture) => _map[slot] = texture;
    public bool TryGet(int slot, out FaceTexture texture) => _map.TryGetValue(slot, out texture!);
    public RoomTextures Clone()
    {
        var c = new RoomTextures();
        foreach (var kv in _map) c._map[kv.Key] = kv.Value;
        return c;
    }

    public const int ConsoleFace = 1;
    public const int ControlPanelPlate = 2;
    public const int ControlPanelDeck = 3;
    public const int PostBoxPlate = 4;
    public const int PostBoxSlot = 5;
    public const int AllAppsPlate = 6;
    public const int ConsoleDisplay = 7;
    public const int NotebookCover = 8;
}

/// <summary>
/// How the room is looked at: from above and in front, with parallel sight lines (so the planks run straight up the screen and a flat sheet laid on the desk is a plain
/// rectangle), tilted enough that the fronts of the things standing along the back of the desk can be seen. A point that is higher above the desk appears higher up the
/// screen, by <see cref="Shear"/> times its height.
/// </summary>
public sealed class RoomView
{
    public RoomView(int width, int height, float pixelsPerCm, float shear, float centerX = 0f, float centerZ = 0f)
    {
        Width = Math.Max(1, width);
        Height = Math.Max(1, height);
        PixelsPerCm = Math.Max(0.5f, pixelsPerCm);
        Shear = Math.Clamp(shear, 0f, 2f);
        CenterX = centerX;
        CenterZ = centerZ;
    }

    public int Width { get; }
    public int Height { get; }
    public float PixelsPerCm { get; }
    public float Shear { get; }
    /// <summary>The place on the desk that is in the middle of the screen (across, then towards the viewer), in centimetres.</summary>
    public float CenterX { get; }
    public float CenterZ { get; }

    public float WidthCm => Width / PixelsPerCm;
    public float HeightCm => Height / PixelsPerCm;
    public float Left => CenterX - WidthCm / 2f;
    public float Right => CenterX + WidthCm / 2f;
    /// <summary>The back edge of the view on the desk (the top of the screen).</summary>
    public float Back => CenterZ - HeightCm / 2f;
    /// <summary>The front edge of the view on the desk (the bottom of the screen).</summary>
    public float Front => CenterZ + HeightCm / 2f;

    /// <summary>The usual view of a screen: the desk about 90 centimetres across whatever the shape of the screen, with more of the desk shown on a wider or taller one.</summary>
    public static RoomView ForScreen(int width, int height)
    {
        var ppc = Math.Min(width / 84f, height / 56f);
        return new RoomView(width, height, ppc, RestShear);
    }

    /// <summary>How the usual view tilts. A picture fixed to an upright face is painted with this much of its height, so that it looks undistorted on the screen.</summary>
    public const float RestShear = 0.52f;

    public RoomView WithSize(int width, int height) => new(width, height, PixelsPerCm * width / Width, Shear, CenterX, CenterZ);

    /// <summary>Where a point in the room falls on the screen, in pixels.</summary>
    public Vector2 Project(Vector3 p) =>
        new(Width * 0.5f + (p.X - CenterX) * PixelsPerCm, Height * 0.5f + (p.Z - CenterZ - Shear * p.Y) * PixelsPerCm);

    /// <summary>The place on the desk (height 0) that is under a screen point.</summary>
    public Vector2 DeskAt(float sx, float sy) =>
        new(CenterX + (sx - Width * 0.5f) / PixelsPerCm, CenterZ + (sy - Height * 0.5f) / PixelsPerCm);

    /// <summary>The screen rectangle covered by a box standing in the room.</summary>
    public RectF ScreenBounds(Vector3 min, Vector3 max)
    {
        var lo = new Vector2(float.MaxValue);
        var hi = new Vector2(float.MinValue);
        for (var i = 0; i < 8; i++)
        {
            var p = Project(new Vector3((i & 1) == 0 ? min.X : max.X, (i & 2) == 0 ? min.Y : max.Y, (i & 4) == 0 ? min.Z : max.Z));
            lo = Vector2.Min(lo, p);
            hi = Vector2.Max(hi, p);
        }
        return RectF.FromLtrb(lo.X, lo.Y, hi.X, hi.Y);
    }
}

/// <summary>A drawn room: the picture, which object is under each pixel, and where on the screen each object and face picture is.</summary>
public sealed class RoomImage
{
    public RoomImage(PixelBuffer picture, ushort[] owners, RoomView view, IReadOnlyDictionary<RoomObject, RectI> bounds,
        IReadOnlyDictionary<int, RectF> faces, RoomLighting lighting)
    {
        Picture = picture;
        Owners = owners;
        View = view;
        Bounds = bounds;
        Faces = faces;
        Lighting = lighting;
    }

    public PixelBuffer Picture { get; }
    public ushort[] Owners { get; }
    public RoomView View { get; }
    public IReadOnlyDictionary<RoomObject, RectI> Bounds { get; }
    /// <summary>Where each face picture (by <see cref="RoomTextures"/> slot) lies on the screen, in pixels.</summary>
    public IReadOnlyDictionary<int, RectF> Faces { get; }
    public RoomLighting Lighting { get; }
    public int Width => Picture.Width;
    public int Height => Picture.Height;

    public RoomObject ObjectAt(int x, int y) =>
        x < 0 || y < 0 || x >= Width || y >= Height ? RoomObject.Desk : (RoomObject)Owners[y * Width + x];
}

/// <summary>Where the lamp is, so that things drawn over the room (sheets of paper) can throw their shadows the way the room's own shadows fall.</summary>
public sealed record RoomLighting(Vector3 LampPosition, Vector2 ShadowDirectionOnScreen, float LampHeightCm);
