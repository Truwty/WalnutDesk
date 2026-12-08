using WalnutDesk.Core.Animation;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.Scheduling;
using WalnutDesk.Core.Windows;
using WalnutDesk.Rendering.Drawing;
using WalnutDesk.Rendering.Text;

namespace WalnutDesk.Components.Ui;

public enum VAlign { Top, Middle, Bottom }

/// <summary>What a widget needs from its surroundings: the theme, the scale of the screen it is on, the clipboard, the clock, and a few drawing helpers.</summary>
public sealed class UiContext
{
    private readonly Dictionary<Rgba, Brush> _brushes = new();

    public UiContext(Theme theme, IClipboard clipboard, IScheduler scheduler, Animator animator)
    {
        Theme = theme;
        Clipboard = clipboard;
        Scheduler = scheduler;
        Animator = animator;
    }

    public Theme Theme { get; set; }
    public IClipboard Clipboard { get; }
    public IScheduler Scheduler { get; }
    public Animator Animator { get; }

    /// <summary>Pixels per device-independent pixel on the screen this panel is shown on (1 at 96 dpi).</summary>
    public float Scale { get; set; } = 1f;

    public double NowMs => Scheduler.NowMs;
    public bool ReducedMotion => Animator.ReducedMotion;

    public float Px(float dp) => dp * Scale;
    public float FontPx(float sizeDp) => sizeDp * Scale * Theme.TextScale;

    public Brush Brush(Rgba color)
    {
        if (_brushes.TryGetValue(color, out var b)) return b;
        if (_brushes.Count > 200) _brushes.Clear();
        return _brushes[color] = Rendering.Drawing.Brush.Solid(color);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- text

    public float TextWidth(Font font, float sizeDp, string text) => TextRenderer.Measure(font, FontPx(sizeDp), text);

    /// <summary>The height of a line of this size, with the line spacing used for running text.</summary>
    public float LineHeight(Font font, float sizeDp, float spacing = 1.3f) => FontPx(sizeDp) * spacing;

    /// <summary>Draws one line of text in a box, centred up and down (and shortened with an ellipsis if it does not fit).</summary>
    public void DrawText(Canvas canvas, string text, Font font, float sizeDp, RectF box, Rgba color, TextAlign align = TextAlign.Left, VAlign vertical = VAlign.Middle, bool ellipsis = true, float opacity = 1f)
    {
        if (string.IsNullOrEmpty(text) || box.Width <= 1f) return;
        var px = FontPx(sizeDp);
        if (ellipsis) text = TextRenderer.Fit(font, px, text, box.Width);
        var asc = TextRenderer.Ascent(font, px);
        var desc = TextRenderer.Descent(font, px);
        var top = vertical switch { VAlign.Top => box.Y, VAlign.Bottom => box.Bottom - (asc + desc), _ => box.Y + (box.Height - (asc + desc)) / 2f };
        var x = align switch { TextAlign.Center => box.X + box.Width / 2f, TextAlign.Right => box.Right, _ => box.X };
        TextRenderer.Draw(canvas, text, font, px, x, top + asc, Brush(color), align, opacity);
    }

    /// <summary>Draws text wrapped to a box's width from its top; returns the height used.</summary>
    public float DrawWrapped(Canvas canvas, string text, Font font, float sizeDp, RectF box, Rgba color, float spacing = 1.3f, int maxLines = int.MaxValue, TextAlign align = TextAlign.Left)
    {
        var px = FontPx(sizeDp);
        var lines = TextRenderer.Wrap(font, px, text, box.Width);
        var step = px * spacing;
        var asc = TextRenderer.Ascent(font, px);
        var y = box.Y + (step - (asc + TextRenderer.Descent(font, px))) / 2f + asc;
        var n = 0;
        foreach (var line in lines)
        {
            if (n >= maxLines) break;
            if (y - asc > box.Bottom) break;
            var x = align switch { TextAlign.Center => box.X + box.Width / 2f, TextAlign.Right => box.Right, _ => box.X };
            TextRenderer.Draw(canvas, line, font, px, x, y, Brush(color), align);
            y += step;
            n++;
        }
        return n * step;
    }

    public float WrappedHeight(string text, Font font, float sizeDp, float width, float spacing = 1.3f, int maxLines = int.MaxValue)
    {
        var lines = TextRenderer.Wrap(font, FontPx(sizeDp), text, Math.Max(1f, width)).Count;
        return Math.Min(lines, maxLines) * FontPx(sizeDp) * spacing;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- shapes

    public void FillRound(Canvas canvas, RectF r, float radiusDp, Rgba color, float opacity = 1f) => canvas.FillRoundRect(r, Px(radiusDp), Brush(color), opacity);

    public void StrokeRound(Canvas canvas, RectF r, float radiusDp, float widthDp, Rgba color, float opacity = 1f)
    {
        var w = Math.Max(1f, Px(widthDp));
        canvas.StrokeRoundRect(r.Inflate(-w / 2f), Math.Max(0f, Px(radiusDp) - w / 2f), w, Brush(color), opacity);
    }

    /// <summary>The ring drawn round the control that has the keyboard.</summary>
    public void FocusRing(Canvas canvas, RectF r, float radiusDp = 6f)
    {
        var w = Math.Max(2f, Px(2f));
        canvas.StrokeRoundRect(r.Inflate(Px(2f)).Inflate(-w / 2f), Px(radiusDp + 2f), w, Brush(Theme.Focus));
    }
}
