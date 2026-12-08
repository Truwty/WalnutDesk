using System.Numerics;
using WalnutDesk.Core.Geometry;

namespace WalnutDesk.Rendering.Stage.Furniture;

/// <summary>Where the parts of the drawer are on its picture, in pixels.</summary>
public sealed class DrawerPlan
{
    public required int Width { get; init; }
    public required int Height { get; init; }
    public float Scale { get; init; } = 1f;
    /// <summary>The outside of the drawer.</summary>
    public required RectF Outer { get; init; }
    /// <summary>The bed of felt the things lie on.</summary>
    public required RectF Felt { get; init; }
    /// <summary>The front board.</summary>
    public required RectF Board { get; init; }
    /// <summary>The brass pull on the front board.</summary>
    public required RectF Handle { get; init; }
    /// <summary>The wood it is made of (the room's wood, from the settings).</summary>
    public WoodFinish Wood { get; init; } = WoodFinish.Default;

    public string Signature() => new SignatureBuilder("drawer").Int(Width).Int(Height).Num(Scale).Rect(Outer).Rect(Felt).Rect(Board).Rect(Handle).Wood(Wood).ToString();
}

/// <summary>The drawer as furniture: walnut walls round a sunken bed of green felt, and a front board with a brass pull that stands a little proud.</summary>
public static class DrawerSet
{
    public static StageScene Create(DrawerPlan p)
    {
        var u = Math.Max(0.5f, p.Scale);
        var zBoard = 26f * u;
        var scene = FurnitureKit.NewScene(p.Width, p.Height, p.Board.Bottom, zBoard, p.Wood, keyPower: 2.0f);
        var k = new FurnitureKit(scene);

        // the walls: a block of walnut with the bed cut out of it
        var walls = scene.Body("walls");
        k.Slab(walls, p.Outer, 0f, 110f * u, 11f * u, StageMaterials.WalnutDeep);
        k.CarveSlab(walls, p.Felt, 1f * u, 30f * u, 5f * u);

        // the bed: felt, lying well under the top of the walls (it is bigger than the cut, so it meets the walls all round)
        var felt = scene.Body("felt");
        k.Slab(felt, p.Felt.Inflate(7f * u), -26f * u, 8f * u, 2f * u, StageMaterials.Felt);

        // the front board and its pull
        var board = scene.Body("board");
        k.Slab(board, p.Board, zBoard, 70f * u, 8f * u, StageMaterials.WalnutDeep);
        var pull = scene.Body("pull");
        var h = p.Handle;
        k.Slab(pull, h, zBoard + 11f * u, 12f * u, Math.Min(h.Height * 0.5f, 6f * u), StageMaterials.Brass);
        foreach (var x in new[] { h.X + h.Height * 0.9f, h.Right - h.Height * 0.9f })
            k.Drum(pull, x, h.Y + h.Height / 2f, Math.Max(2f * u, h.Height * 0.55f), zBoard + 8f * u, 8f * u, 2f * u, StageMaterials.BrassDark);
        return scene;
    }
}
