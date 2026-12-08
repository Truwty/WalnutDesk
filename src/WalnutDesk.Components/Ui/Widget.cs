using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.Windows;
using WalnutDesk.Rendering.Drawing;

namespace WalnutDesk.Components.Ui;

/// <summary>Virtual-key codes the panels react to.</summary>
public static class Keys
{
    public const int Backspace = 0x08, Tab = 0x09, Enter = 0x0D, Shift = 0x10, Control = 0x11, Escape = 0x1B, Space = 0x20, PageUp = 0x21, PageDown = 0x22, End = 0x23, Home = 0x24;
    public const int Left = 0x25, Up = 0x26, Right = 0x27, Down = 0x28, Insert = 0x2D, Delete = 0x2E;
    public const int A = 0x41, C = 0x43, F = 0x46, N = 0x4E, V = 0x56, X = 0x58, Y = 0x59, Z = 0x5A;
    public const int F1 = 0x70, F2 = 0x71, F3 = 0x72, F5 = 0x74;

    public static bool Ctrl(KeyEvent e) => (e.Modifiers & KeyModifiers.Control) != 0;
    public static bool Shifted(KeyEvent e) => (e.Modifiers & KeyModifiers.Shift) != 0;
    public static bool Alt(KeyEvent e) => (e.Modifiers & KeyModifiers.Alt) != 0;
}

/// <summary>One thing on a panel: a label, a button, a list. Widgets know their own place on the panel (in pixels) and draw and react to input themselves.</summary>
public abstract class Widget
{
    private readonly List<Widget> _children = new();
    private UiRoot? _root;

    /// <summary>Where it is on the panel, in pixels. The panel's layout sets this.</summary>
    public RectF Bounds { get; set; }
    public bool Visible { get; set; } = true;
    public bool Enabled { get; set; } = true;

    /// <summary>What a screen reader says for it; when empty, a widget uses its own text.</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>A little more explanation for a screen reader and for the hint line.</summary>
    public string Hint { get; set; } = string.Empty;

    /// <summary>True for something that only decorates (a value written beside a slider that the slider already announces): a screen reader is not told about it.</summary>
    public bool Decorative { get; set; }

    public virtual string Role => "group";
    public virtual string ValueText => string.Empty;
    protected virtual string DefaultName => string.Empty;
    public string AccessibleName => Name.Length > 0 ? Name : DefaultName;

    public Widget? Parent { get; private set; }
    public IReadOnlyList<Widget> Children => _children;

    public UiRoot? Root
    {
        get => _root;
        internal set
        {
            _root = value;
            foreach (var c in _children) c.Root = value;
        }
    }

    public virtual bool Focusable => false;
    public bool Focused => Root is { } r && r.Focused == this;
    public bool Hovered => Root is { } r && r.Hovered == this;
    public bool Pressed => Root is { } r && r.Captured == this && r.Hovered == this;
    public virtual CursorKind Cursor => Enabled ? CursorKind.Arrow : CursorKind.Arrow;

    /// <summary>Where the text caret is on the panel, for the input method (only a text box has one).</summary>
    public virtual RectI? CaretRect => null;

    /// <summary>True when the widget is moving on its own (a hover fade, a scroll glide) and wants to be redrawn every frame.</summary>
    public virtual bool IsAnimating => false;

    public T Add<T>(T child) where T : Widget
    {
        child.Parent?.Remove(child);
        child.Parent = this;
        _children.Add(child);
        child.Root = _root;
        Invalidate();
        return child;
    }

    public void Remove(Widget child)
    {
        if (!_children.Remove(child)) return;
        _root?.Forget(child);
        child.Parent = null;
        child.Root = null;
        Invalidate();
    }

    public void Clear()
    {
        foreach (var c in _children.ToList()) Remove(c);
    }

    public void Invalidate() => _root?.RequestPaint();

    public IEnumerable<Widget> Descendants()
    {
        foreach (var c in _children)
        {
            yield return c;
            foreach (var d in c.Descendants()) yield return d;
        }
    }

