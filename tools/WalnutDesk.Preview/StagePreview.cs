using System.Diagnostics;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Rendering.Drawing;
using WalnutDesk.Rendering.Room;
using WalnutDesk.Rendering.Stage;
using WalnutDesk.Rendering.Stage.Furniture;

namespace WalnutDesk.Preview;

/// <summary>stage &lt;control&gt; [width height]: the furniture of the panels drawn by the 3D renderer alone, over the desk, with the time it took.</summary>
internal static class StagePreview
{
    public static void Show(string dir, string[] args)
    {
        var which = args.Length > 2 ? args[2].ToLowerInvariant() : "control";
        var w = args.Length > 4 && int.TryParse(args[3], out var aw) ? aw : 1000;
        var h = args.Length > 4 && int.TryParse(args[4], out var ah) ? ah : 680;
        StageScene scene;
        switch (which)
        {
            case "control": scene = ControlPanelSet.Create(ControlPlan(w, h)).Scene; break;
            default: throw new ArgumentException("No furniture called " + which);
        }
        var sw = Stopwatch.StartNew();
        var image = new StageTracer(scene).Render();
        Console.WriteLine($"{which} {w}x{h}: {sw.ElapsedMilliseconds} ms on {Environment.ProcessorCount} processors");

        const int roomW = 1280, roomH = 800;
        var view = RoomView.ForScreen(roomW, roomH);
        var textures = RoomArt.DefaultTextures(Program.Fonts, new DateTime(2026, 11, 14, 21, 41, 20), 100, false, RoomArt.TexelsFor(view));
        var room = new RoomTracer(view, new RoomLook(), textures).Render().Picture.Clone();
        var canvas = new Canvas(room);
        canvas.Draw(image.Picture, (roomW - w) / 2, (roomH - h) / 2);
        PngEncoder.Save(room, Path.Combine(dir, $"stage-{which}.png"), dropAlpha: true);
        Console.WriteLine(Path.Combine(dir, $"stage-{which}.png"));
    }

    private static ControlPanelPlan ControlPlan(int w, int h)
    {
        var face = new RectF(w * 0.075f, 46, w * 0.85f, h - 46 - 62);
        var shelf = new RectF(face.X + 22, face.Y + 64, face.Width - 44, 190);
        var scope = new RectF(shelf.X + 14, shelf.Y + 14, 162, 162);
        var winW = (shelf.Right - 14 - (scope.Right + 40)) / 3f - 14f;
        var windows = new RectF[3];
        for (var i = 0; i < 3; i++) windows[i] = new RectF(scope.Right + 40 + i * (winW + 14), shelf.Y + 22, winW, 146);
        var dial = new RectF(face.X + 60, shelf.Bottom + 34, 170, 170);
        var slots = new[]
        {
            new RectF(dial.Right + 120, shelf.Bottom + 58, face.Right - dial.Right - 180, 20),
            new RectF(dial.Right + 120, shelf.Bottom + 138, face.Right - dial.Right - 180, 20),
        };
        var keys = new RectF[4];
        for (var i = 0; i < 4; i++) keys[i] = new RectF(face.X + 120 + i * 150, face.Bottom - 88, 72, 72);
        return new ControlPanelPlan { Width = w, Height = h, Face = face, Shelf = shelf, Windows = windows, Scope = scope, Dial = dial, Slots = slots, Keys = keys };
    }
}
