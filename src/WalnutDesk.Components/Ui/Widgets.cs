using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.Windows;
using WalnutDesk.Rendering.Drawing;
using WalnutDesk.Rendering.Text;

namespace WalnutDesk.Components.Ui;

/// <summary>Splitting an area into rows or columns. A positive size is in pixels; a negative one is a share of what is left (-1 and -2 give one third and two thirds).</summary>
public static class Lay
{
    public static RectF[] Rows(RectF area, float gap, params float[] heights) => Split(area, gap, heights, vertical: true);
    public static RectF[] Cols(RectF area, float gap, params float[] widths) => Split(area, gap, widths, vertical: false);

    private static RectF[] Split(RectF area, float gap, float[] sizes, bool vertical)
    {
        var total = vertical ? area.Height : area.Width;
        var fixedSum = sizes.Where(s => s >= 0f).Sum() + gap * Math.Max(0, sizes.Length - 1);
        var weights = -sizes.Where(s => s < 0f).Sum();
        var free = Math.Max(0f, total - fixedSum);
        var result = new RectF[sizes.Length];
        var pos = vertical ? area.Y : area.X;
        for (var i = 0; i < sizes.Length; i++)
        {
            var size = sizes[i] >= 0f ? sizes[i] : weights <= 0f ? 0f : free * (-sizes[i] / weights);
            result[i] = vertical ? new RectF(area.X, pos, area.Width, size) : new RectF(pos, area.Y, size, area.Height);
            pos += size + gap;
        }
        return result;
    }

    public static RectF Inset(RectF r, float all) => RectF.FromLtrb(r.X + all, r.Y + all, r.Right - all, r.Bottom - all);
    public static RectF Inset(RectF r, float x, float y) => RectF.FromLtrb(r.X + x, r.Y + y, r.Right - x, r.Bottom - y);

    /// <summary>Widths for things that share a row: each as wide as it wants when there is room, otherwise all shrunk by the same share (not below <paramref name="min"/> unless even that does not fit).</summary>
    public static float[] Share(float available, float gap, float min, params float[] wanted)
    {
        var room = Math.Max(0f, available - gap * Math.Max(0, wanted.Length - 1));
        var total = wanted.Sum();
        if (total <= room || total <= 0f) return wanted.ToArray();
        var factor = room / total;
        var widths = wanted.Select(w => Math.Max(Math.Min(min, w), w * factor)).ToArray();
        var sum = widths.Sum();
        if (sum > room && sum > 0f) widths = widths.Select(w => w * room / sum).ToArray();
        return widths;
    }

    /// <summary>Places things left to right in a row (see <see cref="Share"/> for how wide each is).</summary>
    public static RectF[] RowOf(RectF area, float gap, float min, params float[] wanted)
    {
        var widths = Share(area.Width, gap, min, wanted);
        var result = new RectF[widths.Length];
        var x = area.X;
        for (var i = 0; i < widths.Length; i++)
        {
            result[i] = new RectF(x, area.Y, widths[i], area.Height);
            x += widths[i] + gap;
        }
        return result;
    }
}

public sealed class Label : Widget
{
    public Label(string text = "") { Text = text; }

    public string Text { get; set; }
    public float SizeDp { get; set; } = 14f;
    public LabelFont Font { get; set; } = LabelFont.Sans;
    public Tone Tone { get; set; } = Tone.Ink;
    public TextAlign Align { get; set; } = TextAlign.Left;
    public VAlign Vertical { get; set; } = VAlign.Middle;
    public bool Wrap { get; set; }
    public int MaxLines { get; set; } = int.MaxValue;
    public float Spacing { get; set; } = 1.3f;

    public override string Role => "text";
    protected override string DefaultName => Text;

