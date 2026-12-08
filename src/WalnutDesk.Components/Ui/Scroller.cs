using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Windows;
using WalnutDesk.Rendering.Drawing;

namespace WalnutDesk.Components.Ui;

/// <summary>The scrolling of a list or a page: how far it is scrolled, the bar down its right edge, and the wheel, the bar and the page-up and page-down that move it.</summary>
public sealed class Scroller
{
    private bool _dragging;
    private float _grab;

    public float Offset { get; private set; }
    public float Content { get; set; }
    public float View { get; set; }
    /// <summary>How far the wheel moves it for one notch, in pixels.</summary>
    public float WheelStep { get; set; } = 48f;

    public float Max => Math.Max(0f, Content - View);
    public bool Needed => Content > View + 0.5f;
    public bool Dragging => _dragging;

    public void Set(float offset) => Offset = Math.Clamp(offset, 0f, Max);
    public void By(float delta) => Set(Offset + delta);

    /// <summary>Scrolls the least that makes the stretch from <paramref name="top"/> to <paramref name="bottom"/> (in content coordinates) visible.</summary>
    public void Reveal(float top, float bottom)
    {
        if (View > 0f && bottom - top >= View) { Set(top); return; }       // more than the view holds: show the beginning of it
        if (top < Offset) Set(top);
        else if (bottom > Offset + View) Set(bottom - View);
    }

    public RectF Track(RectF view, UiContext ui)
    {
        var w = ui.Px(10f);
        return new RectF(view.Right - w, view.Y, w, view.Height);
    }

    public RectF Thumb(RectF track, UiContext ui)
    {
        if (!Needed) return new RectF(0f, 0f, 0f, 0f);
        var h = Math.Max(ui.Px(28f), track.Height * View / Content);
        var y = track.Y + (track.Height - h) * (Max <= 0f ? 0f : Offset / Max);
        return new RectF(track.X + ui.Px(2f), y, track.Width - ui.Px(4f), h);
    }

    /// <summary>Handles the wheel and the bar. Returns true when the pointer event was for the scrolling.</summary>
    public bool Pointer(PointerEvent e, RectF view, UiContext ui)
    {
        if (e.Kind == PointerKind.Wheel)
        {
            if (!Needed) return false;
            By(-e.WheelDelta / 120f * WheelStep);
            return true;
        }
        if (!Needed) { _dragging = false; return false; }
        var track = Track(view, ui);
        var thumb = Thumb(track, ui);
        switch (e.Kind)
        {
            case PointerKind.Down when e.Button == PointerButton.Left && track.Contains(e.X, e.Y):
                if (thumb.Contains(e.X, e.Y)) { _dragging = true; _grab = e.Y - thumb.Y; }
                else By(e.Y < thumb.Y ? -View * 0.9f : View * 0.9f);
                return true;
            case PointerKind.Move when _dragging:
            {
                var range = track.Height - thumb.Height;
                if (range > 0f) Set((e.Y - _grab - track.Y) / range * Max);
                return true;
            }
            case PointerKind.Up when _dragging:
                _dragging = false;
                return true;
        }
        return false;
    }

    public bool InTrack(float x, float y, RectF view, UiContext ui) => Needed && Track(view, ui).Contains(x, y);

    public void Paint(Canvas canvas, UiContext ui, RectF view, bool hot)
    {
        if (!Needed) return;
        var thumb = Thumb(Track(view, ui), ui);
        var t = ui.Theme;
        canvas.FillRoundRect(thumb, thumb.Width / 2f, ui.Brush(t.HighContrast ? t.Ink : t.InkFaint), _dragging || hot ? 1f : 0.75f);
    }
}
