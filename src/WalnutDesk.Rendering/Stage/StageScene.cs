using System.Numerics;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Rendering.Room;

namespace WalnutDesk.Rendering.Stage;

public enum StageShape : byte { Box, Cylinder, Sphere, Torus }

public enum StageAxis : byte { X, Y, Z }

/// <summary>How a surface is finished beyond its plain colour: the fibres of wood, the lines left by brushing, fine grain, ribs, the nap of felt, the ruling of paper.</summary>
public enum StagePattern : byte { None, Wood, Brushed, Grain, Ridges, Felt, Paper }

/// <summary>What a solid thing is made of. Colours are in linear light.</summary>
public sealed record StageMaterial
{
    public Vector3 Albedo { get; init; } = new(0.5f);
    /// <summary>How tight the shine is (a bigger number is a smaller, sharper highlight).</summary>
    public float Shininess { get; init; } = 24f;
    public float Specular { get; init; } = 0.25f;
    /// <summary>0 for paint, wood and plastic, 1 for bare metal: the shine takes the colour of the surface instead of the colour of the light.</summary>
    public float Metal { get; init; }
    /// <summary>How much of the room is mirrored in it.</summary>
    public float Reflect { get; init; }
    /// <summary>Light given off (an indicator lamp, a lit display).</summary>
    public Vector3 Emission { get; init; }
    /// <summary>Less than 1 is glass: what is behind it shows through.</summary>
    public float Alpha { get; init; } = 1f;
    public StagePattern Pattern { get; init; }
    /// <summary>The size of one repeat of the pattern, in the scene's units.</summary>
    public float PatternSize { get; init; } = 6f;
    public float PatternStrength { get; init; } = 0.5f;
    /// <summary>The way the grain or the ribs run.</summary>
    public StageAxis PatternAxis { get; init; } = StageAxis.Y;
    public int Seed { get; init; } = 1;
}

/// <summary>One simple solid. The distance to it is exact enough to walk a sight line along.</summary>
internal struct StagePart
{
    public StageShape Shape;
    public StageAxis Axis;
    public int Material;
    public Vector3 C;
    /// <summary>Box: half the size on each side. Cylinder: radius, half the length. Sphere: radius. Torus: the radius of the ring, the radius of its tube.</summary>
    public Vector3 H;
    public float R;
    public bool Rotated;
    public Vector3 Rx, Ry, Rz;
    public Vector3 Min, Max;

    public readonly float Distance(Vector3 p)
    {
        var d = p - C;
        if (Rotated) d = new Vector3(Vector3.Dot(Rx, d), Vector3.Dot(Ry, d), Vector3.Dot(Rz, d));
        switch (Shape)
        {
            case StageShape.Box:
            {
                var qx = MathF.Abs(d.X) - (H.X - R);
                var qy = MathF.Abs(d.Y) - (H.Y - R);
                var qz = MathF.Abs(d.Z) - (H.Z - R);
                var ox = MathF.Max(qx, 0f);
                var oy = MathF.Max(qy, 0f);
                var oz = MathF.Max(qz, 0f);
                return MathF.Sqrt(ox * ox + oy * oy + oz * oz) + MathF.Min(MathF.Max(qx, MathF.Max(qy, qz)), 0f) - R;
            }
            case StageShape.Sphere:
                return d.Length() - H.X;
            default:
            {
                float a, b, ax;
                switch (Axis)
                {
                    case StageAxis.X: a = d.Y; b = d.Z; ax = d.X; break;
                    case StageAxis.Y: a = d.X; b = d.Z; ax = d.Y; break;
                    default: a = d.X; b = d.Y; ax = d.Z; break;
                }
                var rho = MathF.Sqrt(a * a + b * b);
                if (Shape == StageShape.Torus)
                {
                    var t = rho - H.X;
                    return MathF.Sqrt(t * t + ax * ax) - H.Y;
                }
                var radial = rho - (H.X - R);
                var axial = MathF.Abs(ax) - (H.Y - R);
                var or = MathF.Max(radial, 0f);
                var oa = MathF.Max(axial, 0f);
                return MathF.Sqrt(or * or + oa * oa) + MathF.Min(MathF.Max(radial, axial), 0f) - R;
            }
        }
    }

