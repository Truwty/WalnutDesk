using System.Numerics;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Rendering.Drawing;
using WalnutDesk.Rendering.Materials;
using WalnutDesk.Rendering.Text;

namespace WalnutDesk.Rendering.Room;

/// <summary>
/// The pictures on the faces of the objects in the room: brass nameplates with engraved lettering, the console's red clock display and its four buttons, the
/// row of jewel lamps on the control panel. They are painted with the program's own painter at a size that stays sharp when the picture is seen on screen.
/// </summary>
public static class RoomArt
{
    /// <summary>The usual number of picture pixels per centimetre of a face (a picture for a bigger screen is painted denser).</summary>
    public const float TexelsPerCm = 44f;

    /// <summary>
    /// Pictures on upright faces are painted at this fraction of their real height, because the room is seen from above and the face is foreshortened by just this
    /// much: painted that way, a circle stays a circle and lettering keeps its shape on screen.
    /// </summary>
    public const float FaceAspect = RoomView.RestShear;

    /// <summary>The density to paint pictures at for a view: about two picture pixels for each screen pixel.</summary>
    public static float TexelsFor(RoomView view) => Math.Clamp(view.PixelsPerCm * 2.3f, 36f, 120f);

    // ---- where things are on the console's face, in centimetres from the middle of the console (across) and up from the desk (up)
    public const float ConsoleFaceX0 = -15.2f, ConsoleFaceX1 = 15.2f, ConsoleFaceY0 = 0.75f, ConsoleFaceY1 = 9.4f;
    public const float DisplayX0 = -14.4f, DisplayX1 = 6.9f, DisplayY0 = 1.35f, DisplayY1 = 8.8f;
    public const float ButtonsX0 = 7.7f, ButtonsX1 = 14.5f;

    /// <summary>The control panel's front face (up from the desk) and its width, in centimetres.</summary>
    public const float DeckY0 = 0.5f, DeckY1 = 11.0f, DeckWidth = 30.8f;

    /// <summary>The four small buttons on the console, left to right and top to bottom: clock, day, media, power. In centimetres across and up on the face.</summary>
    public static RectF ConsoleButton(int index)
    {
        var col = index % 2;
        var row = index / 2;
        const float gap = 0.35f;
        var w = (ButtonsX1 - ButtonsX0 - gap) / 2f;
        var h = (DisplayY1 - DisplayY0 - gap) / 2f;
        var x = ButtonsX0 + col * (w + gap);
        var y = DisplayY1 - h - row * (h + gap);
        return new RectF(x, y, w, h);
    }

    private static int Px(float cm, float t) => Math.Max(1, (int)MathF.Round(cm * t));

    /// <summary>Pixels for a height on an upright face.</summary>
    private static int VPx(float cm, float t) => Math.Max(1, (int)MathF.Round(cm * t * FaceAspect));

    // ================================================================================================================ brass nameplates

