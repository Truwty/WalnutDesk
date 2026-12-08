using System.Numerics;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.Windows;
using WalnutDesk.Desktop.Paper;
using WalnutDesk.Rendering.Drawing;
using WalnutDesk.Rendering.Room;
using WalnutDesk.Rendering.Text;

namespace WalnutDesk.Desktop.Desk;

/// <summary>A window that is folded, as a card on the desk. Only its title is known: nothing is ever captured from the program's own window.</summary>
public sealed record CardInfo(nint Handle, string Title, DateTimeOffset? FoldedAt)
{
    public static CardInfo From(FoldedItem item) => new(item.Handle, item.Title, item.FoldedAt);
}

/// <summary>Where a card lies on the screen: its middle, how much it is turned, and its size, in screen pixels.</summary>
public readonly record struct PlacedCard(CardInfo Info, Vector2 Center, float Angle, float Width, float Height)
{
    /// <summary>Whether a screen point is on the card (the card is turned a little, so the point is turned back first).</summary>
    public bool Contains(Vector2 p)
    {
        var d = p - Center;
        var cos = MathF.Cos(-Angle);
        var sin = MathF.Sin(-Angle);
        var x = d.X * cos - d.Y * sin;
        var y = d.X * sin + d.Y * cos;
        return MathF.Abs(x) <= Width / 2f && MathF.Abs(y) <= Height / 2f;
    }

    /// <summary>The box round the turned card.</summary>
    public RectF Bounds
    {
        get
        {
            var c = MathF.Abs(MathF.Cos(Angle));
            var s = MathF.Abs(MathF.Sin(Angle));
            var w = Width * c + Height * s;
            var h = Width * s + Height * c;
            return new RectF(Center.X - w / 2f, Center.Y - h / 2f, w, h);
        }
    }
}

/// <summary>
/// Lays the folded windows out on the desk: loosely, a little turned, in the free part of the desk between the things along the back and the drawer at the front.
/// The oldest lies first and the newest on top. How a card is turned and nudged depends only on its window, so a card keeps its tilt whatever else is on the desk;
/// the group as a whole is kept in the middle, so when a card is added or removed the others move a little to make room.
/// </summary>
public static class CardLayout
{
    public const float CardWidthCm = 12f;
    public const float CardHeightCm = 8.4f;

    /// <summary>The most cards put on the desk; any others are still in the drawer.</summary>
    public const int MostCards = 24;

    public static IReadOnlyList<PlacedCard> Place(IReadOnlyList<CardInfo> cards, SizeI screen)
    {
        if (cards.Count == 0 || screen.Width < 320 || screen.Height < 200) return Array.Empty<PlacedCard>();
        var view = RoomView.ForScreen(screen.Width, screen.Height);
        var ppc = view.PixelsPerCm;
        var a = view.Project(new Vector3(view.Left + 3f, 0f, view.Back + 20f));
        var b = view.Project(new Vector3(view.Right - 3f, 0f, view.Front - 7.5f));
        var zone = RectF.FromLtrb(a.X, a.Y, b.X, b.Y);
        if (zone.Width < 60 || zone.Height < 40) return Array.Empty<PlacedCard>();

        var take = cards.OrderBy(c => c.FoldedAt ?? DateTimeOffset.MinValue).ThenBy(c => c.Handle).TakeLast(MostCards).ToList();
        var w = CardWidthCm * ppc;
        var h = CardHeightCm * ppc;
        var shrink = Math.Min(1f, Math.Min(zone.Width / (w * 1.2f), zone.Height / (h * 1.2f)));
        w *= shrink;
        h *= shrink;

        var n = take.Count;
        // as many cards in a row as fit with only a little overlap; when there are more cards than that, a second row, and so on; only when the desk is full do
        // the cards lie over one another more
        var maxCols = Math.Max(1, (int)MathF.Floor((zone.Width - w) / (w * 0.45f)) + 1);
        var easyCols = Math.Max(1, (int)MathF.Floor((zone.Width - w) / (w * 0.86f)) + 1);
        var easyRows = Math.Max(1, (int)MathF.Floor((zone.Height - h) / (h * 0.80f)) + 1);
        var cols = Math.Min(n, easyCols);
        if (n > easyCols * easyRows) cols = Math.Min(n, Math.Min(maxCols, (int)Math.Ceiling(n / (double)easyRows)));
        var rows = (int)Math.Ceiling(n / (double)cols);
        var stepX = cols > 1 ? Math.Min(w * 1.06f, (zone.Width - w) / (cols - 1)) : 0f;
        var stepY = rows > 1 ? Math.Min(h * 1.10f, Math.Max(h * 0.2f, (zone.Height - h) / (rows - 1))) : 0f;
        var blockWidth = w + (cols - 1) * stepX;
        var left = zone.X + (zone.Width - blockWidth) / 2f;
        var bottom = zone.Bottom;

        var placed = new List<PlacedCard>(n);
        for (var i = 0; i < n; i++)
        {
            var col = i % cols;
            var row = i / cols;
            var (jx, jy, ja) = Jitter(take[i].Handle);
            var cx = left + w / 2f + col * stepX + jx * w * 0.07f;
            var cy = bottom - h / 2f - row * stepY + jy * h * 0.07f;
            placed.Add(new PlacedCard(take[i], new Vector2(cx, cy), ja * 3.4f * MathF.PI / 180f, w, h));
        }
        return placed;
    }