    public bool IsWithin(Widget ancestor)
    {
        for (var w = this; w is not null; w = w.Parent) if (w == ancestor) return true;
        return false;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- drawing

    public void Paint(Canvas canvas, UiContext ui)
    {
        if (!Visible) return;
        PaintSelf(canvas, ui);
        PaintChildren(canvas, ui);
        PaintOver(canvas, ui);
    }

    protected virtual void PaintSelf(Canvas canvas, UiContext ui) { }
    protected virtual void PaintOver(Canvas canvas, UiContext ui) { }

    protected virtual void PaintChildren(Canvas canvas, UiContext ui)
    {
        foreach (var c in _children) c.Paint(canvas, ui);
    }

    /// <summary>The ring round a control that has the keyboard (drawn when the keyboard was used last, or always in high contrast).</summary>
    protected void PaintFocus(Canvas canvas, UiContext ui, float radiusDp = 6f)
    {
        if (!Focused || Root is null) return;
        if (Root.FocusRingsVisible) ui.FocusRing(canvas, Bounds, radiusDp);
    }

    /// <summary>The same ring for a round control (a knob, a key): it follows the circle, not the box it sits in.</summary>
    protected void PaintFocusCircle(Canvas canvas, UiContext ui, float cx, float cy, float radius)
    {
        if (!Focused || Root is null) return;
        if (Root.FocusRingsVisible)
            canvas.StrokeCircle(cx, cy, radius + ui.Px(3f), Math.Max(2f, ui.Px(2f)), ui.Brush(ui.Theme.Focus));
    }

    protected float Opacity => Enabled ? 1f : 0.45f;

    // ------------------------------------------------------------------------------------------------------------------------------- input

    /// <summary>The widget at a point (the topmost one), or null.</summary>
    public virtual Widget? HitTest(float x, float y)
    {
        if (!Visible || !Bounds.Contains(x, y)) return null;
        for (var i = _children.Count - 1; i >= 0; i--)
        {
            var hit = _children[i].HitTest(x, y);
            if (hit is not null) return hit;
        }
        return Hittable ? this : null;
    }

    /// <summary>Whether the widget itself (rather than only what is on it) takes the pointer.</summary>
    protected virtual bool Hittable => false;

    public virtual bool OnPointer(PointerEvent e, UiContext ui) => false;
    public virtual bool OnKey(KeyEvent e, UiContext ui) => false;
    public virtual bool OnText(string text, UiContext ui) => false;
    public virtual bool OnComposition(CompositionEvent e, UiContext ui) => false;
    public virtual void OnFocusChanged(bool focused) { }
    public virtual void OnHoverChanged(bool hovered) { }

    /// <summary>What a screen reader announces when the widget gets the keyboard.</summary>
    public string Describe()
    {
        var parts = new List<string>();
        if (AccessibleName.Length > 0) parts.Add(AccessibleName);
        parts.Add(Role);
        if (ValueText.Length > 0) parts.Add(ValueText);
        if (!Enabled) parts.Add("unavailable");
        if (Hint.Length > 0) parts.Add(Hint);
        return string.Join(", ", parts);
    }
}

/// <summary>A widget that only holds others and has a background.</summary>
public class Box : Widget
{
    public Rgba? Fill { get; set; }
    public float RadiusDp { get; set; }
    public Rgba? Border { get; set; }
    /// <summary>Whether it takes the pointer itself (so a click on the empty part of it does not fall through to what is behind it).</summary>
    public bool TakesPointer { get; set; }
    /// <summary>Hears every key that a widget inside it did not use (a panel's own shortcuts).</summary>
    public Func<KeyEvent, bool>? KeyHandler { get; set; }
    /// <summary>Hears typed text that a widget inside it did not use.</summary>
    public Func<string, bool>? TextHandler { get; set; }

    protected override bool Hittable => TakesPointer;

    public override bool OnKey(KeyEvent e, UiContext ui) => KeyHandler?.Invoke(e) ?? false;
    public override bool OnText(string text, UiContext ui) => TextHandler?.Invoke(text) ?? false;

    protected override void PaintSelf(Canvas canvas, UiContext ui)
    {
        if (Fill is { } fill) ui.FillRound(canvas, Bounds, RadiusDp, fill);
        if (Border is { } border) ui.StrokeRound(canvas, Bounds, RadiusDp, 1f, border);
    }
}
