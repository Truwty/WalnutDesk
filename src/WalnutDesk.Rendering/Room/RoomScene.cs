using System.Numerics;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Rendering.Materials;

namespace WalnutDesk.Rendering.Room;

/// <summary>What a solid part of an object is made of.</summary>
internal enum Mat : byte
{
    BlackPlastic,
    DarkMetal,
    SteelRim,
    Brass,
    RedPaint,
    DarkWalnut,
    DrawerWood,
    Rubber,
    /// <summary>Bottle-green leather, as on the cover of a notebook.</summary>
    Leather,
    /// <summary>The cut edge of a block of cream paper.</summary>
    PageEdge,
}

internal readonly record struct MatInfo(Vector3 Albedo, float Shininess, float Specular, float Metal);

internal static class Mats
{
    public static readonly MatInfo[] Table =
    {
        /* BlackPlastic */ new(new Vector3(0.026f, 0.025f, 0.024f), 34f, 0.30f, 0f),
        /* DarkMetal    */ new(new Vector3(0.060f, 0.058f, 0.056f), 40f, 0.45f, 0.35f),
        /* SteelRim     */ new(new Vector3(0.20f, 0.195f, 0.18f), 45f, 0.55f, 0.7f),
        /* Brass        */ new(new Vector3(0.62f, 0.43f, 0.15f), 60f, 0.95f, 1f),
        /* RedPaint     */ new(new Vector3(0.40f, 0.035f, 0.026f), 22f, 0.35f, 0f),
        /* DarkWalnut   */ new(new Vector3(0.080f, 0.036f, 0.018f), 24f, 0.25f, 0f),
        /* DrawerWood   */ new(new Vector3(0.10f, 0.05f, 0.026f), 24f, 0.25f, 0f),
        /* Rubber       */ new(new Vector3(0.018f, 0.018f, 0.017f), 10f, 0.08f, 0f),
        /* Leather      */ new(new Vector3(0.019f, 0.061f, 0.034f), 20f, 0.22f, 0f),
        /* PageEdge     */ new(new Vector3(0.75f, 0.67f, 0.49f), 8f, 0.05f, 0f),
    };
}

internal enum PrimKind : byte
{
    /// <summary>A box with rounded edges.</summary>
    Box,
    /// <summary>A round disc or short cylinder whose axis points at the viewer (a button, a lens, a screw head).</summary>
    DiscZ,
}

/// <summary>One simple solid. Distances to these are exact enough to walk a sight line along (sphere tracing).</summary>
internal struct Prim
{
    public PrimKind Kind;
    public Mat Material;
    public Vector3 C;
    /// <summary>Half the size across, up and towards the viewer (for a disc: the radius across and up, half the thickness).</summary>
    public Vector3 H;
    public float R;

    public static Prim Box(Vector3 centre, Vector3 half, float round, Mat material) =>
        new() { Kind = PrimKind.Box, C = centre, H = half, R = Math.Min(round, Math.Min(half.X, Math.Min(half.Y, half.Z))), Material = material };

    public static Prim Disc(Vector3 centre, float radius, float halfThickness, float round, Mat material) =>
        new() { Kind = PrimKind.DiscZ, C = centre, H = new Vector3(radius, radius, halfThickness), R = Math.Min(round, Math.Min(radius, halfThickness)), Material = material };

    public readonly float Distance(Vector3 p)
    {
        var dx = MathF.Abs(p.X - C.X);
        var dy = MathF.Abs(p.Y - C.Y);
        var dz = MathF.Abs(p.Z - C.Z);
        if (Kind == PrimKind.Box)
        {
            var qx = dx - (H.X - R);
            var qy = dy - (H.Y - R);
            var qz = dz - (H.Z - R);
            var ox = MathF.Max(qx, 0f);
            var oy = MathF.Max(qy, 0f);
            var oz = MathF.Max(qz, 0f);
            return MathF.Sqrt(ox * ox + oy * oy + oz * oz) + MathF.Min(MathF.Max(qx, MathF.Max(qy, qz)), 0f) - R;
        }
        else
        {
            var radial = MathF.Sqrt(dx * dx + dy * dy) - (H.X - R);
            var axial = dz - (H.Z - R);
            var or = MathF.Max(radial, 0f);
            var oa = MathF.Max(axial, 0f);
            return MathF.Sqrt(or * or + oa * oa) + MathF.Min(MathF.Max(radial, axial), 0f) - R;
        }
    }