    /// <summary>Three numbers between -1 and 1 that depend only on the window, so that its card always lies the same way.</summary>
    private static (float X, float Y, float A) Jitter(nint handle)
    {
        var h = unchecked((ulong)(long)handle * 0x9E3779B97F4A7C15UL);
        h ^= h >> 29;
        h *= 0xBF58476D1CE4E5B9UL;
        h ^= h >> 32;
        float F(int shift) => ((h >> shift) & 0xFFFF) / 32767.5f - 1f;
        return (F(0), F(16), F(32));
    }

    /// <summary>The card under a screen point (the one on top where cards overlap), or null.</summary>
    public static PlacedCard? At(IReadOnlyList<PlacedCard> placed, Vector2 point)
    {
        for (var i = placed.Count - 1; i >= 0; i--)
            if (placed[i].Contains(point)) return placed[i];
        return null;
    }
}

/// <summary>Paints a card: a sheet of paper folded across the middle, with the window's title written on it and a soft shadow on the desk.</summary>
public sealed class CardPainter
{
    private readonly Func<Font> _title;
    private readonly Func<Font> _small;
    private readonly Dictionary<(nint, string, int, int, bool, int), PixelBuffer> _cache = new();
    private int _styleVersion;
    private PaperStyle? _style;

    public CardPainter(Func<Font> titleFont, Func<Font> smallFont)
    {
        _title = titleFont;
        _small = smallFont;
    }

    /// <summary>How far a sprite reaches beyond the card on each side (room for its shadow).</summary>
    public static int MarginFor(float cardHeight) => Math.Max(6, (int)MathF.Round(cardHeight * 0.2f));

    /// <summary>The picture of a card, with its margin of shadow. The same picture is handed out again until the style or the card changes.</summary>
    public PixelBuffer Get(CardInfo card, int width, int height, PaperStyle style, bool hovered)
    {
        if (_style != style) { _style = style; _styleVersion++; _cache.Clear(); }
        var key = (card.Handle, card.Title, width, height, hovered, _styleVersion);
        if (_cache.TryGetValue(key, out var hit)) return hit;
        if (_cache.Count > 96) _cache.Clear();
        var made = Paint(card, width, height, style, hovered);
        _cache[key] = made;
        return made;
    }

    /// <summary>The title as at most two lines; a title too long for that ends its second line in an ellipsis rather than being cut off.</summary>
    internal static string TwoLines(string title, Font font, float size, float width)
    {
        var lines = TextRenderer.Wrap(font, size, title, width);
        if (lines.Count <= 2) return string.Join("\n", lines);
        return lines[0] + "\n" + TextRenderer.Fit(font, size, string.Join(" ", lines.Skip(1)), width);
    }

