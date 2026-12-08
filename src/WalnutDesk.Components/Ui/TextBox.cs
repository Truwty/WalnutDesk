using WalnutDesk.Components.Editing;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.Windows;
using WalnutDesk.Rendering.Drawing;
using WalnutDesk.Rendering.Text;

namespace WalnutDesk.Components.Ui;

/// <summary>
/// A place to type: one line (a field) or many (a note). The text, the caret and the undo history are a <see cref="TextEditor"/>; this draws them and turns
/// the pointer, the keys and the input method into calls on it.
/// </summary>
public sealed class TextBox : Widget
{
    private const double ClickInterval = 450;

    private readonly Scroller _scroll = new();
    private TextLayout? _layout;
    private string _layoutText = string.Empty;
    private float _layoutWidth;
    private float _layoutFontPx;
    private float _scrollX;
    private double _blinkOrigin;
    private long _blinkPhase = -1;
    private double _lastClickMs = double.NegativeInfinity;
    private float _lastClickX, _lastClickY;
    private int _clickCount;
    private bool _selecting;
    private RectF _inner;
    private float _lineHeight;
    private Func<string, float>? _measure;

    public TextBox(bool multiline = false, int maxLength = 200_000)
    {
        Editor = new TextEditor(string.Empty, multiline, maxLength);
        Editor.Changed += () => { _blinkOrigin = double.NaN; TextChanged?.Invoke(); Invalidate(); };
        Editor.SelectionChanged += () => { _blinkOrigin = double.NaN; Invalidate(); };
    }

    public TextEditor Editor { get; }
    public bool Multiline => Editor.Multiline;

    public string Text
    {
        get => Editor.Text;
        set
        {
            if (Editor.Text == value) return;
            var was = ReadOnly;
            Editor.ReadOnly = false;
            Editor.SetText(value);
            Editor.ReadOnly = was;
        }
    }

    public string Placeholder { get; set; } = string.Empty;
    public float SizeDp { get; set; } = 14f;
    public LabelFont Font { get; set; } = LabelFont.Sans;
    public float LineSpacing { get; set; } = 1.4f;
    public float PaddingDp { get; set; } = 8f;
    public bool Wrap { get; set; } = true;
    /// <summary>Draws the field's background and border. A note on a page is not framed.</summary>
    public bool Framed { get; set; } = true;
    public Rgba? TextColor { get; set; }
    public Rgba? Background { get; set; }
    public bool ReadOnly { get => Editor.ReadOnly; set => Editor.ReadOnly = value; }

    /// <summary>Looked at first for every key: a panel's own shortcut (Ctrl+PageDown for the next page) that must win over the editor's use of the same key. True when it used the key.</summary>
    public Func<KeyEvent, bool>? KeyFilter { get; set; }

    /// <summary>Shows the text from its start with the caret there (another letter has been put into a read-only box, say).</summary>
    public void ShowFromStart()
    {
        Editor.SetCaret(0);
        _scroll.Set(0);
        _scrollX = 0;
        Invalidate();
    }

    /// <summary>The keyboard moved away from the box (a field whose text is checked only when the person is done with it uses this).</summary>
    public event Action? Blurred;

    public event Action? TextChanged;
    /// <summary>Enter was pressed in a one-line field.</summary>
    public event Action? Submitted;

    public override string Role => Multiline ? "multi-line text" : "text field";
    public override string ValueText => Editor.Text.Length == 0 ? "empty" : Editor.Text.Length <= 80 ? Editor.Text : Editor.Text[..80];
    public override bool Focusable => true;
    protected override bool Hittable => true;
    public override CursorKind Cursor => CursorKind.Text;