    /// <summary>How tall the text is when wrapped to a width (for laying out what is below it).</summary>
    public float HeightFor(UiContext ui, float width) =>
        Wrap ? ui.WrappedHeight(Text, ui.Theme.FontFor(Font), SizeDp, width, Spacing, MaxLines) : ui.LineHeight(ui.Theme.FontFor(Font), SizeDp, Spacing);

    protected override void PaintSelf(Canvas canvas, UiContext ui)
    {
        if (Text.Length == 0) return;
        var font = ui.Theme.FontFor(Font);
        var color = ui.Theme.ToneColor(Tone);
        if (Wrap) ui.DrawWrapped(canvas, Text, font, SizeDp, Bounds, color, Spacing, MaxLines, Align);
        else ui.DrawText(canvas, Text, font, SizeDp, Bounds, color, Align, Vertical, ellipsis: true, Opacity);
    }
}

public sealed class Separator : Widget
{
    public bool Vertical { get; set; }

    protected override void PaintSelf(Canvas canvas, UiContext ui)
    {
        var w = Math.Max(1f, ui.Px(1f));
        if (Vertical) canvas.FillRect(new RectF(Bounds.X + Bounds.Width / 2f - w / 2f, Bounds.Y, w, Bounds.Height), ui.Brush(ui.Theme.Rule));
        else canvas.FillRect(new RectF(Bounds.X, Bounds.Y + Bounds.Height / 2f - w / 2f, Bounds.Width, w), ui.Brush(ui.Theme.Rule));
    }
}

/// <summary>Plain is a paper button; Primary and Danger are filled; Flat has no box until pointed at; OnDark is for buttons on the wood and felt of the drawer and shelf.</summary>
public enum ButtonStyle { Plain, Primary, Danger, Flat, OnDark }

public sealed class Button : Widget
{
    public Button(string text = "", Glyph glyph = Glyph.None, ButtonStyle style = ButtonStyle.Plain)
    {
        Text = text;
        Glyph = glyph;
        Style = style;
    }

    public string Text { get; set; }
    public Glyph Glyph { get; set; }
    public ButtonStyle Style { get; set; }
    public float SizeDp { get; set; } = 14f;
    public LabelFont Font { get; set; } = LabelFont.Sans;
    /// <summary>Shown as the current choice of a row of buttons (a tab, a view).</summary>
    public bool Selected { get; set; }
    public TextAlign Align { get; set; } = TextAlign.Center;

    public event Action? Clicked;

    public override string Role => "button";
    protected override string DefaultName => Text;
    public override bool Focusable => true;
    protected override bool Hittable => true;
    public override CursorKind Cursor => CursorKind.Hand;
    public override string ValueText => Selected ? "selected" : string.Empty;

    public void Click()
    {
        if (Enabled) Clicked?.Invoke();
    }

    public override bool OnPointer(PointerEvent e, UiContext ui)
    {
        if (e.Button != PointerButton.Left && e.Kind != PointerKind.Move) return false;
        switch (e.Kind)
        {
            case PointerKind.Down:
            case PointerKind.DoubleClick:
                return true;
            case PointerKind.Up:
                if (Bounds.Contains(e.X, e.Y)) Click();
                return true;
            case PointerKind.Move:
                return true;
        }
        return false;
    }

    public override bool OnKey(KeyEvent e, UiContext ui)
    {
        if (e.VirtualKey is not (Keys.Enter or Keys.Space)) return false;
        if (e.Down && !e.Repeat) Click();
        return true;
    }