    private PixelBuffer Paint(CardInfo card, int width, int height, PaperStyle st, bool hovered)
    {
        var margin = MarginFor(height);
        var pic = new PixelBuffer(width + margin * 2, height + margin * 2);
        var canvas = new Canvas(pic);
        var rect = new RectF(margin, margin, width, height);
        var radius = Math.Max(2f, height * 0.025f);

        if (!st.HighContrast && st.Shadow > 0.01f)
        {
            var lift = hovered ? 1.6f : 1f;
            var offset = height * 0.045f * lift;
            canvas.DropShadow(rect, radius, st.ShadowDir.X * offset, st.ShadowDir.Y * offset, height * 0.08f * lift, new Rgba(0, 0, 0, Math.Min(0.85f, 0.62f * st.Shadow * (hovered ? 1.15f : 1f))));
        }

        var front = hovered && !st.HighContrast ? Rgba.Lerp(st.Front, Rgba.White, 0.35f) : st.Front;
        var back = hovered && !st.HighContrast ? Rgba.Lerp(st.Back, Rgba.White, 0.25f) : st.Back;
        canvas.FillRoundRect(rect, radius, Brush.Solid(back));
        // the top half is the flap folded over: a little lighter, with the shade of the fold along its lower edge
        var half = rect.Height / 2f;
        var flap = new RectF(rect.X, rect.Y, rect.Width, half);
        canvas.FillRoundRect(new RectF(rect.X, rect.Y, rect.Width, half + radius), radius, Brush.Solid(front));
        canvas.FillRect(new RectF(rect.X, rect.Y + half - 1f, rect.Width, 1f + radius), Brush.Solid(back));
        if (!st.HighContrast)
        {
            var shade = Brush.Linear(new Vector2(0, rect.Y + half - height * 0.07f), new Vector2(0, rect.Y + half), (0f, Rgba.Black.WithAlpha(0f)), (1f, Rgba.Black.WithAlpha(0.10f)));
            canvas.FillRect(new RectF(rect.X, rect.Y + half - height * 0.07f, rect.Width, height * 0.07f), shade);
            canvas.Line(rect.X + 1f, rect.Y + half, rect.Right - 1f, rect.Y + half, 1f, Brush.Solid(st.Edge.WithAlpha(0.4f)));
            canvas.Line(rect.X + 1f, rect.Y + half + 1f, rect.Right - 1f, rect.Y + half + 1f, 1f, Brush.Solid(Rgba.White.WithAlpha(0.35f)));
        }
        canvas.StrokeRoundRect(rect.Inflate(-0.5f), radius, st.HighContrast ? 2f : 1f, Brush.Solid(st.HighContrast ? st.Ink : st.Edge));

        var textBox = new RectF(rect.X + rect.Width * 0.08f, rect.Y + half * 0.16f, rect.Width * 0.84f, half * 0.7f);
        var title = string.IsNullOrWhiteSpace(card.Title) ? "Untitled" : card.Title.Trim();
        var size = Math.Max(9f, height * 0.125f);
        var titleBox = new RectF(rect.X + rect.Width * 0.08f, rect.Y + half + half * 0.16f, rect.Width * 0.84f, half * 0.72f);
        TextRenderer.DrawWrapped(canvas, TwoLines(title, _title(), size, titleBox.Width), _title(), size, titleBox, Brush.Solid(st.Ink), 1.18f, 1f, 2);
        // along the flap, small print says what the card is
        var small = Math.Max(7f, height * 0.075f);
        TextRenderer.DrawCentered(canvas, "FOLDED", _small(), small, new RectF(textBox.X, rect.Y + half * 0.2f, textBox.Width, half * 0.6f), Brush.Solid(st.InkMuted), 0.8f, small * 0.22f);
        return pic;
    }
}