    /// <summary>The direction the surface faces at a point on or near it.</summary>
    public readonly Vector3 Normal(Vector3 p)
    {
        var d = p - C;
        if (Kind == PrimKind.Box)
        {
            var qx = MathF.Abs(d.X) - (H.X - R);
            var qy = MathF.Abs(d.Y) - (H.Y - R);
            var qz = MathF.Abs(d.Z) - (H.Z - R);
            if (qx > 0f || qy > 0f || qz > 0f)
            {
                var v = new Vector3(MathF.Max(qx, 0f) * MathF.Sign(d.X), MathF.Max(qy, 0f) * MathF.Sign(d.Y), MathF.Max(qz, 0f) * MathF.Sign(d.Z));
                return Vector3.Normalize(v);
            }
            if (qx >= qy && qx >= qz) return new Vector3(d.X < 0 ? -1 : 1, 0, 0);
            if (qy >= qz) return new Vector3(0, d.Y < 0 ? -1 : 1, 0);
            return new Vector3(0, 0, d.Z < 0 ? -1 : 1);
        }
        else
        {
            var r = MathF.Sqrt(d.X * d.X + d.Y * d.Y);
            var radial = r - (H.X - R);
            var axial = MathF.Abs(d.Z) - (H.Z - R);
            var ux = r > 1e-5f ? d.X / r : 1f;
            var uy = r > 1e-5f ? d.Y / r : 0f;
            if (radial > 0f || axial > 0f)
                return Vector3.Normalize(new Vector3(ux * MathF.Max(radial, 0f), uy * MathF.Max(radial, 0f), MathF.Sign(d.Z) * MathF.Max(axial, 0f)));
            return radial >= axial ? new Vector3(ux, uy, 0f) : new Vector3(0, 0, d.Z < 0 ? -1 : 1);
        }
    }
}

internal enum DecalPlane : byte
{
    /// <summary>On a face that points at the viewer (picture across = x, up = y).</summary>
    FrontZ,
    /// <summary>On a face that points up (picture across = x, down the picture = towards the viewer).</summary>
    TopY,
}

/// <summary>A picture fixed to a flat face of an object.</summary>
internal sealed class Decal
{
    public int Slot;
    public DecalPlane Plane;
    /// <summary>The height of the face (TopY) or how far forward it is (FrontZ).</summary>
    public float Coord;
    public float A0, A1;
    public float B0, B1;
    /// <summary>Where the picture is solid, the surface is this material instead of the object's own (a brass plate on red paint).</summary>
    public Mat? Material;

    public RectF OnScreen(RoomView view)
    {
        if (Plane == DecalPlane.FrontZ)
        {
            var a = view.Project(new Vector3(A0, B1, Coord));
            var b = view.Project(new Vector3(A1, B0, Coord));
            return RectF.FromLtrb(a.X, a.Y, b.X, b.Y);
        }
        var c = view.Project(new Vector3(A0, Coord, B0));
        var d = view.Project(new Vector3(A1, Coord, B1));
        return RectF.FromLtrb(c.X, c.Y, d.X, d.Y);
    }
}

/// <summary>One thing standing on the desk: a few solids, the pictures on its faces, and the box that holds it all.</summary>
internal sealed class SceneObject
{
    public RoomObject Id;
    public Prim[] Solids = Array.Empty<Prim>();
    public Prim[] Carves = Array.Empty<Prim>();
    public Decal[] Decals = Array.Empty<Decal>();
    public Vector3 Min;
    public Vector3 Max;
    public RectF Screen;

    public void Finish(float margin = 0.02f)
    {
        var lo = new Vector3(float.MaxValue);
        var hi = new Vector3(float.MinValue);
        foreach (var s in Solids)
        {
            lo = Vector3.Min(lo, s.C - s.H);
            hi = Vector3.Max(hi, s.C + s.H);
        }
        Min = lo - new Vector3(margin);
        Max = hi + new Vector3(margin);
    }

    /// <summary>Distance to the surface (negative inside).</summary>
    public float Distance(Vector3 p)
    {
        var d = float.MaxValue;
        var solids = Solids;
        for (var i = 0; i < solids.Length; i++)
        {
            var di = solids[i].Distance(p);
            if (di < d) d = di;
        }
        var carves = Carves;
        for (var i = 0; i < carves.Length; i++)
        {
            var dc = -carves[i].Distance(p);
            if (dc > d) d = dc;
        }
        return d;
    }

