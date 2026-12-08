using System.Numerics;
using WalnutDesk.Core.Geometry;

namespace WalnutDesk.Rendering.Stage.Furniture;

/// <summary>Where the parts of the post box are on its picture, in pixels.</summary>
public sealed class PostBoxPlan
{
    public required int Width { get; init; }
    public required int Height { get; init; }
    public float Scale { get; init; } = 1f;
    /// <summary>The outside of the box, from the lid to the foot of the flap.</summary>
    public required RectF Box { get; init; }
    /// <summary>The thick rounded block on top, which carries the title.</summary>
    public required RectF Lid { get; init; }
    /// <summary>The opening the letters show in.</summary>
    public required RectF Opening { get; init; }
    /// <summary>The flap folded down at the foot of the box.</summary>
    public required RectF Flap { get; init; }
    /// <summary>A dark plate in a brass rim on the lid that the title is written on, so that it can be read against the shine of the enamel (none when null).</summary>
    public RectF? Plate { get; init; }

    public string Signature() => new SignatureBuilder("post").Int(Width).Int(Height).Num(Scale).Rect(Box).Rect(Lid).Rect(Opening).Rect(Flap).Rect(Plate ?? default).ToString();
}

/// <summary>The post box as furniture: a red enamelled box under a thick rounded lid, an open front the letters stand in, and a flap folded down on brass hinges.</summary>
public static class PostBoxSet
{
    public static StageScene Create(PostBoxPlan p)
    {
        var u = Math.Max(0.5f, p.Scale);
        var zFlap = 40f * u;
        var scene = FurnitureKit.NewScene(p.Width, p.Height, p.Flap.Bottom, zFlap, WoodFinish.Default);
        var k = new FurnitureKit(scene);
        var box = p.Box;
        var zFront = 30f * u;

        // the dark inside of the box, a long way behind the opening
        var inside = scene.Body("inside");
        k.Slab(inside, p.Opening.Inflate(10f * u), -70f * u, 12f * u, 0f, StageMaterials.Charcoal);

        // the body: posts either side of the opening and a rail across the top and the foot
        var body = scene.Body("body");
        k.Slab(body, new RectF(box.X, p.Lid.Bottom - 8f * u, p.Opening.X - box.X, p.Flap.Y - p.Lid.Bottom + 12f * u), zFront, 140f * u, 6f * u, StageMaterials.RedPaint);
        k.Slab(body, new RectF(p.Opening.Right, p.Lid.Bottom - 8f * u, box.Right - p.Opening.Right, p.Flap.Y - p.Lid.Bottom + 12f * u), zFront, 140f * u, 6f * u, StageMaterials.RedPaint);
        k.Slab(body, new RectF(box.X, p.Lid.Bottom - 8f * u, box.Width, p.Opening.Y - p.Lid.Bottom + 8f * u), zFront, 140f * u, 6f * u, StageMaterials.RedPaint);
        k.Slab(body, new RectF(box.X, p.Opening.Bottom, box.Width, p.Flap.Y - p.Opening.Bottom + 10f * u), zFront, 140f * u, 6f * u, StageMaterials.RedPaint);

        // the lid: a thick pillow of enamel that overhangs the body a little
        var lid = scene.Body("lid");
        k.Slab(lid, p.Lid.Grow(5f * u, 0f), 52f * u, 140f * u, Math.Min(18f * u, p.Lid.Height * 0.45f), StageMaterials.RedPaint);

        // the title plate: black enamel in a brass rim, set on the lid
        if (p.Plate is { } plate)
        {
            var plateBody = scene.Body("plate");
            k.Slab(plateBody, plate.Inflate(2.4f * u), 54f * u, 4f * u, 2.4f * u, StageMaterials.Brass);
            k.Slab(plateBody, plate, 55.6f * u, 4f * u, 1.8f * u, StageMaterials.Slate);
        }

        // the flap, folded down toward the viewer, on two brass hinges
        var flap = scene.Body("flap");
        k.Slab(flap, p.Flap, zFlap, 80f * u, 9f * u, StageMaterials.RedPaint);
        var hinges = scene.Body("hinges");
        foreach (var x in new[] { p.Flap.X + 26f * u, p.Flap.Right - 26f * u })
            k.Slab(hinges, new RectF(x - 16f * u, p.Flap.Y - 3f * u, 32f * u, 11f * u), zFlap + 5f * u, 12f * u, 4f * u, StageMaterials.Brass);

        // a brass rim round the opening
        var rim = scene.Body("rim");
        k.Slab(rim, p.Opening.Inflate(4f * u), zFront + 3f * u, 6f * u, 2f * u, StageMaterials.BrassDark);
        k.CarveSlab(rim, p.Opening, zFront + 4f * u, 40f * u, 1f * u);
        return scene;
    }
}