    public override RectI? CaretRect
    {
        get
        {
            if (_layout is null) return null;
            var (x, y) = CaretPosition();
            var offsetY = Multiline ? _scroll.Offset : -(_inner.Height - _lineHeight) / 2f;
            return new RectI((int)MathF.Round(_inner.X + x - _scrollX), (int)MathF.Round(_inner.Y + y - offsetY), 2, (int)MathF.Ceiling(_lineHeight));
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- layout

    private string DisplayText => Editor.IsComposing ? Editor.Text.Insert(Editor.Caret, Editor.Composition) : Editor.Text;
    private int DisplayCaret => Editor.IsComposing ? Editor.Caret + Editor.CompositionCaret : Editor.Caret;

    private void Measure(UiContext ui)
    {
        var pad = ui.Px(PaddingDp);
        _inner = Framed ? Lay.Inset(Bounds, pad, pad * 0.75f) : Bounds;
        var font = ui.Theme.FontFor(Font);
        _lineHeight = ui.LineHeight(font, SizeDp, LineSpacing);
        _measure = s => ui.TextWidth(font, SizeDp, s.Contains('\t') ? s.Replace("\t", "    ") : s);
        var wrap = Multiline && Wrap;
        var width = wrap ? Math.Max(10f, _inner.Width - (Multiline ? ui.Px(10f) : 0f)) : 0f;
        var text = DisplayText;
        var px = ui.FontPx(SizeDp);
        if (_layout is null || _layoutText != text || MathF.Abs(_layoutWidth - width) > 0.5f || MathF.Abs(_layoutFontPx - px) > 0.01f)
        {
            _layout = new TextLayout(text, _measure, width, wrap);
            _layoutText = text;
            _layoutWidth = width;
            _layoutFontPx = px;
        }
        _scroll.View = Multiline ? _inner.Height : 0f;
        _scroll.Content = _layout.Lines.Count * _lineHeight;
        _scroll.WheelStep = _lineHeight * 3f;
        _scroll.Set(_scroll.Offset);
    }

    private (float X, float Y) CaretPosition()
    {
        var layout = _layout!;
        var i = DisplayCaret;
        return (layout.XOf(i), layout.LineOf(i) * _lineHeight);
    }

    private void KeepCaretVisible()
    {
        if (_layout is null) return;
        var (x, y) = CaretPosition();
        if (Multiline) _scroll.Reveal(y, y + _lineHeight);
        if (!Wrap || !Multiline)
        {
            var margin = Math.Min(30f, _inner.Width / 4f);
            if (x - _scrollX < margin) _scrollX = Math.Max(0f, x - margin);
            else if (x - _scrollX > _inner.Width - margin) _scrollX = x - _inner.Width + margin;
        }
        else _scrollX = 0f;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- drawing

    /// <summary>True when the caret's blink changed since it was last drawn (the panel's timer asks, and redraws if so).</summary>
    public bool BlinkChanged(double nowMs)
    {
        if (!Focused || ReadOnly) return false;
        if (double.IsNaN(_blinkOrigin)) _blinkOrigin = nowMs;
        var phase = (long)((nowMs - _blinkOrigin) / 530.0);
        if (phase == _blinkPhase) return false;
        _blinkPhase = phase;
        return true;
    }

    private bool CaretOn(UiContext ui)
    {
        if (double.IsNaN(_blinkOrigin)) _blinkOrigin = ui.NowMs;
        var phase = (long)((ui.NowMs - _blinkOrigin) / 530.0);
        _blinkPhase = phase;
        return (phase & 1) == 0 || ui.ReducedMotion;
    }

    protected override void PaintSelf(Canvas canvas, UiContext ui)
    {
        var t = ui.Theme;
        var op = Opacity;
        Measure(ui);
        var layout = _layout!;
        if (Focused && !Editor.IsComposing) KeepCaretVisible();

        if (Background is { } bg) ui.FillRound(canvas, Bounds, Framed ? 6f : 0f, bg, op);
        else if (Framed) ui.FillRound(canvas, Bounds, 6f, t.Field, op);
        if (Framed) ui.StrokeRound(canvas, Bounds, 6f, Focused ? 2f : 1f, Focused ? t.Focus : t.FieldRule, op);

        var clip = _inner.Inflate(Framed ? ui.Px(2f) : 0f).Outer().Intersect(canvas.Clip);
        canvas.PushClip(clip);
        try
        {
            var font = t.FontFor(Font);
            var color = TextColor ?? t.Ink;
            var offsetY = Multiline ? _scroll.Offset : (_inner.Height - _lineHeight) / 2f * -1f;
            var first = Multiline ? Math.Max(0, (int)(_scroll.Offset / _lineHeight)) : 0;
            var last = Multiline ? Math.Min(layout.Lines.Count - 1, (int)((_scroll.Offset + _inner.Height) / _lineHeight)) : layout.Lines.Count - 1;
            var text = layout is not null ? _layoutText : string.Empty;

            if (text.Length == 0 && !Editor.IsComposing && Placeholder.Length > 0)
                ui.DrawText(canvas, Placeholder, font, SizeDp, new RectF(_inner.X, _inner.Y + (Multiline ? 0f : (_inner.Height - _lineHeight) / 2f), _inner.Width, _lineHeight), t.InkSoft, TextAlign.Left, VAlign.Middle, true, op);

            // the selection, behind the text
            if (Editor.HasSelection && !Editor.IsComposing)
            {
                var (s, e) = Editor.Selection;
                for (var li = first; li <= last; li++)
                {
                    var line = layout!.Lines[li];
                    if (e <= line.Start && !(s == e) || s > line.End) continue;
                    var from = Math.Max(s, line.Start);
                    var to = Math.Min(e, line.End);
                    if (to < from) continue;
                    var x0 = layout.XOf(from == line.End && from > line.Start ? line.End : from);
                    var x1 = to == line.End ? (line.End > line.Start ? LineEndX(layout, li) : 0f) : layout.XOf(to);
                    if (e > line.End && line.EndsWithNewline) x1 += ui.FontPx(SizeDp) * 0.35f;      // the new-line is selected too
                    if (x1 <= x0 && !(e > line.End)) continue;
                    var y = _inner.Y + li * _lineHeight - offsetY;
                    canvas.FillRect(new RectF(_inner.X + x0 - _scrollX, y, Math.Max(1f, x1 - x0), _lineHeight), ui.Brush(t.Selection));
                }
            }

            for (var li = first; li <= last && li < layout!.Lines.Count; li++)
            {
                var line = layout.Lines[li];
                if (line.End <= line.Start) continue;
                var piece = text.Substring(line.Start, line.End - line.Start).TrimEnd(' ');
                if (piece.Length == 0) continue;
                if (piece.Contains('\t')) piece = piece.Replace("\t", "    ");
                var y = _inner.Y + li * _lineHeight - offsetY;
                ui.DrawText(canvas, piece, font, SizeDp, new RectF(_inner.X - _scrollX, y, Math.Max(_inner.Width + _scrollX, layout.Lines[li].Width + 4f), _lineHeight), color, TextAlign.Left, VAlign.Middle, ellipsis: false, op);
            }

            // text being composed by an input method is underlined
            if (Editor.IsComposing)
            {
                var from = Editor.Caret;
                var to = Editor.Caret + Editor.Composition.Length;
                for (var li = first; li <= last; li++)
                {
                    var line = layout!.Lines[li];
                    var a = Math.Max(from, line.Start);
                    var b = Math.Min(to, line.End);
                    if (b <= a) continue;
                    var y = _inner.Y + (li + 1) * _lineHeight - offsetY - ui.Px(2f);
                    canvas.FillRect(new RectF(_inner.X + layout.XOf(a) - _scrollX, y, Math.Max(1f, layout.XOf(b) - layout.XOf(a)), Math.Max(1f, ui.Px(1.5f))), ui.Brush(color), op);
                }
            }

            if (Focused && !ReadOnly && CaretOn(ui))
            {
                var (cx, cy) = CaretPosition();
                canvas.FillRect(new RectF(_inner.X + cx - _scrollX, _inner.Y + cy - offsetY, Math.Max(1.5f, ui.Px(1.5f)), _lineHeight), ui.Brush(color));
            }
        }
        finally { canvas.PopClip(); }

        if (Multiline) _scroll.Paint(canvas, ui, Bounds, Hovered);
    }

    private float LineEndX(TextLayout layout, int line) => layout.Lines[line].Width;

    // ------------------------------------------------------------------------------------------------------------------------------- pointer

    private int IndexAt(float x, float y)
    {
        var layout = _layout!;
        var line = Multiline ? (int)Math.Floor((y - _inner.Y + _scroll.Offset) / _lineHeight) : 0;
        line = Math.Clamp(line, 0, layout.Lines.Count - 1);
        var index = layout.IndexAt(line, x - _inner.X + _scrollX);
        if (Editor.IsComposing)
        {
            var len = Editor.Composition.Length;
            index = index >= Editor.Caret + len ? index - len : Math.Min(index, Editor.Caret);
        }
        return index;
    }

    public override bool OnPointer(PointerEvent e, UiContext ui)
    {
        if (_layout is null) Measure(ui);
        if (Multiline && _scroll.Pointer(e, Bounds, ui)) { Invalidate(); return true; }
        if (e.Kind == PointerKind.Wheel) return false;
        if (e.Button != PointerButton.Left && e.Kind != PointerKind.Move) return false;

        switch (e.Kind)
        {
            case PointerKind.Down:
            case PointerKind.DoubleClick:
            {
                var now = ui.NowMs;
                var near = MathF.Abs(e.X - _lastClickX) < ui.Px(5f) && MathF.Abs(e.Y - _lastClickY) < ui.Px(5f);
                _clickCount = near && now - _lastClickMs <= ClickInterval ? _clickCount + 1 : 1;
                if (e.Kind == PointerKind.DoubleClick && _clickCount < 2) _clickCount = 2;
                _lastClickMs = now;
                _lastClickX = e.X;
                _lastClickY = e.Y;
                var index = IndexAt(e.X, e.Y);
                if (_clickCount >= 3) Editor.SelectParagraphAt(index);
                else if (_clickCount == 2) Editor.SelectWordAt(index);
                else Editor.SetCaret(index, extend: (e.Modifiers & KeyModifiers.Shift) != 0);
                _selecting = _clickCount == 1;
                KeepCaretVisible();
                return true;
            }
            case PointerKind.Move when _selecting:
                Editor.SetCaret(IndexAt(e.X, e.Y), extend: true);
                KeepCaretVisible();
                return true;
            case PointerKind.Up:
                _selecting = false;
                return true;
            case PointerKind.Move:
                return true;
        }
        return false;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- keyboard

    public override bool OnKey(KeyEvent e, UiContext ui)
    {
        if (KeyFilter is { } filter && filter(e)) return true;
        if (!e.Down) return false;
        var ctrl = Keys.Ctrl(e);
        var shift = Keys.Shifted(e);
        if (Keys.Alt(e)) return false;
        if (_layout is null) Measure(ui);

        if (ctrl)
        {
            switch (e.VirtualKey)
            {
                case Keys.A: Editor.SelectAll(); return true;
                case Keys.C: Editor.Copy(ui.Clipboard); return true;
                case Keys.X: Editor.Cut(ui.Clipboard); KeepCaretVisible(); return true;
                case Keys.V: Editor.Paste(ui.Clipboard); KeepCaretVisible(); return true;
                case Keys.Z: if (shift) Editor.Redo(); else Editor.Undo(); KeepCaretVisible(); return true;
                case Keys.Y: Editor.Redo(); KeepCaretVisible(); return true;
            }
        }

        switch (e.VirtualKey)
        {
            case Keys.Left: Editor.Move(ctrl ? Motion.WordLeft : Motion.Left, shift); break;
            case Keys.Right: Editor.Move(ctrl ? Motion.WordRight : Motion.Right, shift); break;
            case Keys.Up when Multiline: Editor.Move(Motion.Up, shift, _layout); break;
            case Keys.Down when Multiline: Editor.Move(Motion.Down, shift, _layout); break;
            case Keys.Home: Editor.Move(ctrl ? Motion.DocumentStart : Motion.LineStart, shift, _layout); break;
            case Keys.End: Editor.Move(ctrl ? Motion.DocumentEnd : Motion.LineEnd, shift, _layout); break;
            case Keys.PageUp when Multiline: Editor.Move(Motion.PageUp, shift, _layout, PageLines()); break;
            case Keys.PageDown when Multiline: Editor.Move(Motion.PageDown, shift, _layout, PageLines()); break;
            case Keys.Backspace: Editor.Backspace(ctrl); break;
            case Keys.Delete: if (shift) Editor.Cut(ui.Clipboard); else Editor.Delete(ctrl); break;
            case Keys.Insert when shift: Editor.Paste(ui.Clipboard); break;
            case Keys.Insert when ctrl: Editor.Copy(ui.Clipboard); break;
            case Keys.Enter:
                if (Multiline) Editor.Insert("\n", "newline");
                else { Submitted?.Invoke(); return Submitted is not null; }
                break;
            default:
                return false;
        }
        KeepCaretVisible();
        return true;
    }

    private int PageLines() => Math.Max(1, (int)(_inner.Height / Math.Max(1f, _lineHeight)) - 1);

    public override bool OnText(string text, UiContext ui)
    {
        if (ReadOnly) return false;
        Editor.Insert(text);
        if (_layout is null) Measure(ui);
        KeepCaretVisible();
        return true;
    }

    public override bool OnComposition(CompositionEvent e, UiContext ui)
    {
        if (ReadOnly) return false;
        if (e.Committed is { Length: > 0 } done) Editor.CommitComposition(done);
        if (e.Ended || e.Composing.Length == 0) { if (e.Committed is null) Editor.CancelComposition(); }
        else Editor.SetComposition(e.Composing, e.Caret);
        Invalidate();
        return true;
    }

    public override void OnFocusChanged(bool focused)
    {
        _blinkOrigin = double.NaN;
        if (!focused) Editor.CancelComposition();
        Invalidate();
        if (!focused) Blurred?.Invoke();
    }
}
