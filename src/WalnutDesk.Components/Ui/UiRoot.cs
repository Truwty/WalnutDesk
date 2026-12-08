using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Windows;
using WalnutDesk.Rendering.Drawing;

namespace WalnutDesk.Components.Ui;

/// <summary>A widget that scrolls what is inside it, and so must bring the control that gets the keyboard into view.</summary>
public interface IScrollHost
{
    void Reveal(RectF bounds);
}

/// <summary>A widget that shows only part of what is inside it (a scrolling page): what lies outside <see cref="ClipBounds"/> cannot be seen or pointed at.</summary>
public interface IClipsChildren
{
    RectF ClipBounds { get; }
}

/// <summary>
/// One line of the panel as a screen reader would read it. <paramref name="OnScreen"/> is false for something scrolled out of view (it can still be reached with the
/// keyboard); something scrolled only partly out of view is on screen, and <see cref="VisibleBounds"/> is the part that can be seen and pointed at.
/// </summary>
public sealed record AccessibleNode(string Name, string Role, string Value, RectF Bounds, bool Focused, bool Enabled, bool OnScreen = true, RectF? Showing = null)
{
    public RectF VisibleBounds => Showing ?? Bounds;
}

/// <summary>
/// The widgets of one panel and what is going on among them: which one has the keyboard, which one is under the pointer, which one has taken hold of the pointer
/// (during a drag), and how keys and clicks are handed out. A panel gives this the pointer, key and text events it receives and asks it to draw.
/// </summary>
public sealed class UiRoot
{
    public UiRoot(UiContext ui, Widget root)
    {
        Ui = ui;
        Root = root;
        root.Root = this;
    }

    public UiContext Ui { get; }
    public Widget Root { get; }
    public Widget? Focused { get; private set; }
    public Widget? Hovered { get; private set; }
    public Widget? Captured { get; private set; }

    /// <summary>True once the keyboard has been used since the pointer last was: only then are the focus rings drawn round buttons.</summary>
    public bool KeyboardMode { get; private set; }

    /// <summary>Whether the ring round the control that has the keyboard is drawn now: in high contrast always, otherwise while the keyboard is in use (if the settings allow it).</summary>
    public bool FocusRingsVisible => Ui.Theme.HighContrast || KeyboardMode && Ui.Theme.FocusRings;

    /// <summary>What Enter does when the control that has the keyboard does not use it.</summary>
    public Action? DefaultAction { get; set; }
    /// <summary>What Escape does when the control that has the keyboard does not use it.</summary>
    public Action? CancelAction { get; set; }

    public event Action? PaintRequested;
    public event Action<string>? Announced;

    public void RequestPaint() => PaintRequested?.Invoke();

    public void Paint(Canvas canvas) => Root.Paint(canvas, Ui);

    public CursorKind Cursor => (Captured ?? Hovered) is { Enabled: true } w ? w.Cursor : CursorKind.Arrow;
    public RectI? CaretRect => Focused?.CaretRect;
    public bool IsAnimating => Root.Descendants().Any(w => w.Visible && w.IsAnimating) || Root.IsAnimating;

    // ------------------------------------------------------------------------------------------------------------------------------- focus

    /// <param name="reveal">
    /// Whether a scrolling page moves to show the widget. The keyboard needs it (the widget may be out of sight); the pointer must not have it: a control that is
    /// half in view is pressed where it is, and moving the page under the pointer would turn the click into a miss.
    /// </param>
    public void Focus(Widget? widget, bool announce = true, bool reveal = true)
    {
        if (widget is not null && (!widget.Focusable || !widget.Enabled || !widget.Visible)) widget = null;
        if (widget == Focused) return;
        var old = Focused;
        Focused = widget;
        old?.OnFocusChanged(false);
        widget?.OnFocusChanged(true);
        if (reveal && widget is not null)
            for (var p = widget.Parent; p is not null; p = p.Parent)
                if (p is IScrollHost host) host.Reveal(widget.Bounds);
        if (announce && widget is not null) Announced?.Invoke(widget.Describe());
        RequestPaint();
    }

    public IReadOnlyList<Widget> FocusOrder()
    {
        var list = new List<Widget>();
        void Walk(Widget w)
        {
            if (!w.Visible || !w.Enabled) return;
            if (w.Focusable) list.Add(w);
            foreach (var c in w.Children) Walk(c);
        }
        Walk(Root);
        return list;
    }

    public void FocusNext(bool backwards)
    {
        KeyboardMode = true;
        var order = FocusOrder();
        if (order.Count == 0) return;
        var i = Focused is null ? -1 : order.ToList().IndexOf(Focused);
        var next = backwards ? (i <= 0 ? order.Count - 1 : i - 1) : (i + 1) % order.Count;
        Focus(order[next]);
    }

    public void FocusFirst() => Focus(FocusOrder().FirstOrDefault(), announce: false);

    /// <summary>Called when a widget is taken off the panel, so nothing keeps pointing at it.</summary>
    internal void Forget(Widget removed)
    {
        if (Focused is { } f && f.IsWithin(removed)) Focused = null;
        if (Hovered is { } h && h.IsWithin(removed)) Hovered = null;
        if (Captured is { } c && c.IsWithin(removed)) Captured = null;
    }