    protected override void PaintSelf(Canvas canvas, UiContext ui)
    {
        var t = ui.Theme;
        var hot = Enabled && (Hovered || Pressed);
        Rgba fill, text;
        Rgba? border = null;
        switch (Style)
        {
            case ButtonStyle.Primary:
                fill = Pressed ? t.AccentPress : Hovered ? t.AccentHover : t.Accent;
                text = t.OnAccent;
                break;
            case ButtonStyle.Danger:
                fill = t.Danger.Scaled(Pressed ? 0.85f : Hovered ? 1.1f : 1f);
                text = t.OnAccent;
                break;
            case ButtonStyle.Flat:
                fill = hot ? t.PaperShade : Selected ? t.PaperShade : Rgba.Transparent;
                text = t.Ink;
                break;
            case ButtonStyle.OnDark:
                fill = t.OnDark.WithAlpha(Pressed ? 0.30f : hot ? 0.18f : Selected ? 0.14f : 0f);
                text = t.OnDark;
                border = t.OnDark.WithAlpha(Selected ? 1f : 0.7f);
                break;
            default:
                fill = Pressed ? t.PaperShade.Scaled(0.94f) : hot ? t.PaperShade : t.Field;
                text = t.Ink;
                border = Selected ? t.Accent : t.FieldRule;
                break;
        }
        if (t.HighContrast && hot && Style is not ButtonStyle.Primary) { fill = t.Ink; text = t.Paper; }
        if (t.HighContrast && Style == ButtonStyle.Flat && !hot) border = t.FieldRule;

        var op = Opacity;
        if (fill.A > 0f) ui.FillRound(canvas, Bounds, 6f, fill, op);
        if (border is { } b) ui.StrokeRound(canvas, Bounds, 6f, Selected ? 2f : 1f, b, op);
        if (Selected && Style is ButtonStyle.Flat) canvas.FillRect(new RectF(Bounds.X, Bounds.Y + ui.Px(6f), Math.Max(2f, ui.Px(3f)), Bounds.Height - ui.Px(12f)), ui.Brush(t.Accent), op);

        var pad = ui.Px(10f);
        var inner = Lay.Inset(Bounds, pad, 0f);
        var gsize = Math.Min(Bounds.Height - ui.Px(10f), ui.FontPx(SizeDp) * 1.25f);
        var font = t.FontFor(Font);
        var textWidth = Text.Length == 0 ? 0f : Math.Min(inner.Width - (Glyph == Glyph.None ? 0f : gsize + ui.Px(6f)), ui.TextWidth(font, SizeDp, Text));
        var contentWidth = textWidth + (Glyph == Glyph.None ? 0f : gsize + (Text.Length == 0 ? 0f : ui.Px(6f)));
        var x = Align == TextAlign.Left ? inner.X : inner.X + Math.Max(0f, (inner.Width - contentWidth) / 2f);
        if (Glyph != Glyph.None)
        {
            Glyphs.Draw(canvas, Glyph, new RectF(x, Bounds.Y + (Bounds.Height - gsize) / 2f, gsize, gsize), text.WithAlpha(text.A * op));
            x += gsize + (Text.Length == 0 ? 0f : ui.Px(6f));
        }
        if (Text.Length > 0) ui.DrawText(canvas, Text, font, SizeDp, new RectF(x, Bounds.Y, Math.Max(1f, textWidth + 2f), Bounds.Height), text, TextAlign.Left, VAlign.Middle, true, op);
        PaintFocus(canvas, ui);
    }
}

public sealed class Toggle : Widget
{
    public Toggle(string text = "", bool isChecked = false) { Text = text; Checked = isChecked; }

    public string Text { get; set; }
    public bool Checked { get; set; }
    public float SizeDp { get; set; } = 14f;
    /// <summary>For a switch on dark metal or wood: light writing, a brass track when on.</summary>
    public bool OnDark { get; set; }
    /// <summary>Writes the text over as many lines as it needs (the row grows: see <see cref="HeightFor"/>) instead of cutting it off.</summary>
    public bool Wrap { get; set; }
    public event Action<bool>? Changed;

    /// <summary>How tall the switch needs to be in a row this wide: one line of text with room to spare, or as many lines as the text takes when it wraps.</summary>
    public float HeightFor(UiContext ui, float width)
    {
        var line = ui.LineHeight(ui.Theme.Sans, SizeDp);
        var text = Wrap ? ui.WrappedHeight(Text, ui.Theme.Sans, SizeDp, Math.Max(1f, width - ui.Px(48f))) : line;
        return Math.Max(ui.Px(34f), text + ui.Px(12f));
    }