    /// <summary>A brass plate with a bevelled rim, a screw at each end and engraved lettering.</summary>
    /// <param name="aspect">1 for a plate lying flat, <see cref="FaceAspect"/> for one on an upright face.</param>
    /// <param name="textFraction">The height of the capital letters as a fraction of the height of the plate.</param>
    public static PixelBuffer BrassPlate(FontLibrary fonts, float widthCm, float heightCm, float aspect, string text, bool arrow, float t = TexelsPerCm,
        FontRole role = FontRole.SansBold, float textFraction = 0.46f, float letterSpacing = 0.1f, bool screws = true)
    {
        var w = Px(widthCm, t);
        var h = Math.Max(10, (int)MathF.Round(heightCm * t * aspect));
        var pic = new PixelBuffer(w, h);
        var c = new Canvas(pic);
        var r = h * 0.14f;
        c.FillRoundRect(new RectF(0, 0, w, h), r, Brush.Linear(new Vector2(0, 0), new Vector2(0, h),
            (0f, Rgba.FromHex(0xf0d98f)), (0.35f, Rgba.FromHex(0xd9b45a)), (0.7f, Rgba.FromHex(0xbf9540)), (1f, Rgba.FromHex(0x946c28))));

        // the bevel: light along the top, dark along the bottom
        var inner = new RectF(h * 0.08f, h * 0.08f, w - h * 0.16f, h - h * 0.16f);
        c.StrokeRoundRect(inner, r * 0.8f, Math.Max(1.5f, h * 0.05f), Brush.Linear(new Vector2(0, 0), new Vector2(0, h),
            (0f, Rgba.FromHex(0xfff2c4).WithAlpha(0.85f)), (0.5f, Rgba.FromHex(0xd9b45a).WithAlpha(0.2f)), (1f, Rgba.FromHex(0x5e4210).WithAlpha(0.75f))));
        c.StrokeRoundRect(new RectF(0.5f, 0.5f, w - 1f, h - 1f), r, Math.Max(1f, h * 0.03f), Brush.Solid(Rgba.FromHex(0x5b4116).WithAlpha(0.8f)));

        var textLeft = h * 0.35f;
        var textRight = w - h * 0.35f;
        if (screws)
        {
            Screw(c, h * 0.5f, h * 0.5f, h * 0.17f, 0.4f);
            Screw(c, w - h * 0.5f, h * 0.5f, h * 0.17f, 2.3f);
            textLeft = h * 1.0f;
            textRight = w - h * 1.0f;
        }

        var font = fonts.Get(role);
        var size = h * textFraction / 0.72f;                            // capitals are about 0.72 of the font size tall
        var spacing = size * letterSpacing;
        var arrowWidth = arrow ? size * 0.7f : 0f;
        var gap = arrow ? size * 0.35f : 0f;
        var textWidth = TextRenderer.Measure(font, size, text, spacing);
        var total = textWidth + gap + arrowWidth;
        var avail = textRight - textLeft;
        if (total > avail)
        {
            var k = avail / total;
            size *= k;
            spacing *= k;
            textWidth = TextRenderer.Measure(font, size, text, spacing);
            arrowWidth *= k;
            gap *= k;
            total = textWidth + gap + arrowWidth;
        }
        var x = (w - total) / 2f;
        var baseline = h / 2f + size * 0.72f / 2f;
        var ink = Brush.Solid(Rgba.FromHex(0x4a3510));
        var light = Brush.Solid(Rgba.FromHex(0xfff0bb).WithAlpha(0.55f));
        TextRenderer.Draw(c, text, font, size, x, baseline + Math.Max(1f, size * 0.05f), light, TextAlign.Left, 1f, spacing);
        TextRenderer.Draw(c, text, font, size, x, baseline, ink, TextAlign.Left, 1f, spacing);
        if (arrow) UpArrow(c, x + textWidth + gap + arrowWidth / 2f, h / 2f, size * 0.72f, ink);

        BrushedGrain(pic, 0x4242, 0.05f);
        return pic;
    }

    private static void Screw(Canvas c, float cx, float cy, float r, float slotAngle)
    {
        c.FillCircle(cx, cy, r * 1.25f, Brush.Solid(Rgba.FromHex(0x5b4116).WithAlpha(0.5f)));
        c.FillCircle(cx, cy, r, Brush.Radial(new Vector2(cx - r * 0.3f, cy - r * 0.3f), r * 1.4f, (0f, Rgba.FromHex(0xf3dc96)), (1f, Rgba.FromHex(0x8d6a25))));
        var dx = MathF.Cos(slotAngle) * r * 0.85f;
        var dy = MathF.Sin(slotAngle) * r * 0.85f;
        c.Line(cx - dx, cy - dy, cx + dx, cy + dy, Math.Max(1.2f, r * 0.28f), Brush.Solid(Rgba.FromHex(0x4a3510).WithAlpha(0.9f)), LineCap.Round);
    }

    /// <summary>An arrow pointing up, centred on a point, about <paramref name="height"/> tall.</summary>
    private static void UpArrow(Canvas c, float cx, float cy, float height, Brush brush)
    {
        var half = height / 2f;
        var head = height * 0.42f;
        var shaft = height * 0.11f;
        var p = new VectorPath()
            .MoveTo(cx, cy - half)
            .LineTo(cx + head, cy - half + head * 1.05f)
            .LineTo(cx + shaft, cy - half + head * 1.05f)
            .LineTo(cx + shaft, cy + half)
            .LineTo(cx - shaft, cy + half)
            .LineTo(cx - shaft, cy - half + head * 1.05f)
            .LineTo(cx - head, cy - half + head * 1.05f)
            .Close();
        c.Fill(p, brush);
    }