    public readonly float BoxDistance(Vector3 p)
    {
        var dx = MathF.Max(MathF.Max(Min.X - p.X, p.X - Max.X), 0f);
        var dy = MathF.Max(MathF.Max(Min.Y - p.Y, p.Y - Max.Y), 0f);
        var dz = MathF.Max(MathF.Max(Min.Z - p.Z, p.Z - Max.Z), 0f);
        return MathF.Sqrt(dx * dx + dy * dy + dz * dz);
    }
}

/// <summary>A picture printed on one flat face of a body: a plate's lettering, a dial's numbers, a lit display.</summary>
public sealed class StageDecal
{
    public required Vector3 Origin { get; init; }
    /// <summary>Unit vector along the top edge of the picture.</summary>
    public required Vector3 U { get; init; }
    /// <summary>Unit vector down the left edge of the picture.</summary>
    public required Vector3 V { get; init; }
    public required float Width { get; init; }
    public required float Height { get; init; }
    public required FaceTexture Texture { get; init; }
    /// <summary>Where the picture is solid the surface is this material instead (a brass plate on dark metal). Index into the scene's materials.</summary>
    public int? Material { get; init; }
    /// <summary>How far from the plane of the picture a surface may be and still carry it.</summary>
    public float Reach { get; init; } = 0.8f;
    internal Vector3 Normal => Vector3.Normalize(Vector3.Cross(U, V));
}

/// <summary>Something standing in the scene: solids joined together, with parts cut out of them, and the pictures printed on them. A sight line hits the nearest body.</summary>
public sealed class StageBody
{
    internal readonly List<StagePart> Adds = new();
    internal readonly List<StagePart> Carves = new();
    internal readonly List<StageDecal> Decals = new();
    private readonly StageScene _scene;

    internal StageBody(StageScene scene, int id, string name)
    {
        _scene = scene;
        Id = id;
        Name = name;
    }

    /// <summary>What a pointer or a picture map calls this body: 1 for the first, and so on (0 is "nothing here").</summary>
    public int Id { get; }
    public string Name { get; }
    internal bool Hidden { get; set; }

    public StageBody Box(Vector3 centre, Vector3 half, float round, int material, Quaternion? turn = null) => Add(Make(StageShape.Box, StageAxis.Z, centre, half, round, material, turn), false);

    /// <summary>A round bar or disc: <paramref name="axis"/> is the way it points, its length is twice <paramref name="halfLength"/>.</summary>
    public StageBody Cylinder(StageAxis axis, Vector3 centre, float radius, float halfLength, float round, int material, Quaternion? turn = null) =>
        Add(Make(StageShape.Cylinder, axis, centre, new Vector3(radius, halfLength, 0f), round, material, turn), false);

    public StageBody Sphere(Vector3 centre, float radius, int material) => Add(Make(StageShape.Sphere, StageAxis.Z, centre, new Vector3(radius, 0f, 0f), 0f, material, null), false);

    /// <summary>A ring: <paramref name="ring"/> is the radius of the ring itself and <paramref name="tube"/> the radius of the stuff it is made of.</summary>
    public StageBody Torus(StageAxis axis, Vector3 centre, float ring, float tube, int material, Quaternion? turn = null) =>
        Add(Make(StageShape.Torus, axis, centre, new Vector3(ring, tube, 0f), 0f, material, turn), false);

    public StageBody CarveBox(Vector3 centre, Vector3 half, float round, Quaternion? turn = null) => Add(Make(StageShape.Box, StageAxis.Z, centre, half, round, 0, turn), true);

    public StageBody CarveCylinder(StageAxis axis, Vector3 centre, float radius, float halfLength, float round = 0f) =>
        Add(Make(StageShape.Cylinder, axis, centre, new Vector3(radius, halfLength, 0f), round, 0, null), true);

    public StageBody Print(StageDecal decal)
    {
        Decals.Add(decal);
        return this;
    }

