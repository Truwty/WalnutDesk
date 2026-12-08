using System.Numerics;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Rendering.Drawing;
using WalnutDesk.Rendering.Text;

namespace WalnutDesk.Components.Ui;

/// <summary>
/// A round clock face with hands, drawn from shapes (there is no picture of a clock in the program): a brass rim, an ivory face with its minute marks and numbers, an hour
/// hand, a minute hand and, when asked for, a thin red second hand. In high contrast it is a plain white-on-black dial. It shows the time it is given and does nothing else.
/// </summary>
public sealed class AnalogClock : Widget
{
    /// <summary>The time the hands show.</summary>
    public TimeOnly Time { get; set; }

    /// <summary>Whether the second hand is drawn.</summary>
    public bool ShowSeconds { get; set; }

    /// <summary>The time in words as the person's clock style writes it, for a screen reader.</summary>
    public string Spoken { get; set; } = string.Empty;

    public override string Role => "clock";
    protected override string DefaultName => "Analog clock";
    public override string ValueText => Spoken;

    /// <summary>Where the hands point, in degrees clockwise from 12 o'clock. The hour hand creeps with the minutes and the minute hand with the seconds, as on a real clock.</summary>
    public static (double Hour, double Minute, double Second) Angles(TimeOnly t)
    {
        var minutes = t.Minute + t.Second / 60.0;
        var hours = t.Hour % 12 + minutes / 60.0;
        return (hours * 30.0, minutes * 6.0, t.Second * 6.0);
    }

    private static Vector2 At(float cx, float cy, double degrees, float radius)
    {
        var a = degrees * Math.PI / 180.0;
        return new Vector2(cx + (float)Math.Sin(a) * radius, cy - (float)Math.Cos(a) * radius);
    }

    protected override void PaintSelf(Canvas canvas, UiContext ui)
    {
        var t = ui.Theme;
        var size = Math.Min(Bounds.Width, Bounds.Height);
        if (size < 12f) return;
        var cx = Bounds.X + Bounds.Width / 2f;
        var cy = Bounds.Y + Bounds.Height / 2f;
        var r = size / 2f - Math.Min(ui.Px(5f), size * 0.06f);      // room round it for the shadow
        var hc = t.HighContrast;

        Rgba ink, secondHand;
        if (hc)
        {
            ink = t.Ink;
            secondHand = t.Accent;
            canvas.FillCircle(cx, cy, r, ui.Brush(t.Paper));
            canvas.StrokeCircle(cx, cy, r - Math.Max(1.5f, r * 0.012f), Math.Max(3f, r * 0.025f), ui.Brush(t.Ink));
        }
        else
        {
            ink = Rgba.FromHex(0x2E2210);
            secondHand = Rgba.FromHex(0xB3261E);
            canvas.DropShadow(Rendering.Drawing.VectorPath.Ellipse(cx, cy, r, r), 0f, ui.Px(3f), ui.Px(8f), new Rgba(0, 0, 0, 0.32f));
            var rim = Brush.Linear(new Vector2(cx - r, cy - r), new Vector2(cx + r, cy + r), (0f, Rgba.FromHex(0xF0DA9A)), (0.45f, Rgba.FromHex(0xB98B3C)), (1f, Rgba.FromHex(0x6B4A1A)));
            canvas.FillCircle(cx, cy, r, rim);
            canvas.FillCircle(cx, cy, r * 0.93f, Brush.Solid(Rgba.FromHex(0x7A5A24)));
            canvas.FillCircle(cx, cy, r * 0.915f, Brush.Radial(new Vector2(cx - r * 0.2f, cy - r * 0.25f), r * 1.1f, (0f, Rgba.FromHex(0xFFFAE8)), (1f, Rgba.FromHex(0xE8DAB4))));
        }

        // the marks: a long thick one for each hour, a short thin one for each minute (the minutes are left out when the clock is too small to show them)
        var small = r < 44f;
        var markBrush = Brush.Solid(ink);
        for (var i = 0; i < 60; i++)
        {
            var hour = i % 5 == 0;
            if (!hour && small) continue;
            var outer = r * (hc ? 0.90f : 0.87f);
            var inner = outer - r * (hour ? 0.10f : 0.045f);
            var a = At(cx, cy, i * 6.0, outer);
            var b = At(cx, cy, i * 6.0, inner);
            canvas.Line(a.X, a.Y, b.X, b.Y, Math.Max(1f, r * (hour ? 0.03f : 0.011f)), markBrush, LineCap.Butt);
        }

        // the numbers, in the serif the rest of the desk is written in
        if (r >= 70f)
        {
            var px = r * 0.17f;
            var dp = px / ui.FontPx(1f);
            for (var n = 1; n <= 12; n++)
            {
                var p = At(cx, cy, n * 30.0, r * 0.68f);
                var box = new RectF(p.X - px, p.Y - px, px * 2f, px * 2f);
                ui.DrawText(canvas, n.ToString(System.Globalization.CultureInfo.InvariantCulture), t.SerifBold, dp, box, ink, TextAlign.Center, VAlign.Middle, false);
            }
        }

        var (hourA, minuteA, secondA) = Angles(Time);
        DrawHand(canvas, cx, cy, hourA, r * 0.50f, r * 0.08f, r * 0.060f, ink);
        DrawHand(canvas, cx, cy, minuteA, r * 0.76f, r * 0.10f, r * 0.040f, ink);
        if (ShowSeconds)
        {
            DrawHand(canvas, cx, cy, secondA, r * 0.82f, r * 0.18f, Math.Max(1.2f, r * 0.016f), secondHand);
            canvas.FillCircle(cx, cy, r * 0.045f, Brush.Solid(secondHand));
        }
        else canvas.FillCircle(cx, cy, r * 0.05f, Brush.Solid(ink));
        if (!hc) canvas.FillCircle(cx, cy, r * 0.016f, Brush.Solid(Rgba.FromHex(0xE8CF8B)));
    }

    /// <summary>A hand: a line from a little behind the middle to <paramref name="length"/> out along the angle, with round ends.</summary>
    private static void DrawHand(Canvas canvas, float cx, float cy, double degrees, float length, float tail, float width, Rgba colour)
    {
        var tip = At(cx, cy, degrees, length);
        var back = At(cx, cy, degrees + 180.0, tail);
        canvas.Line(back.X, back.Y, tip.X, tip.Y, Math.Max(1.2f, width), Brush.Solid(colour), LineCap.Round);
    }
}