    /// <summary>Faint fine lines along a picture, the brushed look of metal.</summary>
    private static void BrushedGrain(PixelBuffer pic, int seed, float amount)
    {
        var w = pic.Width;
        var px = pic.Pixels;
        for (var y = 0; y < pic.Height; y++)
        {
            var row = (Noise.Cell(y, 1, seed) - 0.5f) * amount * 2f;
            for (var x = 0; x < w; x++)
            {
                var p = px[y * w + x];
                var a = p >> 24;
                if (a == 0) continue;
                var k = 1f + row + (Noise.Cell(x / 3, y, seed + 7) - 0.5f) * amount;
                var r = Math.Min(255f, ((p >> 16) & 255) * k);
                var g = Math.Min(255f, ((p >> 8) & 255) * k);
                var b = Math.Min(255f, (p & 255) * k);
                // keep the colour no brighter than the alpha allows (the picture holds colour multiplied by alpha)
                var af = (float)a;
                px[y * w + x] = (a << 24) | ((uint)Math.Min(r, af) << 16) | ((uint)Math.Min(g, af) << 8) | (uint)Math.Min(b, af);
            }
        }
    }

    public static PixelBuffer ControlPanelPlate(FontLibrary fonts, float widthCm, float heightCm, float t = TexelsPerCm) =>
        BrassPlate(fonts, widthCm, heightCm, FaceAspect, "CONTROL PANEL", true, t, FontRole.SansBold, 0.44f, 0.08f);

    public static PixelBuffer AllAppsPlate(FontLibrary fonts, float widthCm, float heightCm, float t = TexelsPerCm) =>
        BrassPlate(fonts, widthCm, heightCm, 1f, "ALL APPS", true, t, FontRole.SansBold, 0.38f, 0.08f);

    public static PixelBuffer PostBoxPlate(FontLibrary fonts, float widthCm, float heightCm, float t = TexelsPerCm) =>
        BrassPlate(fonts, widthCm, heightCm, FaceAspect, "POST", true, t, FontRole.MonoBold, 0.5f, 0.18f);

    /// <summary>A brass lip with the dark slot letters go through.</summary>
    public static PixelBuffer PostBoxSlot(float widthCm, float heightCm, float t = TexelsPerCm)
    {
        var w = Px(widthCm, t);
        var h = Math.Max(8, VPx(heightCm, t));
        var pic = new PixelBuffer(w, h);
        var c = new Canvas(pic);
        var r = h * 0.18f;
        c.FillRoundRect(new RectF(0, 0, w, h), r, Brush.Linear(new Vector2(0, 0), new Vector2(0, h),
            (0f, Rgba.FromHex(0xf0d98f)), (0.5f, Rgba.FromHex(0xcfa850)), (1f, Rgba.FromHex(0x94702c))));
        var slot = new RectF(w * 0.07f, h * 0.30f, w * 0.86f, h * 0.40f);
        c.FillRoundRect(slot, slot.Height / 2f, Brush.Linear(new Vector2(0, slot.Y), new Vector2(0, slot.Bottom),
            (0f, Rgba.FromHex(0x0b0706)), (1f, Rgba.FromHex(0x2a1c14))));
        c.StrokeRoundRect(new RectF(0.5f, 0.5f, w - 1f, h - 1f), r, Math.Max(1f, h * 0.04f), Brush.Solid(Rgba.FromHex(0x5b4116).WithAlpha(0.8f)));
        BrushedGrain(pic, 0x777, 0.05f);
        return pic;
    }

    // ================================================================================================================ the notebook