    public override string Role => "switch";
    protected override string DefaultName => Text;
    public override string ValueText => Checked ? "on" : "off";
    public override bool Focusable => true;
    protected override bool Hittable => true;
    public override CursorKind Cursor => CursorKind.Hand;

    public void Set(bool value, bool notify = true)
    {
        if (Checked == value) return;
        Checked = value;
        Invalidate();
        if (notify) Changed?.Invoke(value);
    }

    public override bool OnPointer(PointerEvent e, UiContext ui)
    {
        if (e.Button != PointerButton.Left) return false;
        if (e.Kind == PointerKind.Up && Bounds.Contains(e.X, e.Y)) Set(!Checked);
        return e.Kind is PointerKind.Down or PointerKind.Up or PointerKind.DoubleClick;
    }

    public override bool OnKey(KeyEvent e, UiContext ui)
    {
        if (e.VirtualKey is not (Keys.Enter or Keys.Space)) return false;
        if (e.Down && !e.Repeat) Set(!Checked);
        return true;
    }

    protected override void PaintSelf(Canvas canvas, UiContext ui)
    {
        var t = ui.Theme;
        var op = Opacity;
        var trackW = ui.Px(36f);
        var trackH = ui.Px(20f);
        // the switch is centred in the first line's share of the row (the whole row when the text is on one line)
        var band = Wrap ? Math.Min(Bounds.Height, Math.Max(ui.Px(34f), ui.LineHeight(t.Sans, SizeDp) + ui.Px(12f))) : Bounds.Height;
        var track = new RectF(Bounds.X + ui.Px(2f), Bounds.Y + (band - trackH) / 2f, trackW, trackH);
        var on = OnDark && !t.HighContrast;
        ui.FillRound(canvas, track, 10f, Checked ? (on ? t.Brass : t.Accent) : on ? t.OnDark.WithAlpha(0.22f) : t.HighContrast ? t.Paper : t.Rule, op);
        if (!Checked || t.HighContrast) ui.StrokeRound(canvas, track, 10f, 1f, on ? t.OnDark.WithAlpha(0.85f) : t.FieldRule, op);
        var knob = trackH - ui.Px(6f);
        var kx = Checked ? track.Right - knob - ui.Px(3f) : track.X + ui.Px(3f);
        canvas.FillCircle(kx + knob / 2f, track.Y + trackH / 2f, knob / 2f, ui.Brush(Checked ? (on ? t.Ink : t.OnAccent) : on ? t.OnDark : t.HighContrast ? t.Ink : t.Field), op);
        var textBox = new RectF(track.Right + ui.Px(10f), Bounds.Y, Math.Max(1f, Bounds.Right - track.Right - ui.Px(10f)), Bounds.Height);
        if (Wrap)
        {
            var top = Bounds.Y + (band - ui.LineHeight(t.Sans, SizeDp)) / 2f;
            var color = OnDark ? t.OnDark : t.Ink;
            ui.DrawWrapped(canvas, Text, t.Sans, SizeDp, new RectF(textBox.X, top, textBox.Width, Math.Max(1f, Bounds.Bottom - top)), color.WithAlpha(color.A * op));
        }
        else ui.DrawText(canvas, Text, t.Sans, SizeDp, textBox, OnDark ? t.OnDark : t.Ink, TextAlign.Left, VAlign.Middle, true, op);
        PaintFocus(canvas, ui, 8f);
    }
}

public sealed class Slider : Widget
{
    private bool _dragging;

    public double Minimum { get; set; }
    public double Maximum { get; set; } = 1.0;
    /// <summary>The size of one keyboard step (and what values snap to). 0 means any value.</summary>
    public double Step { get; set; } = 0.01;
    public Func<double, string>? Format { get; set; }