    private void SetHover(Widget? w)
    {
        if (w == Hovered) return;
        var old = Hovered;
        Hovered = w;
        old?.OnHoverChanged(false);
        w?.OnHoverChanged(true);
        RequestPaint();
    }

    // ------------------------------------------------------------------------------------------------------------------------------- pointer

    public bool Pointer(PointerEvent e)
    {
        switch (e.Kind)
        {
            case PointerKind.Leave:
                if (Captured is null) SetHover(null);
                return false;

            case PointerKind.Move:
            {
                var hit = Root.HitTest(e.X, e.Y);
                SetHover(hit);
                var target = Captured ?? hit;
                return target is not null && Deliver(target, e);
            }

            case PointerKind.Down:
            case PointerKind.DoubleClick:
            {
                KeyboardMode = false;
                var hit = Root.HitTest(e.X, e.Y);
                SetHover(hit);
                if (hit is null) return false;
                if (e.Button == PointerButton.Left)
                {
                    Captured = hit;
                    var focusable = hit;
                    while (focusable is not null && !focusable.Focusable) focusable = focusable.Parent;
                    if (focusable is not null && focusable.Enabled) Focus(focusable, reveal: false);
                }
                var handled = Deliver(hit, e);
                if (!handled && e.Kind == PointerKind.DoubleClick) handled = Deliver(hit, e with { Kind = PointerKind.Down });
                RequestPaint();
                return handled;
            }

            case PointerKind.Up:
            {
                var target = Captured ?? Root.HitTest(e.X, e.Y);
                var hit = Root.HitTest(e.X, e.Y);
                var handled = target is not null && Deliver(target, e);
                if (e.Button == PointerButton.Left) Captured = null;
                SetHover(hit);
                RequestPaint();
                return handled;
            }

            case PointerKind.Wheel:
            {
                var hit = Root.HitTest(e.X, e.Y);
                return hit is not null && Deliver(hit, e);
            }
        }
        return false;
    }

    private bool Deliver(Widget target, PointerEvent e)
    {
        for (var w = target; w is not null; w = w.Parent)
            if (w.Enabled && w.OnPointer(e, Ui)) return true;
        return false;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- keyboard

    public bool Key(KeyEvent e)
    {
        if (e.Down && e.VirtualKey is not (Keys.Shift or Keys.Control)) KeyboardMode = true;
        for (var w = Focused; w is not null; w = w.Parent)
            if (w.Enabled && w.OnKey(e, Ui)) return true;
        if (!e.Down) return false;

        switch (e.VirtualKey)
        {
            case Keys.Tab:
                FocusNext(Keys.Shifted(e));
                return true;
            case Keys.Enter when DefaultAction is not null:
                DefaultAction();
                return true;
            case Keys.Escape when CancelAction is not null:
                CancelAction();
                return true;
        }
        return false;
    }

    public bool Text(string text)
    {
        for (var w = Focused; w is not null; w = w.Parent)
            if (w.Enabled && w.OnText(text, Ui)) return true;
        return false;
    }

    public bool Composition(CompositionEvent e)
    {
        for (var w = Focused; w is not null; w = w.Parent)
            if (w.Enabled && w.OnComposition(e, Ui)) return true;
        return false;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- reading the panel

    /// <summary>Everything on the panel that has a name, in reading order, as a screen reader would list it.</summary>
    public IReadOnlyList<AccessibleNode> Accessible()
    {
        var list = new List<AccessibleNode>();
        // a widget under one that is switched off (the panel under a question slip) is out of reach too, and is reported as such; one scrolled out of a page is listed
        // (the keyboard can still bring it into view) but marked as not on screen
        void Walk(Widget w, bool enabled, RectF? clip)
        {
            if (!w.Visible) return;
            enabled &= w.Enabled;
            var b = w.Bounds;
            var onScreen = true;
            RectF? showing = null;
            if (clip is { } c)
            {
                var l = Math.Max(b.X, c.X);
                var t = Math.Max(b.Y, c.Y);
                var r = Math.Min(b.Right, c.Right);
                var bottom = Math.Min(b.Bottom, c.Bottom);
                onScreen = r > l && bottom > t;
                showing = onScreen ? RectF.FromLtrb(l, t, r, bottom) : default(RectF);
            }
            if (!w.Decorative && (w.AccessibleName.Length > 0 || w.Focusable)) list.Add(new AccessibleNode(w.AccessibleName, w.Role, w.ValueText, b, w.Focused, enabled, onScreen, showing));
            var inner = clip;
            if (w is IClipsChildren host)
            {
                var h = host.ClipBounds;
                inner = clip is { } o ? RectF.FromLtrb(Math.Max(o.X, h.X), Math.Max(o.Y, h.Y), Math.Min(o.Right, h.Right), Math.Min(o.Bottom, h.Bottom)) : h;
            }
            foreach (var child in w.Children) Walk(child, enabled, inner);
        }
        Walk(Root, true, null);
        return list;
    }
}