    /// <summary>
    /// The gilt on the cover of the settings notebook: a double rule round the edge, a gear, the word SETTINGS and a small ornament. Transparent everywhere else, so the
    /// leather shows through. It lies flat on the cover, so it is painted at its real shape.
    /// </summary>
    public static PixelBuffer NotebookCover(FontLibrary fonts, float widthCm, float heightCm, float t = TexelsPerCm)
    {
        var w = Math.Max(24, Px(widthCm, t));
        var h = Math.Max(16, Px(heightCm, t));
        var pic = new PixelBuffer(w, h);
        var c = new Canvas(pic);
        var gold = Brush.Linear(new Vector2(0, 0), new Vector2(0, h), (0f, Rgba.FromHex(0xf3dc96)), (0.45f, Rgba.FromHex(0xd6af58)), (1f, Rgba.FromHex(0xa07a30)));
        var shade = Brush.Solid(Rgba.FromHex(0x2a1d08).WithAlpha(0.55f));
        var line = Math.Max(1.2f, h * 0.011f);

        // the double rule: pressed into the leather, so each line has a dark edge just below it
        var margin = Math.Max(2f, h * 0.03f);
        var radius = h * 0.035f;
        var outer = new RectF(margin, margin, w - 2 * margin, h - 2 * margin);
        var inner = outer.Inflate(-line * 4.2f);
        c.StrokeRoundRect(outer.Offset(0f, line * 0.7f), radius, line * 1.5f, shade);
        c.StrokeRoundRect(outer, radius, line * 1.5f, gold);
        c.StrokeRoundRect(inner.Offset(0f, line * 0.5f), radius * 0.6f, line * 0.8f, shade);
        c.StrokeRoundRect(inner, radius * 0.6f, line * 0.8f, gold);

        // a gear, drawn as an outline
        var centre = new Vector2(w / 2f, h * 0.32f);
        var reach = h * 0.115f;
        Gear(c, centre + new Vector2(0f, line * 0.8f), reach, shade, line * 1.5f);
        Gear(c, centre, reach, gold, line * 1.5f);

        // the word
        var font = fonts.Get(FontRole.SerifBold);
        const string word = "SETTINGS";
        var size = h * 0.15f;
        var spacing = size * 0.2f;
        var room = w - 2f * (margin + line * 8f);
        var measured = TextRenderer.Measure(font, size, word, spacing);
        if (measured > room)
        {
            var k = room / measured;
            size *= k;
            spacing *= k;
        }
        var baseline = h * 0.66f;
        TextRenderer.Draw(c, word, font, size, w / 2f, baseline + Math.Max(1f, size * 0.04f), shade, TextAlign.Center, 1f, spacing);
        TextRenderer.Draw(c, word, font, size, w / 2f, baseline, gold, TextAlign.Center, 1f, spacing);

        // a rule with a diamond in the middle
        var y = h * 0.78f;
        var half = w * 0.2f;
        var d = h * 0.028f;
        c.Line(w / 2f - half, y, w / 2f - d * 2f, y, line, gold, LineCap.Round);
        c.Line(w / 2f + d * 2f, y, w / 2f + half, y, line, gold, LineCap.Round);
        c.Fill(VectorPath.Polygon(new[] { new Vector2(w / 2f, y - d), new Vector2(w / 2f + d, y), new Vector2(w / 2f, y + d), new Vector2(w / 2f - d, y) }), gold);
        return pic;
    }

    /// <summary>The outline of a toothed wheel, eight teeth, about <paramref name="reach"/> from the middle to the tip of a tooth, with a round hole.</summary>
    private static void Gear(Canvas c, Vector2 centre, float reach, Brush brush, float width)
    {
        const int teeth = 8;
        var root = reach * 0.78f;
        var points = new List<Vector2>(teeth * 4);
        for (var i = 0; i < teeth; i++)
        {
            var a = i * MathF.Tau / teeth;
            var step = MathF.Tau / teeth;
            // a tooth is a short flat tip (about a fifth of the turn) with sloping sides, and between the teeth the wheel sits at its root
            Vector2 At(float angle, float radius) => centre + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius;
            points.Add(At(a - step * 0.30f, root));
            points.Add(At(a - step * 0.12f, reach));
            points.Add(At(a + step * 0.12f, reach));
            points.Add(At(a + step * 0.30f, root));
        }
        c.Stroke(VectorPath.Polygon(points), width, brush, LineCap.Round);
        c.StrokeCircle(centre.X, centre.Y, reach * 0.34f, width, brush);
    }

    // ================================================================================================================ the control panel's lamps

