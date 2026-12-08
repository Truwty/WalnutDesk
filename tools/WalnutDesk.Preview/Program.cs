using System.Diagnostics;
using System.Numerics;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Rendering.Drawing;
using WalnutDesk.Rendering.Text;

namespace WalnutDesk.Preview;

/// <summary>
/// Draws the program's pictures to PNG files on any machine (no screen needed), so they can be looked at while the program is being made:
/// <c>text</c>, <c>desk</c>, and so on. The pictures are drawn by the same code that draws them on Windows.
/// </summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        var command = args.Length > 0 ? args[0] : "help";
        var outDir = args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "walnut-preview");
        Directory.CreateDirectory(outDir);
        var sw = Stopwatch.StartNew();
        switch (command)
        {
            case "text": Save(outDir, "text.png", TextSheet()); break;
            case "desk": Desk(outDir, args); break;
            case "paper": Paper(outDir, args); break;
            case "icon": Icon(outDir, args); break;
            case "panel": Panels.Show(outDir, args); break;
            case "cards": CardsPreview.Show(outDir, args); break;
            case "stage": StagePreview.Show(outDir, args); break;
            case "clip": Clips.Show(outDir, args); break;
            default:
                Console.WriteLine("usage: WalnutDesk.Preview <text|desk|...> [output folder]");
                return command == "help" ? 0 : 2;
        }
        Console.WriteLine($"{command}: {sw.ElapsedMilliseconds} ms");
        return 0;
    }

    /// <summary>desk [width height]: the room with the lamp-lit walnut desk and the things along its back edge.</summary>
    private static void Desk(string dir, string[] args)
    {
        var w = args.Length > 3 && int.TryParse(args[2], out var aw) ? aw : 1200;
        var h = args.Length > 3 && int.TryParse(args[3], out var ah) ? ah : 750;
        var view = WalnutDesk.Rendering.Room.RoomView.ForScreen(w, h);
        var look = new WalnutDesk.Rendering.Room.RoomLook();
        var textures = WalnutDesk.Rendering.Room.RoomArt.DefaultTextures(Fonts, new DateTime(2026, 11, 14, 21, 41, 20), 100, false, WalnutDesk.Rendering.Room.RoomArt.TexelsFor(view));
        var sw = Stopwatch.StartNew();
        var tracer = new WalnutDesk.Rendering.Room.RoomTracer(view, look, textures);
        var image = tracer.Render();
        Console.WriteLine($"room {w}x{h}: {sw.ElapsedMilliseconds} ms");
        foreach (var kv in image.Bounds) Console.WriteLine($"  {kv.Key}: {kv.Value}");
        Save(dir, $"desk-{w}x{h}.png", image.Picture);
        // the pick map, coloured, so that it can be checked by eye
        var map = new PixelBuffer(w, h);
        var colours = new uint[] { 0xFF202020, 0xFFE05050, 0xFF50E050, 0xFF5050E0, 0xFFE0E050, 0xFF50E0E0, 0xFFE050E0 };
        for (var i = 0; i < map.Pixels.Length; i++) map.Pixels[i] = colours[Math.Min(image.Owners[i], (ushort)6)];
        Save(dir, $"desk-{w}x{h}-map.png", map);
    }

    /// <summary>icon [file.ico]: the program's icon at every size on a light and a dark ground; with a file name, the .ico file is written there as well.</summary>
    private static void Icon(string dir, string[] args)
    {
        var sizes = WalnutDesk.Rendering.Icons.DeskIcon.Sizes;
        const int gap = 16;
        var width = sizes.Sum() + gap * (sizes.Count + 1);
        var rowHeight = sizes.Max() + gap * 2;
        var sheet = new PixelBuffer(width, rowHeight * 2);
        var canvas = new Canvas(sheet);
        for (var row = 0; row < 2; row++)
        {
            canvas.FillRect(new RectF(0, row * rowHeight, width, rowHeight), Brush.Solid(row == 0 ? Rgba.FromHex(0xe4dfd3) : Rgba.FromHex(0x1f1f23)));
            var x = gap;
            foreach (var size in sizes)
            {
                canvas.Draw(WalnutDesk.Rendering.Icons.DeskIcon.Paint(size), x, row * rowHeight + gap + (sizes.Max() - size) / 2);
                x += size + gap;
            }
        }
        Save(dir, "icon-sizes.png", sheet);
        Save(dir, "icon-256.png", WalnutDesk.Rendering.Icons.DeskIcon.Paint(256), keepAlpha: true);   // the corners of the rounded square stay transparent
        if (args.Length > 2)
        {
            var file = args[2];
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
            File.WriteAllBytes(file, WalnutDesk.Rendering.Icons.DeskIcon.IcoFile());
            Console.WriteLine($"wrote {file} ({new FileInfo(file).Length} bytes)");
        }
    }

    /// <summary>
    /// paper [dpi]: sheets on the desk — one at rest, one with its corner raised, a narrow one (pictures only), one put against the top edge of the screen (its corner
    /// moves to the lower right) — each with a stand-in for the program's own window, drawn with its own minimise, maximise and close buttons so that it can be seen
    /// that the corner never lies over them. The "windows" are plain stand-ins; the real ones are the programs' own.
    /// </summary>
    private static void Paper(string dir, string[] args)
    {
        var dpi = args.Length > 2 && uint.TryParse(args[2], out var d0) ? d0 : 96u;
        var k = dpi / 96f;
        int S(int v) => (int)Math.Round(v * k);
        var w = S(1280);
        var h = S(800);
        var view = WalnutDesk.Rendering.Room.RoomView.ForScreen(w, h);
        var textures = WalnutDesk.Rendering.Room.RoomArt.DefaultTextures(Fonts, new DateTime(2026, 11, 14, 21, 41, 20), 100, false, WalnutDesk.Rendering.Room.RoomArt.TexelsFor(view));
        var image = new WalnutDesk.Rendering.Room.RoomTracer(view, new WalnutDesk.Rendering.Room.RoomLook(), textures).Render();
        var scene = image.Picture.Clone();
        var canvas = new Canvas(scene);
        var m = WalnutDesk.Desktop.Paper.FrameMetrics.For(dpi, true);
        var style = WalnutDesk.Desktop.Paper.PaperStyle.Create(0.5, 1.0, false, image.Lighting.ShadowDirectionOnScreen);
        var serif = Fonts.Get(FontRole.Serif);
        var serifB = Fonts.Get(FontRole.SerifBold);
        var sans = Fonts.Get(FontRole.Sans);
        var work = new[] { new RectI(0, 0, w, h) };

        void Sheet(RectI win, string title, bool focused, float lift, int hover, bool maximized = false)
        {
            var g = WalnutDesk.Desktop.Paper.PaperLayout.Compute(win, m, maximized, work);
            if (g.HasSheet)
                canvas.Draw(WalnutDesk.Desktop.Paper.SheetPainter.Paint(g, m, style, new WalnutDesk.Desktop.Paper.SheetState(title, focused, false, true), serif), g.Overlay.X, g.Overlay.Y);
            StandInWindow(canvas, win, title, k, sans);
            if (!g.HasCorner) return;
            var cp = WalnutDesk.Desktop.Paper.CornerPainter.Paint(g, m, style, lift, hover, new[] { "Fold", maximized ? "Refold" : "Unfold", "Discard" }, serifB, false);
            var box = WalnutDesk.Desktop.Paper.PaperLayout.CornerBox(g, m);
            canvas.Draw(cp, box.X, box.Y);
            Console.WriteLine($"  {title}: placement {g.Placement}, labelled {g.Labelled}, tray {g.Tray}, box {box}, window {g.Window}");
        }
        Sheet(new RectI(S(60), S(150), S(470), S(300)), "Notes - Pluma", false, 0f, -1);
        Sheet(new RectI(S(560), S(190), S(520), S(340)), "Document 1 - Pluma", true, 1f, 1);
        Sheet(new RectI(S(110), S(520), S(250), S(190)), "Calc", false, 1f, 2);
        Sheet(new RectI(S(790), S(0), S(430), S(150)), "Pinned to the top edge", false, 1f, 0);
        Save(dir, dpi == 96 ? "paper.png" : $"paper-{dpi}dpi.png", scene);
    }

    /// <summary>
    /// A plain stand-in for a program's own window (the real ones are the programs' own, and are never drawn or copied by this program): a title bar with its own
    /// minimise, maximise and close buttons at the top right, and a few grey lines for the contents. <paramref name="k"/> is the scale (1 at 96 dots to the inch).
    /// </summary>
    internal static void StandInWindow(Canvas canvas, RectI win, string title, float k, Font sans)
    {
        int S(int v) => (int)Math.Round(v * k);
        canvas.FillRoundRect(new RectF(win.X, win.Y, win.Width, win.Height), S(8), Brush.Solid(Rgba.FromHex(0xfdfdfd)));
        canvas.FillRect(new RectF(win.X, win.Y + S(8), win.Width, S(24)), Brush.Solid(Rgba.FromHex(0xf0f0f0)));
        TextRenderer.Draw(canvas, title, sans, S(12), win.X + S(12), win.Y + S(22), Brush.Solid(Rgba.FromHex(0x202020)));
        var ink = Brush.Solid(Rgba.FromHex(0x202020));
        var bx = win.Right - S(46) * 3;
        canvas.Line(bx + S(18), win.Y + S(16), bx + S(28), win.Y + S(16), Math.Max(1f, k), ink);
        canvas.StrokeRect(new RectF(bx + S(46) + S(18), win.Y + S(11), S(10), S(10)), Math.Max(1f, k), ink);
        canvas.Line(bx + S(92) + S(18), win.Y + S(11), bx + S(92) + S(28), win.Y + S(21), Math.Max(1f, k), ink);
        canvas.Line(bx + S(92) + S(28), win.Y + S(11), bx + S(92) + S(18), win.Y + S(21), Math.Max(1f, k), ink);
        for (var i = 0; win.Y + S(56) + i * S(24) + S(8) < win.Bottom - S(10); i++)
            canvas.FillRect(new RectF(win.X + S(16), win.Y + S(56) + i * S(24), Math.Max(S(20), win.Width - S(60) - S(i * 37 % 120)), S(8)), Brush.Solid(Rgba.FromHex(0xd8d8d8)));
    }

    /// <summary>Pictures of a scene are saved without transparency; a picture that is meant to be laid on other things (the icon) keeps it.</summary>
    private static void Save(string dir, string name, PixelBuffer picture, bool keepAlpha = false)
    {
        var path = Path.Combine(dir, name);
        PngEncoder.Save(picture, path, dropAlpha: !keepAlpha);
        Console.WriteLine(path);
    }

    internal static FontLibrary Fonts { get; } = new(FontLibrary.DefaultFolders(AppContext.BaseDirectory));

    private static PixelBuffer TextSheet()
    {
        var pic = new PixelBuffer(900, 640);
        var c = new Canvas(pic);
        c.FillRect(new RectF(0, 0, 900, 640), Brush.Linear(new Vector2(0, 0), new Vector2(0, 640), (0, Rgba.FromHex(0x6a4a30)), (1, Rgba.FromHex(0x3b2616))));
        var paper = new RectF(40, 30, 820, 580);
        c.DropShadow(paper, 6, 8, 10, 22, new Rgba(0, 0, 0, 0.55f));
        c.FillRoundRect(paper, 6, Brush.Solid(Rgba.FromHex(0xefe6d0)));
        var ink = Brush.Solid(Rgba.FromHex(0x2b2118));
        var serif = Fonts.Get(FontRole.Serif);
        var serifB = Fonts.Get(FontRole.SerifBold);
        var sans = Fonts.Get(FontRole.Sans);
        var mono = Fonts.Get(FontRole.Mono);
        TextRenderer.Draw(c, "Walnut Desk for Windows", serifB, 34, 70, 90, ink);
        TextRenderer.Draw(c, "The quick brown fox jumps over the lazy dog — 0123456789", serif, 20, 70, 140, ink);
        TextRenderer.Draw(c, "Accents: café, naïve, Zürich, Ångström, ñandú, çedilla, Łódź", serif, 18, 70, 175, ink);
        TextRenderer.Draw(c, "Sans 15px: Fold · Unfold · Discard — File Edit View Help", sans, 15, 70, 215, ink);
        TextRenderer.Draw(c, "Sans 12px: The quick brown fox jumps over the lazy dog 0123456789", sans, 12, 70, 240, ink);
        TextRenderer.Draw(c, "Sans 10px: The quick brown fox jumps over the lazy dog 0123456789", sans, 10, 70, 262, ink);
        TextRenderer.Draw(c, "mono 14px: var desk = new Desk();  // 21:40:57", mono, 14, 70, 295, ink);
        TextRenderer.Draw(c, "Fallback: 日本語 한국어 Ελληνικά Кириллица ✓ → ♪", sans, 18, 70, 335, ink);
        var wrapped = TextRenderer.Wrap(serif, 17, "Dear diary, the desk is a desk again. The windows are paper, the dock is a drawer, and one lamp lights all of it. A very long unbrokenwordthatcannotfitinthelinewidthatallbutmustbebroken follows.", 480);
        var y = 380f;
        foreach (var l in wrapped) { TextRenderer.Draw(c, l, serif, 17, 70, y, ink); y += 24; }
        c.Stroke(VectorPath.Arc(700, 450, 60, 0.3f, 5.0f), 6, Brush.Solid(Rgba.FromHex(0x8a5a2b)));
        c.FillCircle(700, 450, 24, Brush.Radial(new Vector2(692, 442), 30, (0, Rgba.FromHex(0xf3d98b)), (1, Rgba.FromHex(0x8a6a22))));
        c.Line(620, 560, 820, 520, 3, Brush.Solid(Rgba.FromHex(0x8b1e1e)), LineCap.Round);
        return pic;
    }
}