    private double _value;
    public double Value
    {
        get => _value;
        set => _value = Snap(value);
    }

    public event Action<double>? Changed;
    /// <summary>Raised when a drag ends or a key is pressed: the moment to write something down (while dragging, <see cref="Changed"/> is raised for every move).</summary>
    public event Action<double>? Committed;

    public override string Role => "slider";
    public override string ValueText => Format?.Invoke(Value) ?? $"{Math.Round((Value - Minimum) / Math.Max(1e-9, Maximum - Minimum) * 100)} percent";
    public override bool Focusable => true;
    protected override bool Hittable => true;
    public override CursorKind Cursor => CursorKind.Hand;

    private double Snap(double v)
    {
        v = Math.Clamp(v, Minimum, Maximum);
        if (Step > 0) v = Minimum + Math.Round((v - Minimum) / Step) * Step;
        return Math.Clamp(v, Minimum, Maximum);
    }

    /// <summary>Sets the value without raising events (the system changed it, not the person).</summary>
    public void SetSilently(double value)
    {
        var v = Snap(value);
        if (_dragging || v == _value) return;
        _value = v;
        Invalidate();
    }

    private void Set(double value, bool commit)
    {
        var v = Snap(value);
        var changed = v != _value;
        _value = v;
        if (changed) { Invalidate(); Changed?.Invoke(v); }
        if (commit) Committed?.Invoke(_value);
    }

    private (float Left, float Right) Track(UiContext ui) => (Bounds.X + ui.Px(11f), Bounds.Right - ui.Px(11f));

    private double FromX(float x, UiContext ui)
    {
        var (l, r) = Track(ui);
        var f = r <= l ? 0.0 : Math.Clamp((x - l) / (r - l), 0f, 1f);
        return Minimum + f * (Maximum - Minimum);
    }

    public override bool OnPointer(PointerEvent e, UiContext ui)
    {
        switch (e.Kind)
        {
            case PointerKind.Down when e.Button == PointerButton.Left:
            case PointerKind.DoubleClick when e.Button == PointerButton.Left:
                _dragging = true;
                Set(FromX(e.X, ui), commit: false);
                return true;
            case PointerKind.Move when _dragging:
                Set(FromX(e.X, ui), commit: false);
                return true;
            case PointerKind.Up when e.Button == PointerButton.Left && _dragging:
                _dragging = false;
                Set(FromX(e.X, ui), commit: true);
                return true;
            case PointerKind.Wheel:
                Set(_value + Math.Sign(e.WheelDelta) * Math.Max(Step, (Maximum - Minimum) / 20.0), commit: true);
                return true;
        }
        return false;
    }

    public override bool OnKey(KeyEvent e, UiContext ui)
    {
        if (!e.Down) return false;
        var step = Step > 0 ? Step : (Maximum - Minimum) / 100.0;
        var big = Math.Max(step, (Maximum - Minimum) / 10.0);
        switch (e.VirtualKey)
        {
            case Keys.Left: case Keys.Down: Set(_value - step, true); return true;
            case Keys.Right: case Keys.Up: Set(_value + step, true); return true;
            case Keys.PageDown: Set(_value - big, true); return true;
            case Keys.PageUp: Set(_value + big, true); return true;
            case Keys.Home: Set(Minimum, true); return true;
            case Keys.End: Set(Maximum, true); return true;
        }
        return false;
    }

