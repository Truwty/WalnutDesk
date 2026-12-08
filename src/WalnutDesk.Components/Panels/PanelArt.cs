using System.Numerics;
using WalnutDesk.Components.Ui;
using WalnutDesk.Core.Apps;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Rendering.Drawing;
using WalnutDesk.Rendering.Text;

namespace WalnutDesk.Components.Panels;

/// <summary>The small pieces of artwork the panels share: tiles for programs that have no icon, folded sheets, brass, and wood cut from the desk's walnut.</summary>
internal static class PanelArt
{
    // dark enough that white lettering on them has at least 4.5 : 1
    private static readonly Rgba[] TileColours =
    {
        Rgba.FromHex(0x7A3E2B), Rgba.FromHex(0x2F5D62), Rgba.FromHex(0x5B4B8A), Rgba.FromHex(0x3E6B3A),
        Rgba.FromHex(0x8A5A1F), Rgba.FromHex(0x7B3F61), Rgba.FromHex(0x35597A), Rgba.FromHex(0x66603A),
    };

    public static Rgba TileColour(string name)
    {
        var h = 17;
        foreach (var c in name) h = unchecked(h * 31 + c);
        return TileColours[(h & 0x7FFFFFFF) % TileColours.Length];
    }

    /// <summary>A rounded tile with the first letter of the name, for a program whose icon could not be had.</summary>
    public static void LetterTile(Canvas canvas, UiContext ui, RectF box, string name, bool dim = false, bool highContrast = false)
    {
        var t = ui.Theme;
        var op = dim ? 0.55f : 1f;
        var fill = t.HighContrast ? t.Paper : TileColour(name);
        canvas.FillRoundRect(box, box.Width * 0.22f, ui.Brush(fill), op);
        if (t.HighContrast) ui.StrokeRound(canvas, box, box.Width * 0.22f / Math.Max(0.01f, ui.Scale), 2f, t.Ink, op);
        var letter = NameText.IndexLetter(name);
        var text = dim ? "?" : letter == '#' ? (name.Length > 0 ? name[..1] : "?") : letter.ToString();
        var color = t.HighContrast ? t.Ink : Rgba.FromHex(0xFFF8EC);
        var size = box.Width * 0.5f;
        TextRenderer.DrawCentered(canvas, text, t.SerifBold, size, box, ui.Brush(color), op);
    }

    /// <summary>A little folded sheet of paper (a window waiting on the desk), with the corner turned down.</summary>
    public static void FoldedSheet(Canvas canvas, UiContext ui, RectF box)
    {
        var t = ui.Theme;
        var w = Math.Min(box.Width, box.Height * 0.8f);
        var sheet = new RectF(box.X + (box.Width - w) / 2f, box.Y, w, box.Height);
        var corner = w * 0.32f;
        if (!t.HighContrast) canvas.DropShadow(sheet, 2f, 0f, ui.Px(2f), ui.Px(4f), t.Shadow.WithAlpha(0.55f));
        canvas.FillRoundRect(sheet, ui.Px(3f), ui.Brush(t.HighContrast ? t.Paper : t.Paper));
        ui.StrokeRound(canvas, sheet, 3f, t.HighContrast ? 2f : 1f, t.HighContrast ? t.Ink : t.Rule);
        // the turned-down corner
        var fold = new VectorPath();
        fold.MoveTo(sheet.Right - corner, sheet.Y);
        fold.LineTo(sheet.Right, sheet.Y + corner);
        fold.LineTo(sheet.Right - corner, sheet.Y + corner);
        fold.Close();
        canvas.Fill(fold, ui.Brush(t.HighContrast ? t.Ink : t.PaperShade));
        // lines of writing
        var line = Math.Max(1f, ui.Px(1.5f));
        var x0 = sheet.X + w * 0.16f;
        for (var i = 0; i < 3; i++)
        {
            var y = sheet.Y + sheet.Height * (0.46f + i * 0.16f);
            canvas.FillRect(new RectF(x0, y, w * (i == 2 ? 0.34f : 0.64f), line), ui.Brush(t.HighContrast ? t.Ink : t.InkFaint), 0.8f);
        }
    }

    /// <summary>A brush that paints with a piece of picture placed at (<paramref name="originX"/>, <paramref name="originY"/>).</summary>
    public static Brush PictureBrush(PixelBuffer picture, int originX, int originY) =>
        Brush.FromFunc((x, y) => picture[Math.Clamp(x - originX, 0, picture.Width - 1), Math.Clamp(y - originY, 0, picture.Height - 1)]);

    /// <summary>A bar of polished brass (a drawer pull, the rail of a shelf).</summary>
    public static void BrassBar(Canvas canvas, UiContext ui, RectF bar, Rgba brass)
    {
        var radius = Math.Min(bar.Width, bar.Height) / 2f;
        canvas.DropShadow(bar, radius, 0f, ui.Px(2.5f), ui.Px(5f), Rgba.Black.WithAlpha(0.55f));
        var light = Rgba.Lerp(brass, Rgba.White, 0.55f);
        var dark = brass.Scaled(0.55f);
        var shine = Brush.Linear(new Vector2(0, bar.Y), new Vector2(0, bar.Bottom), (0f, light), (0.35f, brass), (1f, dark));
        canvas.FillRoundRect(bar, radius, shine);
        canvas.FillRoundRect(new RectF(bar.X + radius, bar.Y + bar.Height * 0.14f, Math.Max(1f, bar.Width - radius * 2f), Math.Max(1f, bar.Height * 0.2f)), bar.Height * 0.1f, ui.Brush(Rgba.White), 0.35f);
    }
}