    private StageBody Add(StagePart part, bool carve)
    {
        if (carve) Carves.Add(part); else Adds.Add(part);
        _scene.Touch();
        return this;
    }

    private static StagePart Make(StageShape shape, StageAxis axis, Vector3 centre, Vector3 half, float round, int material, Quaternion? turn)
    {
        var part = new StagePart { Shape = shape, Axis = axis, Material = material, C = centre, H = half };
        switch (shape)
        {
            case StageShape.Box:
                part.R = Math.Clamp(round, 0f, Math.Min(half.X, Math.Min(half.Y, half.Z)));
                break;
            case StageShape.Cylinder:
                part.R = Math.Clamp(round, 0f, Math.Min(half.X, half.Y));
                break;
        }

        // the box that holds it
        Vector3 reach = shape switch
        {
            StageShape.Box => half,
            StageShape.Sphere => new Vector3(half.X),
            StageShape.Torus => Radial(axis, half.X + half.Y, half.Y),
            _ => Radial(axis, half.X, half.Y),
        };
        if (turn is { } q && q != Quaternion.Identity)
        {
            part.Rotated = true;
            var inverse = Matrix4x4.CreateFromQuaternion(Quaternion.Inverse(q));
            // System.Numerics lays matrices out for row vectors: v * M. For local = M^-1 * d with column vectors the rows to use are the columns of that matrix.
            part.Rx = new Vector3(inverse.M11, inverse.M21, inverse.M31);
            part.Ry = new Vector3(inverse.M12, inverse.M22, inverse.M32);
            part.Rz = new Vector3(inverse.M13, inverse.M23, inverse.M33);
            var r = reach.Length();
            reach = new Vector3(r);
        }
        part.Min = centre - reach;
        part.Max = centre + reach;
        return part;
    }

    private static Vector3 Radial(StageAxis axis, float radius, float halfLength) => axis switch
    {
        StageAxis.X => new Vector3(halfLength, radius, radius),
        StageAxis.Y => new Vector3(radius, halfLength, radius),
        _ => new Vector3(radius, radius, halfLength),
    };
}

/// <summary>
/// The eye. The plane <c>z = 0</c> is the face of the thing being looked at, and a point on it lands on the pixel with the same coordinates (x across, y up from the
/// bottom), so a layout worked out in pixels is also a layout in the scene. The eye is in front of it and above it, looking down a little; the picture's plane stays
/// parallel to the face (like a view camera with its lens shifted), so the faces of the furniture keep their shape and upright lines stay upright.
/// </summary>
public sealed class StageCamera
{
    public StageCamera(int width, int height, Vector3 eye)
    {
        Width = Math.Max(1, width);
        Height = Math.Max(1, height);
        Eye = eye;
    }

    public int Width { get; }
    public int Height { get; }
    public Vector3 Eye { get; }

    /// <summary>How much bigger than on the face something looks at depth <paramref name="z"/> (nearer to the eye is bigger).</summary>
    public float Scale(float z) => Eye.Z / (Eye.Z - z);

    /// <summary>Where a point of the scene lands on the picture, in pixels from the top left.</summary>
    public Vector2 Project(Vector3 p)
    {
        var k = Scale(p.Z);
        return new Vector2(Eye.X + (p.X - Eye.X) * k, Height - (Eye.Y + (p.Y - Eye.Y) * k));
    }

    /// <summary>The place at depth <paramref name="z"/> that lands on the picture at (px, py): the opposite of <see cref="Project"/>.</summary>
    public Vector2 Place(float px, float py, float z)
    {
        var k = Scale(z);
        return new Vector2(Eye.X + (px - Eye.X) / k, Eye.Y + ((Height - py) - Eye.Y) / k);
    }

    /// <summary>The scene's box (x, y, depth) whose front face, at depth <paramref name="front"/>, lands exactly on the picture's rectangle.</summary>
    public (Vector3 Centre, Vector3 Half) FrontBox(RectF r, float front, float depth)
    {
        var a = Place(r.X, r.Y, front);
        var b = Place(r.Right, r.Bottom, front);
        var x0 = Math.Min(a.X, b.X);
        var x1 = Math.Max(a.X, b.X);
        var y0 = Math.Min(a.Y, b.Y);
        var y1 = Math.Max(a.Y, b.Y);
        return (new Vector3((x0 + x1) / 2f, (y0 + y1) / 2f, front - depth / 2f), new Vector3((x1 - x0) / 2f, (y1 - y0) / 2f, depth / 2f));
    }

