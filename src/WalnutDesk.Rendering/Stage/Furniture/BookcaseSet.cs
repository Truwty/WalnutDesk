using System.Numerics;
using WalnutDesk.Core.Geometry;

namespace WalnutDesk.Rendering.Stage.Furniture;

/// <summary>Where the parts of the bookcase are on its picture, in pixels. The panel works out its layout first; the case is then built round it.</summary>
public sealed class BookcasePlan
{
    public required int Width { get; init; }
    public required int Height { get; init; }
    public float Scale { get; init; } = 1f;
    /// <summary>The outside of the case.</summary>
    public required RectF Cabinet { get; init; }
    /// <summary>The top board, which carries the title.</summary>
    public required RectF Header { get; init; }
    /// <summary>The bottom board.</summary>
    public required RectF Base { get; init; }
    /// <summary>The open front between the side posts, the top board and the bottom board.</summary>
    public required RectF Opening { get; init; }
    /// <summary>The shelf planks (empty while a page is open).</summary>
    public RectF[] Planks { get; init; } = Array.Empty<RectF>();
    /// <summary>The fronts of the binders standing on the planks.</summary>
    public RectF[] Binders { get; init; } = Array.Empty<RectF>();
    /// <summary>The label plate on each binder.</summary>
    public RectF[] Plates { get; init; } = Array.Empty<RectF>();
    /// <summary>The cover colour of each binder as a display shows it (red, green and blue each 0 to 1).</summary>
    public Vector3[] Covers { get; init; } = Array.Empty<Vector3>();

    /// <summary>The wood it is made of (the room's wood, from the settings).</summary>
    public WoodFinish Wood { get; init; } = WoodFinish.Default;

    public string Signature() => new SignatureBuilder("bookcase").Int(Width).Int(Height).Num(Scale).Rect(Cabinet).Rect(Header).Rect(Base).Rect(Opening)
        .Rects(Planks).Rects(Binders).Rects(Plates).Colours(Covers).Wood(Wood).ToString();
}

/// <summary>The bookcase as furniture: a walnut case with a header board, side posts and a base, a panelled back, shelf planks, and a cloth-bound binder standing for each kind of program.</summary>
public static class BookcaseSet
{
    public static StageScene Create(BookcasePlan p)
    {
        var u = Math.Max(0.5f, p.Scale);
        var zFront = 28f * u;
        var scene = FurnitureKit.NewScene(p.Width, p.Height, p.Cabinet.Bottom, zFront, p.Wood);
        var k = new FurnitureKit(scene);
        var cab = p.Cabinet;

        // the back of the case: a panelled board set well behind the frame
        var back = scene.Body("back");
        k.Slab(back, p.Opening.Inflate(8f * u), -46f * u, 14f * u, 0f, StageMaterials.WalnutDark);

        // the frame: the side posts, the top board and the bottom board, all of one deep walnut piece
        var frame = scene.Body("frame");
        var postW = p.Opening.X - cab.X;
        k.Slab(frame, new RectF(cab.X, cab.Y, postW, cab.Height), zFront, 150f * u, 7f * u, StageMaterials.WalnutDeep);
        k.Slab(frame, new RectF(p.Opening.Right, cab.Y, cab.Right - p.Opening.Right, cab.Height), zFront, 150f * u, 7f * u, StageMaterials.WalnutDeep);
        k.Slab(frame, p.Header, zFront, 150f * u, 7f * u, StageMaterials.WalnutDeep);
        k.Slab(frame, p.Base, zFront, 150f * u, 7f * u, StageMaterials.WalnutDeep);

        // a moulded lip round the opening, and a cap along the top
        var lip = scene.Body("lip");
        k.Slab(lip, p.Opening.Inflate(7f * u), zFront + 5f * u, 10f * u, 3.5f * u, StageMaterials.WalnutDark);
        k.CarveSlab(lip, p.Opening, zFront + 6f * u, 40f * u, 1f * u);
        var cap = scene.Body("cap");
        k.Slab(cap, RectF.FromLtrb(cab.X - 4f * u, cab.Y - 3f * u, cab.Right + 4f * u, cab.Y + 9f * u), zFront + 8f * u, 100f * u, 4f * u, StageMaterials.WalnutDeep);

        // a brass rail along the base, like the one on the desk's own drawers
        var rail = scene.Body("rail");
        k.Slab(rail, RectF.FromLtrb(p.Base.X + 20f * u, p.Base.Y + p.Base.Height * 0.5f - 2f * u, p.Base.Right - 20f * u, p.Base.Y + p.Base.Height * 0.5f + 2f * u), zFront + 3f * u, 4f * u, 1.8f * u, StageMaterials.BrassDark);

        // the planks
        var planks = scene.Body("planks");
        foreach (var plank in p.Planks) k.Slab(planks, plank, 22f * u, 130f * u, 3f * u, StageMaterials.WalnutDeep);

        // the binders: cloth over board, four brass bands, and a label plate in a thin brass rim
        for (var i = 0; i < p.Binders.Length; i++)
        {
            var body = scene.Body("binder" + i);
            var r = p.Binders[i];
            var cover = i < p.Covers.Length ? p.Covers[i] : new Vector3(0.1f);
            k.Slab(body, r, 17f * u, 70f * u, 6f * u, StageMaterials.Cloth(cover));
            // the spine is rounded a little where it meets the shelf and the next binder: a thicker band of brass top and bottom
            foreach (var y in new[] { r.Y + 10f * u, r.Y + 14.5f * u, r.Bottom - 14.5f * u, r.Bottom - 10f * u })
                k.Slab(body, new RectF(r.X + 3f * u, y, r.Width - 6f * u, 1.8f * u), 18.4f * u, 1.8f * u, 0.7f * u, StageMaterials.BrassDark);
            if (i < p.Plates.Length)
            {
                var plate = p.Plates[i];
                k.Slab(body, plate.Inflate(1.6f * u), 18.6f * u, 1.6f * u, 1.2f * u, StageMaterials.Brass);
                k.Slab(body, plate, 20.2f * u, 1.6f * u, 1.2f * u, StageMaterials.Label);
            }
        }
        return scene;
    }
}