    /// <summary>The row of jewel lamps along the control panel, lit from inside. Transparent everywhere else so the dark deck shows through.</summary>
    public static PixelBuffer ControlPanelDeck(float t = TexelsPerCm)
    {
        var w = Px(DeckWidth, t);
        var h = VPx(DeckY1 - DeckY0, t);
        var pic = new PixelBuffer(w, h);
        var c = new Canvas(pic);

        float Y(float cmUp) => (DeckY1 - cmUp) * t * FaceAspect;

        var jewels = new (float X, uint Colour)[]
        {
            (3.2f, 0x3a6ae0), (8.2f, 0xd23a2c), (13.2f, 0xe89a2a), (18.2f, 0x3fb04a), (23.2f, 0xe89a2a), (28.2f, 0xd8b04a),
        };
        const float jewelY = 5.15f;
        foreach (var (x, colour) in jewels)
        {
            var cx = x * t;
            var cy = Y(jewelY);
            var rad = 0.95f * t;
            var col = Rgba.FromHex(colour);
            c.DropShadow(VectorPath.Ellipse(cx, cy, rad * 1.2f, rad * 1.2f), 0, rad * 0.12f, rad * 0.35f, Rgba.Black.WithAlpha(0.6f));
            c.FillCircle(cx, cy, rad * 1.22f, Brush.Solid(Rgba.FromHex(0x8d6a25)));                 // brass bezel
            c.FillCircle(cx, cy, rad * 1.06f, Brush.Linear(new Vector2(cx, cy - rad), new Vector2(cx, cy + rad), (0f, Rgba.FromHex(0xf1d994)), (1f, Rgba.FromHex(0x6f5019))));
            c.FillCircle(cx, cy, rad * 0.86f, Brush.Radial(new Vector2(cx - rad * 0.25f, cy - rad * 0.3f), rad * 1.1f,
                (0f, Rgba.Lerp(col, Rgba.White, 0.55f)), (0.5f, col), (1f, col.Scaled(0.35f))));
            c.FillEllipse(cx - rad * 0.28f, cy - rad * 0.38f, rad * 0.26f, rad * 0.16f, Brush.Solid(Rgba.White.WithAlpha(0.6f)));
        }

        var small = new (float X, uint Colour)[] { (5.7f, 0xffb340), (10.7f, 0x3fe05a), (15.7f, 0xffb340), (20.7f, 0x3fe05a), (25.7f, 0xffb340), (30.0f, 0x3fe05a) };
        foreach (var (x, colour) in small)
        {
            var cx = x * t;
            var cy = Y(jewelY - 1.75f);
            var col = Rgba.FromHex(colour);
            var rad = 0.28f * t;
            c.DropShadow(VectorPath.Ellipse(cx, cy, rad, rad), 0, 0, rad * 1.8f, col.WithAlpha(0.8f));
            c.FillCircle(cx, cy, rad, Brush.Radial(new Vector2(cx - rad * 0.2f, cy - rad * 0.25f), rad * 1.2f, (0f, Rgba.Lerp(col, Rgba.White, 0.7f)), (1f, col)));
        }
        return pic;
    }

    // ================================================================================================================ the console

    private static RectF CmToPx(float x0, float yTop, float x1, float yBottom, float t) =>
        new((x0 - ConsoleFaceX0) * t, (ConsoleFaceY1 - yTop) * t * FaceAspect, (x1 - x0) * t, (yTop - yBottom) * t * FaceAspect);

    private static RectF CmToPx(RectF r, float t) => CmToPx(r.X, r.Y + r.Height, r.X + r.Width, r.Y, t);

