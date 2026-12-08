using System.Numerics;
using WalnutDesk.Core.Geometry;

namespace WalnutDesk.Rendering.Stage.Furniture;

/// <summary>
/// The wood the furniture is made of: the person's own choice in Settings (the room's wood), so that a drawer, a bookcase and the desk they stand on are one walnut.
/// The default is the settings' default.
/// </summary>
/// <param name="Seed">Seeds the wood: the same number always gives the same grain.</param>
/// <param name="Tone">0 is a light walnut, 1 a very dark one.</param>
/// <param name="Grain">How strong the grain is (1 is usual).</param>
public readonly record struct WoodFinish(int Seed, float Tone, float Grain)
{
    public static WoodFinish Default => new(20260, 0.45f, 1f);
}

/// <summary>Small helpers every piece of furniture is built with. Everything is placed by where it lands on the picture (pixels from the top left), at a depth in front of the face.</summary>
internal sealed class FurnitureKit
{
    public FurnitureKit(StageScene scene)
    {
        Scene = scene;
    }

    public StageScene Scene { get; }
    public StageCamera Cam => Scene.Camera;

    public int M(StageMaterial m) => Scene.Material(m);

    /// <summary>
    /// A scene with the usual camera and lamp for a piece of furniture standing on the desk: seen from a little above the middle and well back, lit by the warm lamp from the
    /// upper left, with the desk under the bottom edge of the front catching the soft shadow.
    /// </summary>
    /// <param name="floorPx">The row of the picture where the front of the piece meets the desk.</param>
    /// <param name="floorZ">How far in front of the face plane that meeting is.</param>
    /// <param name="wood">The wood it is made of.</param>
    public static StageScene NewScene(int width, int height, float floorPx, float floorZ, WoodFinish wood, float keyPower = 1.85f, float ambient = 0.15f)
    {
        var camera = new StageCamera(width, height, new Vector3(width * 0.48f, height * 1.34f, width * 1.62f));
        var look = new StageLook
        {
            KeyPosition = new Vector3(width * 0.10f, height * 1.75f, width * 1.15f),
            KeyPower = keyPower,
            UnitsPerCm = width / 42f,
            FloorY = camera.Place(width / 2f, floorPx, floorZ).Y,
            FloorShadow = 0.66f,
            Ambient = ambient,
            Seed = wood.Seed,
            WoodTone = wood.Tone,
            Grain = wood.Grain,
        };
        return new StageScene(camera, look);
    }

    /// <summary>A box whose front face lies at depth <paramref name="front"/> and lands exactly on <paramref name="r"/> on the picture; it goes back <paramref name="depth"/>.</summary>
    public StageBody Slab(StageBody body, RectF r, float front, float depth, float round, StageMaterial material)
    {
        var (c, h) = Cam.FrontBox(r, front, depth);
        return body.Box(c, h, round, M(material));
    }

    public StageBody CarveSlab(StageBody body, RectF r, float front, float depth, float round)
    {
        var (c, h) = Cam.FrontBox(r, front, depth);
        return body.CarveBox(c, h, round);
    }

    /// <summary>A round disc or drum facing the viewer whose front face, at depth <paramref name="front"/>, is centred on the picture at (px, py) with this radius (in pixels on the picture).</summary>
    public StageBody Drum(StageBody body, float px, float py, float radius, float front, float depth, float round, StageMaterial material)
    {
        var c = Cam.Place(px, py, front);
        var k = Cam.Scale(front);
        return body.Cylinder(StageAxis.Z, new Vector3(c.X, c.Y, front - depth / 2f), radius / k, depth / 2f, round, M(material));
    }

    public StageBody Ring(StageBody body, float px, float py, float ring, float tube, float z, StageMaterial material)
    {
        var c = Cam.Place(px, py, z);
        var k = Cam.Scale(z);
        return body.Torus(StageAxis.Z, new Vector3(c.X, c.Y, z), ring / k, tube, M(material));
    }

    public StageBody CarveDrum(StageBody body, float px, float py, float radius, float front, float depth)
    {
        var c = Cam.Place(px, py, front);
        var k = Cam.Scale(front);
        return body.CarveCylinder(StageAxis.Z, new Vector3(c.X, c.Y, front - depth / 2f), radius / k, depth / 2f);
    }

    /// <summary>A flat picture printed on a face that looks at the viewer, at depth <paramref name="z"/>, covering <paramref name="r"/> on the picture.</summary>
    public StageDecal Print(RectF r, float z, Room.FaceTexture texture, int? material = null)
    {
        var a = Cam.Place(r.X, r.Y, z);
        var b = Cam.Place(r.Right, r.Bottom, z);
        return new StageDecal
        {
            Origin = new Vector3(a.X, a.Y, z), U = Vector3.UnitX, V = -Vector3.UnitY, Width = Math.Max(0.01f, b.X - a.X), Height = Math.Max(0.01f, a.Y - b.Y),
            Texture = texture, Material = material,
        };
    }
}

/// <summary>Builds the text a plan is known by (see the plans' Signature).</summary>
internal sealed class SignatureBuilder
{
    private readonly System.Text.StringBuilder _sb;

    public SignatureBuilder(string kind) { _sb = new System.Text.StringBuilder(kind, 256).Append('|'); }

    public SignatureBuilder Num(float v) { _sb.Append(v.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)).Append(';'); return this; }
    public SignatureBuilder Int(int v) { _sb.Append(v).Append(';'); return this; }
    public SignatureBuilder Tag(string t) { _sb.Append(t).Append(';'); return this; }
    public SignatureBuilder Rect(RectF r) => Num(r.X).Num(r.Y).Num(r.Width).Num(r.Height);
    public SignatureBuilder Rects(IEnumerable<RectF> rs) { foreach (var r in rs) Rect(r); _sb.Append('/'); return this; }
    public SignatureBuilder Colours(IEnumerable<Vector3> cs) { foreach (var c in cs) Num(c.X * 100f).Num(c.Y * 100f).Num(c.Z * 100f); _sb.Append('/'); return this; }
    /// <summary>The wood, to a hundredth (a tone of 0.45 and one of 0.46 are two pictures).</summary>
    public SignatureBuilder Wood(WoodFinish w) => Tag("wood").Int(w.Seed).Num(w.Tone * 100f).Num(w.Grain * 100f);
    public override string ToString() => _sb.ToString();
}

internal static class RectExtensions
{
    /// <summary>The rectangle made bigger by <paramref name="dx"/> on the left and right and <paramref name="dy"/> above and below.</summary>
    public static RectF Grow(this RectF r, float dx, float dy) => RectF.FromLtrb(r.X - dx, r.Y - dy, r.Right + dx, r.Bottom + dy);
}