    /// <summary>The solid nearest a point and the direction its surface faces there.</summary>
    public void Nearest(Vector3 p, out Mat material, out Vector3 normal)
    {
        var d = float.MaxValue;
        var best = 0;
        for (var i = 0; i < Solids.Length; i++)
        {
            var di = Solids[i].Distance(p);
            if (di < d) { d = di; best = i; }
        }
        material = Solids[best].Material;
        normal = Solids[best].Normal(p);
        for (var i = 0; i < Carves.Length; i++)
        {
            var dc = -Carves[i].Distance(p);
            if (dc > d) { d = dc; normal = -Carves[i].Normal(p); }
        }
    }

    /// <summary>A lower bound for the distance from a point to anything in this object: the distance to the box that holds it.</summary>
    public float BoxDistance(Vector3 p)
    {
        var dx = MathF.Max(MathF.Max(Min.X - p.X, p.X - Max.X), 0f);
        var dy = MathF.Max(MathF.Max(Min.Y - p.Y, p.Y - Max.Y), 0f);
        var dz = MathF.Max(MathF.Max(Min.Z - p.Z, p.Z - Max.Z), 0f);
        return MathF.Sqrt(dx * dx + dy * dy + dz * dz);
    }
}

/// <summary>The room's contents for one view: where the lamp is, the objects along the desk's back edge and the drawer front at the near edge, and the wood.</summary>
internal sealed class RoomScene
{
    public RoomView View { get; }
    public RoomLook Look { get; }
    public Vector3 Lamp { get; }
    public SceneObject[] Objects { get; }
    public WoodMaterial Wood { get; }
    public float MaxHeight { get; }

    private RoomScene(RoomView view, RoomLook look, Vector3 lamp, SceneObject[] objects, WoodMaterial wood)
    {
        View = view;
        Look = look;
        Lamp = lamp;
        Objects = objects;
        Wood = wood;
        MaxHeight = objects.Length == 0 ? 1f : objects.Max(o => o.Max.Y);
        foreach (var o in objects) o.Screen = view.ScreenBounds(o.Min, o.Max).Inflate(2f);
    }

    // ---- the notebook's size and where it lies, in centimetres (from the left edge and the back edge of the view)
    internal const float NotebookLeft = 3.2f;
    internal const float NotebookBack = 9.9f;
    internal const float NotebookWidth = 12.4f;
    internal const float NotebookDepth = 8.3f;
    internal const float NotebookThickness = 1.1f;

    /// <summary>Where the gilt picture lies on the notebook's cover, in centimetres from the notebook's left edge and back edge (the elastic band keeps clear of it).</summary>
    internal static readonly RectF NotebookCoverArea = new(1.0f, 0.9f, 8.1f, NotebookDepth - 1.8f);

    private static SceneObject NotebookObject(float x0, float z0)
    {
        const float width = NotebookWidth, depth = NotebookDepth, thick = NotebookThickness;
        var xc = x0 + width / 2f;
        var zc = z0 + depth / 2f;
        var z1 = z0 + depth;
        var bandX = x0 + width - 2.3f;
        var o = new SceneObject { Id = RoomObject.Notebook };
        o.Solids = new[]
        {
            // the back cover, the block of pages (a little smaller than the covers, so that its edge shows), the front cover, and the rounded spine along the left
            Prim.Box(new Vector3(xc, 0.09f, zc), new Vector3(width / 2f, 0.09f, depth / 2f), 0.08f, Mat.Leather),
            Prim.Box(new Vector3(xc + 0.12f, thick / 2f, zc), new Vector3(width / 2f - 0.34f, thick / 2f - 0.14f, depth / 2f - 0.16f), 0.05f, Mat.PageEdge),
            Prim.Box(new Vector3(xc, thick - 0.09f, zc), new Vector3(width / 2f, 0.09f, depth / 2f), 0.08f, Mat.Leather),
            Prim.Box(new Vector3(x0 + 0.38f, thick / 2f, zc), new Vector3(0.38f, thick / 2f, depth / 2f), 0.3f, Mat.Leather),
            // the elastic band: across the cover, a little proud of it, and down over the front edge
            Prim.Box(new Vector3(bandX, thick + 0.01f, zc), new Vector3(0.3f, 0.06f, depth / 2f + 0.03f), 0.04f, Mat.Rubber),
            Prim.Box(new Vector3(bandX, thick / 2f, z1 + 0.02f), new Vector3(0.3f, thick / 2f + 0.03f, 0.05f), 0.04f, Mat.Rubber),
        };
        o.Decals = new[]
        {
            new Decal
            {
                Slot = RoomTextures.NotebookCover, Plane = DecalPlane.TopY, Coord = thick,
                A0 = x0 + NotebookCoverArea.X, A1 = x0 + NotebookCoverArea.X + NotebookCoverArea.Width,
                B0 = z0 + NotebookCoverArea.Y, B1 = z0 + NotebookCoverArea.Y + NotebookCoverArea.Height,
                Material = Mat.Brass,
            },
        };
        o.Finish();
        return o;
    }