    /// <summary>The face of the console apart from its display: the recess the display sits in and the four buttons, with their lettering.</summary>
    /// <param name="lit">Which of the four buttons has its small lamp lit.</param>
    public static PixelBuffer ConsoleFace(FontLibrary fonts, bool[]? lit = null, float t = TexelsPerCm)
    {
        var w = Px(ConsoleFaceX1 - ConsoleFaceX0, t);
        var h = VPx(ConsoleFaceY1 - ConsoleFaceY0, t);
        var pic = new PixelBuffer(w, h);
        var c = new Canvas(pic);

        // the recess round the display
        var win = CmToPx(DisplayX0 - 0.35f, DisplayY1 + 0.35f, DisplayX1 + 0.35f, DisplayY0 - 0.35f, t);
        var rr = win.Height * 0.12f;
        c.FillRoundRect(win, rr, Brush.Linear(new Vector2(0, win.Y), new Vector2(0, win.Bottom), (0f, Rgba.FromHex(0x050403)), (1f, Rgba.FromHex(0x2c2824))));
        c.StrokeRoundRect(win.Inflate(-1f), rr, Math.Max(1.5f, win.Height * 0.02f), Brush.Linear(new Vector2(0, win.Y), new Vector2(0, win.Bottom),
            (0f, Rgba.Black.WithAlpha(0.8f)), (0.6f, Rgba.Black.WithAlpha(0f)), (1f, Rgba.FromHex(0x8d8a82).WithAlpha(0.7f))));

        var font = fonts.Get(FontRole.SansBold);
        for (var i = 0; i < 4; i++)
        {
            var r = CmToPx(ConsoleButton(i), t);
            var on = lit is not null && i < lit.Length && lit[i];
            var round = r.Height * 0.2f;
            c.DropShadow(r, round, 0, r.Height * 0.06f, r.Height * 0.12f, Rgba.Black.WithAlpha(0.7f));
            c.FillRoundRect(r, round, Brush.Linear(new Vector2(0, r.Y), new Vector2(0, r.Bottom), (0f, Rgba.FromHex(0x3e3d3a)), (1f, Rgba.FromHex(0x1a1918))));
            c.StrokeRoundRect(r.Inflate(-1f), round, Math.Max(1.2f, r.Height * 0.03f), Brush.Linear(new Vector2(0, r.Y), new Vector2(0, r.Bottom),
                (0f, Rgba.FromHex(0xa9a69c).WithAlpha(0.65f)), (0.4f, Rgba.White.WithAlpha(0f)), (1f, Rgba.Black.WithAlpha(0.5f))));
            var label = i switch { 0 => "CLOCK", 1 => "DAY", 2 => "MEMO", _ => "POWER" };
            var size = r.Height * 0.36f;
            var tx = r.X + r.Width / 2f + (i == 0 ? r.Height * 0.12f : 0f);
            if (i == 0)
            {
                var lx = r.X + r.Height * 0.3f;
                var ly = r.Y + r.Height / 2f;
                var rad = r.Height * 0.075f;
                var col = on ? Rgba.FromHex(0xff4a2a) : Rgba.FromHex(0x5a1a12);
                if (on) c.DropShadow(VectorPath.Ellipse(lx, ly, rad, rad), 0, 0, rad * 4f, col.WithAlpha(0.9f));
                c.FillCircle(lx, ly, rad, Brush.Solid(col));
            }
            TextRenderer.Draw(c, label, font, size, tx, r.Y + r.Height / 2f + size * 0.72f / 2f,
                Brush.Solid(Rgba.FromHex(0xc9c6bb).WithAlpha(i == 0 ? 0.85f : 0.55f)), TextAlign.Center, 1f, size * 0.06f);
        }
        return pic;
    }