    protected override void PaintSelf(Canvas canvas, UiContext ui)
    {
        var t = ui.Theme;
        var op = Opacity;
        var (l, r) = Track(ui);
        var cy = Bounds.Y + Bounds.Height / 2f;
        var grooveH = ui.Px(6f);
        var groove = new RectF(l, cy - grooveH / 2f, r - l, grooveH);
        var f = (float)((Value - Minimum) / Math.Max(1e-9, Maximum - Minimum));
        var kx = l + (r - l) * f;
        ui.FillRound(canvas, groove, 3f, t.Rule, op);
        if (t.HighContrast) ui.StrokeRound(canvas, groove, 3f, 1f, t.FieldRule, op);
        ui.FillRound(canvas, new RectF(l, groove.Y, Math.Max(grooveH, kx - l), grooveH), 3f, t.Accent, op);
        var radius = ui.Px(9f);
        canvas.FillCircle(kx, cy, radius, ui.Brush(t.Field), op);
        canvas.StrokeCircle(kx, cy, radius - 1f, Math.Max(1.5f, ui.Px(1.5f)), ui.Brush(Focused || _dragging ? t.Accent : t.Ink), op);
        if (Focused && Root is { } root && root.FocusRingsVisible)
            canvas.StrokeCircle(kx, cy, radius + ui.Px(3f), Math.Max(2f, ui.Px(2f)), ui.Brush(t.Focus));
    }
}

/// <summary>
/// A row of choices of which one is chosen (the left and right arrow keys move along it). When the labels would not fit side by side the panel can lay them one above
/// another instead, each with a round mark (<see cref="Vertical"/>).
/// </summary>
public sealed class Segmented : Widget
{
    private IReadOnlyList<string> _options = Array.Empty<string>();
    private int _hover = -1;

    public IReadOnlyList<string> Options
    {
        get => _options;
        set { _options = value; if (SelectedIndex >= value.Count) SelectedIndex = Math.Max(0, value.Count - 1); Invalidate(); }
    }

    public int SelectedIndex { get; private set; }
    public float SizeDp { get; set; } = 13f;
    /// <summary>The choices one above another, each with a round mark, instead of side by side.</summary>
    public bool Vertical { get; set; }
    public event Action<int>? Changed;

    public override string Role => "radio group";
    public override string ValueText => SelectedIndex >= 0 && SelectedIndex < _options.Count ? _options[SelectedIndex] : string.Empty;
    public override bool Focusable => true;
    protected override bool Hittable => true;
    public override CursorKind Cursor => CursorKind.Hand;

    public void Select(int index, bool notify = true)
    {
        index = Math.Clamp(index, 0, Math.Max(0, _options.Count - 1));
        if (index == SelectedIndex) return;
        SelectedIndex = index;
        Invalidate();
        if (notify) Changed?.Invoke(index);
    }

    /// <summary>Whether every label fits in its share of this width when they stand side by side.</summary>
    public bool FitsSideBySide(UiContext ui, float width)
    {
        if (_options.Count == 0) return true;
        var widest = 0f;
        foreach (var o in _options) widest = Math.Max(widest, ui.TextWidth(ui.Theme.SansBold, SizeDp, o));
        return (widest + ui.Px(20f)) * _options.Count <= width;
    }

    /// <summary>The height of one row of choices (the whole widget when they stand side by side).</summary>
    public float RowHeight(UiContext ui) => Math.Max(ui.Px(34f), ui.LineHeight(ui.Theme.Sans, SizeDp) + ui.Px(14f));

    /// <summary>How tall the widget needs to be as it is laid out now.</summary>
    public float PreferredHeight(UiContext ui) => Vertical ? RowHeight(ui) * Math.Max(1, _options.Count) : RowHeight(ui);

    private RectF Segment(int i)
    {
        var w = Bounds.Width / Math.Max(1, _options.Count);
        return new RectF(Bounds.X + w * i, Bounds.Y, w, Bounds.Height);
    }

    private int RowAt(float y, UiContext ui)
    {
        var i = (int)Math.Floor((y - Bounds.Y) / RowHeight(ui));
        return i >= 0 && i < _options.Count ? i : -1;
    }