    public static RoomScene Build(RoomView view, RoomLook look)
    {
        var back = view.Back;
        var front = view.Front;
        var left = view.Left;
        var right = view.Right;
        var cx = view.CenterX;
        var objects = new List<SceneObject>();

        // ------------------------------------------------------------------ the console: a black housing with a lit clock display and four buttons
        {
            const float halfWidth = 15.9f, height = 10f, depth = 13f;
            var zf = back + 5.4f;
            var o = new SceneObject { Id = RoomObject.Console };
            o.Solids = new[]
            {
                Prim.Box(new Vector3(cx, height / 2f, zf - depth / 2f), new Vector3(halfWidth, height / 2f, depth / 2f), 0.5f, Mat.BlackPlastic),
                Prim.Box(new Vector3(cx, 0.30f, zf + 0.10f), new Vector3(halfWidth - 0.1f, 0.30f, 0.22f), 0.16f, Mat.SteelRim),
            };
            o.Decals = new[]
            {
                new Decal { Slot = RoomTextures.ConsoleFace, Plane = DecalPlane.FrontZ, Coord = zf, A0 = cx + RoomArt.ConsoleFaceX0, A1 = cx + RoomArt.ConsoleFaceX1, B0 = RoomArt.ConsoleFaceY0, B1 = RoomArt.ConsoleFaceY1 },
                new Decal { Slot = RoomTextures.ConsoleDisplay, Plane = DecalPlane.FrontZ, Coord = zf, A0 = cx + RoomArt.DisplayX0, A1 = cx + RoomArt.DisplayX1, B0 = RoomArt.DisplayY0, B1 = RoomArt.DisplayY1 },
            };
            o.Finish();
            objects.Add(o);
        }

        // ------------------------------------------------------------------ the control panel: a dark deck with wooden cheeks and a brass nameplate on its low front step
        {
            var x0 = left + 2.6f;
            var zStep = back + 5.0f;
            var zDeck = zStep - 1.5f;
            var o = new SceneObject { Id = RoomObject.ControlPanel };
            o.Solids = new[]
            {
                Prim.Box(new Vector3(x0 + 6.2f, 1.7f, zStep - 4.5f), new Vector3(6.2f, 1.7f, 4.5f), 0.35f, Mat.BlackPlastic),
                Prim.Box(new Vector3(x0 + 15.5f, 5.6f, zDeck - 5f), new Vector3(15.7f, 5.6f, 5f), 0.3f, Mat.DarkMetal),
                Prim.Box(new Vector3(x0 - 1.4f, 5.9f, zDeck - 4.2f), new Vector3(1.2f, 5.9f, 5.2f), 0.4f, Mat.DarkWalnut),
                Prim.Box(new Vector3(x0 + 32.4f, 5.9f, zDeck - 4.2f), new Vector3(1.2f, 5.9f, 5.2f), 0.4f, Mat.DarkWalnut),
            };
            o.Decals = new[]
            {
                new Decal { Slot = RoomTextures.ControlPanelPlate, Plane = DecalPlane.FrontZ, Coord = zStep, A0 = x0 + 1.0f, A1 = x0 + 11.4f, B0 = 0.55f, B1 = 2.85f, Material = Mat.Brass },
                new Decal { Slot = RoomTextures.ControlPanelDeck, Plane = DecalPlane.FrontZ, Coord = zDeck, A0 = x0 + 0.1f, A1 = x0 + 30.9f, B0 = RoomArt.DeckY0, B1 = RoomArt.DeckY1 },
            };
            o.Finish();
            objects.Add(o);
        }

        // ------------------------------------------------------------------ the post box: red, with a brass nameplate and a brass-lipped letter slot
        {
            var xc = right - 17.4f;
            var zf = back + 4.6f;
            var o = new SceneObject { Id = RoomObject.PostBox };
            o.Solids = new[]
            {
                Prim.Box(new Vector3(xc, 13f, zf - 5f), new Vector3(7.8f, 13f, 5f), 0.9f, Mat.RedPaint),
                Prim.Box(new Vector3(xc, 0.6f, zf - 4.7f), new Vector3(8.3f, 0.6f, 5.2f), 0.25f, Mat.BlackPlastic),
            };
            o.Decals = new[]
            {
                new Decal { Slot = RoomTextures.PostBoxPlate, Plane = DecalPlane.FrontZ, Coord = zf, A0 = xc - 5.6f, A1 = xc + 5.6f, B0 = 6.9f, B1 = 8.9f, Material = Mat.Brass },
                new Decal { Slot = RoomTextures.PostBoxSlot, Plane = DecalPlane.FrontZ, Coord = zf, A0 = xc - 6.0f, A1 = xc + 6.0f, B0 = 2.6f, B1 = 4.2f, Material = Mat.Brass },
            };
            o.Finish();
            objects.Add(o);
        }

        // ------------------------------------------------------------------ the brass plate that leads to the book of all applications, lying on the desk at the top right
        {
            var cxp = right - 5.3f;
            var czp = back + 1.45f;
            var o = new SceneObject { Id = RoomObject.AllAppsPlate };
            o.Solids = new[] { Prim.Box(new Vector3(cxp, 0.2f, czp), new Vector3(3.8f, 0.2f, 1.05f), 0.17f, Mat.Brass) };
            o.Decals = new[]
            {
                new Decal { Slot = RoomTextures.AllAppsPlate, Plane = DecalPlane.TopY, Coord = 0.4f, A0 = cxp - 3.75f, A1 = cxp + 3.75f, B0 = czp - 1.0f, B1 = czp + 1.0f },
            };
            o.Finish();
            objects.Add(o);
        }

        // ------------------------------------------------------------------ the notebook: green leather with cream page edges, an elastic band and gilt lettering on the cover
        // It lies squared up at the left, below the control panel and above the part of the desk where folded windows are laid out (that starts 20 cm from the back
        // edge, and cards lie a little crooked, so a centimetre is left to spare), and opens the settings.
        {
            var o = NotebookObject(left + NotebookLeft, back + NotebookBack);
            objects.Add(o);
        }

        // ------------------------------------------------------------------ the drawer's front rail and brass pull along the near edge
        if (look.ShowDrawer)
        {
            var zb = front;
            var o = new SceneObject { Id = RoomObject.DrawerHandle };
            o.Solids = new[]
            {
                Prim.Box(new Vector3(cx, 0.55f, zb + 0.05f), new Vector3(23f, 0.55f, 1.15f), 0.3f, Mat.DrawerWood),
                Prim.Box(new Vector3(cx, 1.55f, zb - 0.25f), new Vector3(4.4f, 0.32f, 0.34f), 0.28f, Mat.Brass),
                Prim.Box(new Vector3(cx - 3.7f, 1.05f, zb - 0.25f), new Vector3(0.34f, 0.5f, 0.34f), 0.2f, Mat.Brass),
                Prim.Box(new Vector3(cx + 3.7f, 1.05f, zb - 0.25f), new Vector3(0.34f, 0.5f, 0.34f), 0.2f, Mat.Brass),
            };
            o.Finish();
            objects.Add(o);
        }

        // ------------------------------------------------------------------ the lamp, at the lower right of the view and about as high as the view is tall
        var h = 0.66f * MathF.Max(view.HeightCm, view.WidthCm / 1.6f);
        var lampX = cx + (look.LampOnRight ? 0.30f : -0.30f) * view.WidthCm;
        var lampZ = view.CenterZ + 0.38f * view.HeightCm;
        var wood = new WoodMaterial(look.Seed, look.PlankWidthCm, MathF.Max(view.WidthCm + 40f, 130f), look.WoodTone, look.Grain, look.StainRings);
        return new RoomScene(view, look, new Vector3(lampX, h, lampZ), objects.ToArray(), wood);
    }
}