    /// <summary>
    /// The console's lit display: a clock in red seven-segment digits with a seconds counter, the master volume as a row of bars, and a small label.
    /// Everything on it is drawn lit (it gives off light), on dark glass.
    /// </summary>
    public static PixelBuffer ConsoleDisplay(FontLibrary fonts, int hour, int minute, int second, bool colon, int volumePercent, bool muted, string? caption = null,
        float t = TexelsPerCm)
    {
        var w = Px(DisplayX1 - DisplayX0, t);
        var h = VPx(DisplayY1 - DisplayY0, t);
        var pic = new PixelBuffer(w, h);
        var c = new Canvas(pic);
        var radius = h * 0.1f;

        c.FillRoundRect(new RectF(0, 0, w, h), radius, Brush.Linear(new Vector2(0, 0), new Vector2(0, h), (0f, Rgba.FromHex(0x1a0605)), (1f, Rgba.FromHex(0x0a0303))));

        var red = Rgba.FromHex(0xff3b24);
        var ghost = Rgba.FromHex(0xff3b24).WithAlpha(0.07f);
        var glow = Rgba.FromHex(0xff3018).WithAlpha(0.65f);

        // the hours and minutes
        var digitH = h * 0.66f;
        var digitW = digitH * 0.5f;
        var thick = digitW * 0.17f;
        var gapD = digitW * 0.36f;
        var top = h * 0.14f;
        var x = w * 0.05f;
        var slant = 0.11f;
        Span<int> digits = stackalloc int[] { hour / 10, hour % 10, minute / 10, minute % 10 };
        for (var i = 0; i < 4; i++)
        {
            if (i == 2)
            {
                if (colon)
                {
                    var dot = thick * 0.6f;
                    var cx = x + gapD * 0.15f;
                    for (var k = 0; k < 2; k++)
                    {
                        var cy = top + digitH * (k == 0 ? 0.33f : 0.67f);
                        var sx = cx + (top + digitH - cy) * slant;
                        c.DropShadow(VectorPath.Ellipse(sx, cy, dot, dot), 0, 0, dot * 2.5f, glow);
                        c.FillRect(new RectF(sx - dot, cy - dot, dot * 2, dot * 2), Brush.Solid(red));
                    }
                }
                x += gapD * 0.5f + thick * 1.3f;
            }
            SevenSegment(c, digits[i], x, top, digitW, digitH, thick, slant, red, ghost, glow);
            x += digitW + gapD;
        }

        // the seconds, small, at the lower right of the digits
        var sH = h * 0.36f;
        var sW = sH * 0.5f;
        var sThick = sW * 0.17f;
        var sx0 = x + gapD * 0.3f;
        var sTop = top + digitH - sH;
        SevenSegment(c, second / 10, sx0, sTop, sW, sH, sThick, slant, red, ghost, glow);
        SevenSegment(c, second % 10, sx0 + sW + sW * 0.36f, sTop, sW, sH, sThick, slant, red, ghost, glow);

        // the volume: a small loudspeaker and ten bars, then the number
        var barsLeft = w * 0.62f;
        var baseY = h * 0.72f;
        Speaker(c, barsLeft - h * 0.2f, baseY - h * 0.17f, h * 0.17f, muted ? red.WithAlpha(0.5f) : red, glow);
        var barW = w * 0.0125f;
        var barGap = barW * 0.55f;
        var litBars = muted ? 0 : (int)MathF.Round(Math.Clamp(volumePercent, 0, 100) / 10f);
        for (var i = 0; i < 10; i++)
        {
            var bh = h * (0.1f + 0.026f * i);
            var rect = new RectF(barsLeft + i * (barW + barGap), baseY - bh, barW, bh);
            if (i < litBars)
            {
                c.DropShadow(rect, 0, 0, 0, barW * 1.2f, glow);
                c.FillRect(rect, Brush.Solid(red));
            }
            else c.FillRect(rect, Brush.Solid(ghost));
        }
        var label = muted ? "MUTE" : Math.Clamp(volumePercent, 0, 100).ToString();
        TextRenderer.Draw(c, label, fonts.Get(FontRole.MonoBold), h * 0.2f, barsLeft + 10 * (barW + barGap) + barW, baseY, Brush.Solid(red.WithAlpha(0.95f)));
        if (!string.IsNullOrEmpty(caption))
            TextRenderer.Draw(c, caption, fonts.Get(FontRole.SansBold), h * 0.13f, barsLeft, h * 0.92f, Brush.Solid(red.WithAlpha(0.8f)), TextAlign.Left, 1f, h * 0.012f);

        // the glass: a faint streak of reflected light across the upper half
        c.FillRoundRect(new RectF(0, 0, w, h * 0.5f), radius, Brush.Linear(new Vector2(0, 0), new Vector2(0, h * 0.5f), (0f, Rgba.White.WithAlpha(0.07f)), (1f, Rgba.White.WithAlpha(0f))));
        return pic;
    }

    private static readonly string[] Segments =
    {
        "abcdef", "bc", "abdeg", "abcdg", "bcfg", "acdfg", "acdefg", "abc", "abcdefg", "abcdfg",
    };