    public override bool OnPointer(PointerEvent e, UiContext ui)
    {
        if (_options.Count == 0) return false;
        if (e.Kind == PointerKind.Move && Vertical)
        {
            var row = RowAt(e.Y, ui);
            if (row != _hover) { _hover = row; Invalidate(); }
            return false;
        }
        if (e.Button != PointerButton.Left) return false;
        if (e.Kind is PointerKind.Down or PointerKind.DoubleClick)
        {
            var i = Vertical ? RowAt(e.Y, ui) : (int)Math.Clamp((e.X - Bounds.X) / (Bounds.Width / _options.Count), 0, _options.Count - 1);
            if (i >= 0) Select(i);
            return true;
        }
        return e.Kind == PointerKind.Up;
    }

    public override void OnHoverChanged(bool hovered)
    {
        if (!hovered && _hover != -1) { _hover = -1; Invalidate(); }
    }

    public override bool OnKey(KeyEvent e, UiContext ui)
    {
        if (!e.Down) return false;
        switch (e.VirtualKey)
        {
            case Keys.Left: case Keys.Up: Select(SelectedIndex - 1); return true;
            case Keys.Right: case Keys.Down: Select(SelectedIndex + 1); return true;
            case Keys.Home: Select(0); return true;
            case Keys.End: Select(_options.Count - 1); return true;
        }
        return false;
    }

    protected override void PaintSelf(Canvas canvas, UiContext ui)
    {
        if (_options.Count == 0) return;
        var t = ui.Theme;
        var op = Opacity;
        if (Vertical)
        {
            PaintRows(canvas, ui, t, op);
            return;
        }
        ui.FillRound(canvas, Bounds, 6f, t.Field, op);
        for (var i = 0; i < _options.Count; i++)
        {
            var seg = Segment(i);
            var selected = i == SelectedIndex;
            if (selected) ui.FillRound(canvas, Lay.Inset(seg, ui.Px(2f)), 5f, t.Accent, op);
            ui.DrawText(canvas, _options[i], selected ? t.SansBold : t.Sans, SizeDp, Lay.Inset(seg, ui.Px(6f), 0f), selected ? t.OnAccent : t.Ink, TextAlign.Center, VAlign.Middle, true, op);
        }
        ui.StrokeRound(canvas, Bounds, 6f, 1f, t.FieldRule, op);
        PaintFocus(canvas, ui);
    }

    private void PaintRows(Canvas canvas, UiContext ui, Theme t, float op)
    {
        var h = RowHeight(ui);
        for (var i = 0; i < _options.Count; i++)
        {
            var row = new RectF(Bounds.X, Bounds.Y + i * h, Bounds.Width, h);
            var selected = i == SelectedIndex;
            var inner = Lay.Inset(row, ui.Px(2f), ui.Px(1f));
            if (selected)
            {
                if (t.HighContrast)
                {
                    ui.FillRound(canvas, inner, 6f, t.PaperShade, op);
                    ui.StrokeRound(canvas, inner, 6f, 3f, t.Accent, op);
                }
                else ui.FillRound(canvas, inner, 6f, t.Accent, 0.14f * op);
            }
            else if (i == _hover && Enabled) ui.FillRound(canvas, inner, 6f, t.PaperShade, op);
            var r = Math.Min(ui.Px(8f), h / 3f);
            var cx = row.X + ui.Px(14f) + r;
            var cy = row.Y + h / 2f;
            canvas.StrokeCircle(cx, cy, r, Math.Max(1.5f, ui.Px(1.5f)), ui.Brush(selected ? t.Accent : t.FieldRule), op);
            if (selected) canvas.FillCircle(cx, cy, r * 0.5f, ui.Brush(t.Accent), op);
            var textLeft = cx + r + ui.Px(10f);
            ui.DrawText(canvas, _options[i], selected ? t.SansBold : t.Sans, SizeDp, new RectF(textLeft, row.Y, Math.Max(1f, row.Right - textLeft - ui.Px(8f)), h), t.Ink, TextAlign.Left, VAlign.Middle, true, op);
        }
        PaintFocus(canvas, ui);
    }
}