    /// <summary>The rectangle on the picture that something drawn flat at depth <paramref name="z"/> over <paramref name="r"/> (given as on the face) lands on.</summary>
    public RectF Cover(RectF r, float z)
    {
        var a = Project(new Vector3(r.X, Height - r.Y, z));
        var b = Project(new Vector3(r.Right, Height - r.Bottom, z));
        return RectF.FromLtrb(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
    }

    internal Vector3 Direction(float px, float py)
    {
        var q = new Vector3(px, Height - py, 0f);
        return Vector3.Normalize(q - Eye);
    }
}

/// <summary>The light in a scene and how carefully it is worked out.</summary>
public sealed record StageLook
{
    public Vector3 KeyPosition { get; init; } = new(0f, 400f, 600f);
    public Vector3 KeyColor { get; init; } = new(1.00f, 0.86f, 0.68f);
    public float KeyPower { get; init; } = 2.1f;
    /// <summary>The light that fills the shadows comes from this way (towards the light).</summary>
    public Vector3 FillDirection { get; init; } = Vector3.Normalize(new Vector3(0.35f, 0.25f, 1f));
    public Vector3 FillColor { get; init; } = new(0.78f, 0.70f, 0.62f);
    public float FillPower { get; init; } = 0.34f;
    public float Ambient { get; init; } = 0.16f;
    /// <summary>How many units of the scene make a centimetre of the thing it shows. Sets the size of corners and of the grain.</summary>
    public float UnitsPerCm { get; init; } = 12f;
    /// <summary>The height of the desk the furniture stands on. It is not drawn; only the shadows on it are. NaN: no shadows on a desk.</summary>
    public float FloorY { get; init; } = float.NaN;
    public float FloorShadow { get; init; } = 0.62f;
    public float ShadowSoftness { get; init; } = 0.55f;
    public int ShadowSteps { get; init; } = 26;
    public bool Antialias { get; init; } = true;
    public int Seed { get; init; } = 20260;
    public float WoodTone { get; init; } = 0.45f;
    public float Grain { get; init; } = 1f;
}

/// <summary>Everything in a picture of furniture: the eye, the light, the materials and the bodies.</summary>
public sealed class StageScene
{
    private readonly List<StageMaterial> _materials = new();
    private readonly List<StageBody> _bodies = new();
    private int _version;

    public StageScene(StageCamera camera, StageLook look)
    {
        Camera = camera;
        Look = look;
        _materials.Add(new StageMaterial());
    }

    public StageCamera Camera { get; }
    public StageLook Look { get; }
    public IReadOnlyList<StageMaterial> Materials => _materials;
    public IReadOnlyList<StageBody> Bodies => _bodies;
    internal int Version => _version;

    internal void Touch() => _version++;

    public int Material(StageMaterial material)
    {
        var at = _materials.IndexOf(material);
        if (at >= 0) return at;
        _materials.Add(material);
        return _materials.Count - 1;
    }

    public StageBody Body(string name)
    {
        var body = new StageBody(this, _bodies.Count + 1, name);
        _bodies.Add(body);
        _version++;
        return body;
    }

    /// <summary>
    /// The same furniture seen from another eye: a scene that shares these bodies and materials (looking changes nothing in them) and the light, with another camera.
    /// Everything on the face plane stays where it is; what stands out in front of it, or sinks behind it, moves against it as the eye moves. Used by the pictures made for
    /// the documents, to show that the pieces really have depth. The two scenes must not be changed afterwards.
    /// </summary>
    public StageScene Viewed(StageCamera camera)
    {
        var other = new StageScene(camera, Look);
        other._materials.Clear();
        other._materials.AddRange(_materials);
        other._bodies.AddRange(_bodies);
        other._version = _version;
        return other;
    }
}