    private static void SevenSegment(Canvas c, int digit, float x, float top, float w, float h, float t, float slant, Rgba on, Rgba off, Rgba glow)
    {
        digit = Math.Clamp(digit, 0, 9);
        var lit = Segments[digit];
        Vector2 Shear(float px, float py) => new(px + (top + h - py) * slant, py);
        VectorPath Horizontal(float cy)
        {
            var x0 = x + t * 0.55f;
            var x1 = x + w - t * 0.55f;
            return VectorPath.Polygon(new[] { Shear(x0, cy), Shear(x0 + t * 0.5f, cy - t / 2f), Shear(x1 - t * 0.5f, cy - t / 2f), Shear(x1, cy), Shear(x1 - t * 0.5f, cy + t / 2f), Shear(x0 + t * 0.5f, cy + t / 2f) });
        }
        VectorPath Vertical(float cx, float y0, float y1) =>
            VectorPath.Polygon(new[] { Shear(cx, y0), Shear(cx + t / 2f, y0 + t * 0.5f), Shear(cx + t / 2f, y1 - t * 0.5f), Shear(cx, y1), Shear(cx - t / 2f, y1 - t * 0.5f), Shear(cx - t / 2f, y0 + t * 0.5f) });

        var mid = top + h / 2f;
        foreach (var s in "abcdefg")
        {
            var path = s switch
            {
                'a' => Horizontal(top + t / 2f),
                'g' => Horizontal(mid),
                'd' => Horizontal(top + h - t / 2f),
                'f' => Vertical(x + t / 2f, top + t * 0.7f, mid - t * 0.15f),
                'b' => Vertical(x + w - t / 2f, top + t * 0.7f, mid - t * 0.15f),
                'e' => Vertical(x + t / 2f, mid + t * 0.15f, top + h - t * 0.7f),
                _ => Vertical(x + w - t / 2f, mid + t * 0.15f, top + h - t * 0.7f),
            };
            if (lit.Contains(s))
            {
                c.DropShadow(path, 0, 0, t * 1.6f, glow);
                c.Fill(path, Brush.Solid(on));
            }
            else c.Fill(path, Brush.Solid(off));
        }
    }

    private static void Speaker(Canvas c, float x, float y, float size, Rgba colour, Rgba glow)
    {
        var s = size;
        var body = new VectorPath().MoveTo(x - s * 0.9f, y - s * 0.32f).LineTo(x - s * 0.45f, y - s * 0.32f).LineTo(x + s * 0.1f, y - s * 0.8f)
            .LineTo(x + s * 0.1f, y + s * 0.8f).LineTo(x - s * 0.45f, y + s * 0.32f).LineTo(x - s * 0.9f, y + s * 0.32f).Close();
        c.DropShadow(body, 0, 0, s * 0.6f, glow);
        c.Fill(body, Brush.Solid(colour));
        for (var i = 1; i <= 2; i++)
            c.Stroke(VectorPath.Arc(x + s * 0.1f, y, s * (0.35f + i * 0.35f), -0.75f, 0.75f), Math.Max(1.5f, s * 0.13f), Brush.Solid(colour), LineCap.Round);
    }

    // ================================================================================================================ the full set

    /// <summary>All the face pictures of the room as they look when nothing has been going on: the clock at the given time, the volume where it is.</summary>
    public static RoomTextures DefaultTextures(FontLibrary fonts, DateTime now, int volumePercent, bool muted, float t = TexelsPerCm)
    {
        var tx = new RoomTextures();
        tx.Set(RoomTextures.ConsoleFace, new FaceTexture(ConsoleFace(fonts, new[] { true, false, false, false }, t)));
        tx.Set(RoomTextures.ConsoleDisplay, new FaceTexture(ConsoleDisplay(fonts, now.Hour, now.Minute, now.Second, true, volumePercent, muted, null, t), glows: true, glowStrength: 1.15f));
        tx.Set(RoomTextures.ControlPanelPlate, new FaceTexture(ControlPanelPlate(fonts, 10.4f, 2.3f, t)));
        tx.Set(RoomTextures.ControlPanelDeck, new FaceTexture(ControlPanelDeck(t)));
        tx.Set(RoomTextures.PostBoxPlate, new FaceTexture(PostBoxPlate(fonts, 11.2f, 2.0f, t)));
        tx.Set(RoomTextures.PostBoxSlot, new FaceTexture(PostBoxSlot(12.0f, 1.6f, t)));
        tx.Set(RoomTextures.AllAppsPlate, new FaceTexture(AllAppsPlate(fonts, 7.5f, 2.0f, t)));
        tx.Set(RoomTextures.NotebookCover, new FaceTexture(NotebookCover(fonts, RoomScene.NotebookCoverArea.Width, RoomScene.NotebookCoverArea.Height, t)));
        return tx;
    }
}