/// <summary>
/// One choice out of several, shown between two arrows. Pressing the left or the right half steps back or on; the arrow keys do the same, and Home and End jump to
/// the first and last choice. For a long list that would take too much room as a row of buttons or a column of marks.
/// </summary>
public sealed class Stepper : Widget
{
    private IReadOnlyList<string> _options = Array.Empty<string>();

    public IReadOnlyList<string> Options
    {
        get => _options;
        set { _options = value; if (SelectedIndex >= value.Count) SelectedIndex = Math.Max(0, value.Count - 1); Invalidate(); }
    }

    public int SelectedIndex { get; private set; }
    public float SizeDp { get; set; } = 14f;
    public event Action<int>? Changed;

    public override string Role => "spin button";
    public override string ValueText => SelectedIndex >= 0 && SelectedIndex < _options.Count ? _options[SelectedIndex] : string.Empty;
    public override bool Focusable => true;
    protected override bool Hittable => true;
    public override CursorKind Cursor => CursorKind.Hand;

    public void Select(int index, bool notify = true)
    {
        index = Math.Clamp(index, 0, Math.Max(0, _options.Count - 1));
        if (index == SelectedIndex) return;
        SelectedIndex = index;
        Invalidate();
        if (notify) Changed?.Invoke(index);
    }

    public override bool OnPointer(PointerEvent e, UiContext ui)
    {
        if (e.Button != PointerButton.Left || _options.Count == 0) return false;
        if (e.Kind is PointerKind.Down or PointerKind.DoubleClick)
        {
            Select(e.X < Bounds.X + Bounds.Width / 2f ? SelectedIndex - 1 : SelectedIndex + 1);
            return true;
        }
        return e.Kind == PointerKind.Up;
    }

    public override bool OnKey(KeyEvent e, UiContext ui)
    {
        if (!e.Down) return false;
        switch (e.VirtualKey)
        {
            case Keys.Left: case Keys.Up: Select(SelectedIndex - 1); return true;
            case Keys.Right: case Keys.Down: Select(SelectedIndex + 1); return true;
            case Keys.Home: Select(0); return true;
            case Keys.End: Select(_options.Count - 1); return true;
        }
        return false;
    }

    protected override void PaintSelf(Canvas canvas, UiContext ui)
    {
        var t = ui.Theme;
        var op = Opacity;
        ui.FillRound(canvas, Bounds, 6f, t.Field, op);
        ui.StrokeRound(canvas, Bounds, 6f, 1f, t.FieldRule, op);
        var arrow = Math.Min(Bounds.Height, ui.Px(40f));
        var glyph = arrow * 0.5f;
        var canBack = SelectedIndex > 0;
        var canOn = SelectedIndex < _options.Count - 1;
        var left = new RectF(Bounds.X + (arrow - glyph) / 2f, Bounds.Y + (Bounds.Height - glyph) / 2f, glyph, glyph);
        var right = new RectF(Bounds.Right - arrow + (arrow - glyph) / 2f, left.Y, glyph, glyph);
        Glyphs.Draw(canvas, Glyph.ChevronLeft, left, t.Ink.WithAlpha(canBack ? op : 0.3f * op));
        Glyphs.Draw(canvas, Glyph.ChevronRight, right, t.Ink.WithAlpha(canOn ? op : 0.3f * op));
        var text = SelectedIndex >= 0 && SelectedIndex < _options.Count ? _options[SelectedIndex] : string.Empty;
        ui.DrawText(canvas, text, t.SansBold, SizeDp, new RectF(Bounds.X + arrow, Bounds.Y, Math.Max(1f, Bounds.Width - arrow * 2f), Bounds.Height), t.Ink, TextAlign.Center, VAlign.Middle, true, op);
        PaintFocus(canvas, ui);
    }
}
