using WalnutDesk.Core.Apps;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.Windows;
using WalnutDesk.Rendering.Drawing;

namespace WalnutDesk.Components.Ui;

/// <summary>A scrolling list of rows of equal height. The panel says how many rows there are and how to draw one; the list takes care of the selection, the keys and the wheel.</summary>
public sealed class ListBox : Widget
{
    public delegate void RowPainter(Canvas canvas, UiContext ui, int index, RectF row, bool selected, bool hovered);

    private readonly Scroller _scroll = new();
    private int _count;
    private int _hover = -1;

    public RowPainter? PaintRow { get; set; }
    public Func<int, string>? NameOf { get; set; }
    public float RowHeightDp { get; set; } = 40f;
    public bool ShowSelection { get; set; } = true;
    public int SelectedIndex { get; private set; } = -1;

    public event Action<int>? SelectionChanged;
    public event Action<int>? Activated;
    /// <summary>A row was pressed with the pointer (whether or not it was already the selected one), as opposed to being moved to with the keys.</summary>
    public event Action<int>? RowClicked;
    /// <summary>A key the list does not use itself (Delete, F2) with the selected row, for the panel to act on.</summary>
    public Func<KeyEvent, int, bool>? ExtraKey { get; set; }

    public int Count
    {
        get => _count;
        set
        {
            _count = Math.Max(0, value);
            if (SelectedIndex >= _count) SelectedIndex = _count - 1;
            Invalidate();
        }
    }

    public override string Role => "list";
    public override string ValueText => SelectedIndex >= 0 && NameOf is not null ? NameOf(SelectedIndex) : _count == 0 ? "empty" : $"{_count} items";
    public override bool Focusable => true;
    protected override bool Hittable => true;
    public override CursorKind Cursor => CursorKind.Arrow;

    public void Select(int index, bool notify = true)
    {
        index = _count == 0 ? -1 : Math.Clamp(index, 0, _count - 1);
        if (index == SelectedIndex) return;
        SelectedIndex = index;
        if (index >= 0) RevealRow(index);
        Invalidate();
        if (notify) SelectionChanged?.Invoke(index);
    }

    /// <summary>Leaves no row chosen (Select cannot: it always picks a row when there are any).</summary>
    public void ClearSelection(bool notify = true)
    {
        if (SelectedIndex < 0) return;
        SelectedIndex = -1;
        Invalidate();
        if (notify) SelectionChanged?.Invoke(-1);
    }

    /// <summary>Selects a row and scrolls so that it is the first one shown (what the thumb tabs of an index do).</summary>
    public void JumpTo(int index, bool notify = true)
    {
        if (_count == 0) return;
        index = Math.Clamp(index, 0, _count - 1);
        if (Root is { } r)
        {
            Measure(r.Ui);
            _scroll.Set(index * RowPx(r.Ui));
        }
        var changed = index != SelectedIndex;
        SelectedIndex = index;
        Invalidate();
        if (changed && notify) SelectionChanged?.Invoke(index);
    }

    private float RowPx(UiContext ui) => ui.Px(RowHeightDp) * Math.Max(1f, ui.Theme.TextScale * 0.9f);

    private void Measure(UiContext ui)
    {
        _scroll.View = Bounds.Height;
        _scroll.Content = _count * RowPx(ui);
        _scroll.WheelStep = RowPx(ui) * 2f;
        _scroll.Set(_scroll.Offset);
    }

    private void RevealRow(int i)
    {
        if (Root is null) return;
        var h = RowPx(Root.Ui);
        Measure(Root.Ui);
        _scroll.Reveal(i * h, (i + 1) * h);
    }

    private int RowAt(float y, UiContext ui)
    {
        var i = (int)Math.Floor((y - Bounds.Y + _scroll.Offset) / RowPx(ui));
        return i >= 0 && i < _count ? i : -1;
    }

    protected override void PaintSelf(Canvas canvas, UiContext ui)
    {
        Measure(ui);
        var t = ui.Theme;
        var h = RowPx(ui);
        var first = Math.Max(0, (int)(_scroll.Offset / h));
        var last = Math.Min(_count - 1, (int)((_scroll.Offset + Bounds.Height) / h));
        var width = Bounds.Width - (_scroll.Needed ? ui.Px(10f) : 0f);
        canvas.PushClip(Bounds.Outer().Intersect(canvas.Clip));
        try
        {
            for (var i = first; i <= last; i++)
            {
                var row = new RectF(Bounds.X, Bounds.Y + i * h - _scroll.Offset, width, h);
                var selected = ShowSelection && i == SelectedIndex;
                var hovered = i == _hover && Enabled;
                if (selected)
                {
                    var chosen = Lay.Inset(row, ui.Px(2f), ui.Px(1f));
                    if (t.HighContrast)
                    {
                        // a solid light fill would swallow the row's own text (which is drawn in the ink colour): mark the row with a heavy outline instead
                        ui.FillRound(canvas, chosen, 6f, t.PaperShade);
                        ui.StrokeRound(canvas, chosen, 6f, 3f, t.Accent);
                    }
                    else
                    {
                        ui.FillRound(canvas, chosen, 6f, t.Accent, 0.16f);
                        canvas.FillRect(new RectF(row.X + ui.Px(2f), row.Y + ui.Px(6f), Math.Max(2f, ui.Px(3f)), row.Height - ui.Px(12f)), ui.Brush(t.Accent));
                    }
                }
                else if (hovered) ui.FillRound(canvas, Lay.Inset(row, ui.Px(2f), ui.Px(1f)), 6f, t.PaperShade, 1f);
                PaintRow?.Invoke(canvas, ui, i, row, selected, hovered);
            }
        }
        finally { canvas.PopClip(); }
        _scroll.Paint(canvas, ui, Bounds, Hovered);
        if (Focused && Root is { } r && r.FocusRingsVisible) ui.StrokeRound(canvas, Bounds, 6f, 2f, t.Focus);
    }

    public override bool OnPointer(PointerEvent e, UiContext ui)
    {
        Measure(ui);
        if (_scroll.Pointer(e, Bounds, ui)) { Invalidate(); return true; }
        if (e.Kind == PointerKind.Wheel) return false;
        switch (e.Kind)
        {
            case PointerKind.Move:
            {
                var row = RowAt(e.Y, ui);
                if (row != _hover) { _hover = row; Invalidate(); }
                return true;
            }
            case PointerKind.Down when e.Button == PointerButton.Left && !_scroll.InTrack(e.X, e.Y, Bounds, ui):
            {
                var row = RowAt(e.Y, ui);
                if (row >= 0) { Select(row); RowClicked?.Invoke(row); }
                return true;
            }
            case PointerKind.DoubleClick when e.Button == PointerButton.Left && !_scroll.InTrack(e.X, e.Y, Bounds, ui):
            {
                var row = RowAt(e.Y, ui);
                if (row >= 0) { Select(row); Activated?.Invoke(row); }
                return true;
            }
            case PointerKind.Up:
                return true;
        }
        return false;
    }

    public override void OnHoverChanged(bool hovered)
    {
        if (!hovered && _hover != -1) { _hover = -1; Invalidate(); }
    }

    public override bool OnKey(KeyEvent e, UiContext ui)
    {
        if (!e.Down || _count == 0) return false;
        var page = Math.Max(1, (int)(Bounds.Height / RowPx(ui)) - 1);
        switch (e.VirtualKey)
        {
            case Keys.Up: Select(SelectedIndex <= 0 ? 0 : SelectedIndex - 1); return true;
            case Keys.Down: Select(SelectedIndex < 0 ? 0 : SelectedIndex + 1); return true;
            case Keys.Home: Select(0); return true;
            case Keys.End: Select(_count - 1); return true;
            case Keys.PageUp: Select(Math.Max(0, (SelectedIndex < 0 ? 0 : SelectedIndex) - page)); return true;
            case Keys.PageDown: Select((SelectedIndex < 0 ? 0 : SelectedIndex) + page); return true;
            case Keys.Enter when SelectedIndex >= 0: Activated?.Invoke(SelectedIndex); return true;
        }
        return SelectedIndex >= 0 && ExtraKey is not null && ExtraKey(e, SelectedIndex);
    }
}

/// <summary>
/// Items laid out in rows and columns (the drawer's programs, the pages of a binder). The arrow keys move through them as through the pages of a book; an item can be
/// dragged to another place when reordering is allowed.
/// </summary>
public sealed class IconGrid : Widget
{
    public delegate void CellPainter(Canvas canvas, UiContext ui, int index, RectF cell, bool selected, bool hovered);

    private readonly Scroller _scroll = new();
    private readonly ListNavigator _nav = new();
    private int _hover = -1;
    private int _dragFrom = -1;
    private int _dragTo = -1;
    private PointerEvent _dragStart;
    private bool _dragging;
    private float _px, _py;

    public CellPainter? PaintCell { get; set; }
    public Func<int, string>? NameOf { get; set; }
    public float CellWidthDp { get; set; } = 96f;
    public float CellHeightDp { get; set; } = 104f;
    public bool CanReorder { get; set; }
    /// <summary>For a grid on a dark background: the colour that marks the selected cell (instead of the theme's accent).</summary>
    public Rgba? SelectionColor { get; set; }

    public event Action<int>? SelectionChanged;
    public event Action<int>? Activated;
    /// <summary>An item was dragged to another place (from, to).</summary>
    public event Action<int, int>? Moved;
    public Func<KeyEvent, int, bool>? ExtraKey { get; set; }

    public int Count
    {
        get => _nav.Count;
        set { _nav.Count = value; Invalidate(); }
    }

    public int SelectedIndex => _nav.Selected;
    public int Columns => _nav.Columns;

    public override string Role => "grid";
    public override string ValueText => _nav.Selected >= 0 && NameOf is not null ? NameOf(_nav.Selected) : _nav.Count == 0 ? "empty" : $"{_nav.Count} items";
    public override bool Focusable => true;
    protected override bool Hittable => true;

    public void Select(int index, bool notify = true)
    {
        var before = _nav.Selected;
        _nav.Select(index);
        if (_nav.Selected == before) return;
        if (_nav.Selected >= 0) RevealCell(_nav.Selected);
        Invalidate();
        if (notify) SelectionChanged?.Invoke(_nav.Selected);
    }

    private (float W, float H, int Cols) Metrics(UiContext ui)
    {
        var w = ui.Px(CellWidthDp);
        var h = ui.Px(CellHeightDp) * Math.Max(1f, ui.Theme.TextScale * 0.9f);
        var usable = Bounds.Width - ui.Px(10f);
        var cols = Math.Max(1, (int)(usable / w));
        return (usable / cols, h, cols);
    }

    private void Measure(UiContext ui)
    {
        var (_, h, cols) = Metrics(ui);
        _nav.Columns = cols;
        _nav.PageSize = Math.Max(1, (int)(Bounds.Height / h));
        var rows = (_nav.Count + cols - 1) / cols;
        _scroll.View = Bounds.Height;
        _scroll.Content = rows * h;
        _scroll.WheelStep = h;
        _scroll.Set(_scroll.Offset);
    }

    private void RevealCell(int i)
    {
        if (Root is null) return;
        Measure(Root.Ui);
        var (_, h, cols) = Metrics(Root.Ui);
        var row = i / cols;
        _scroll.Reveal(row * h, (row + 1) * h);
    }

    private RectF CellRect(int i, UiContext ui)
    {
        var (w, h, cols) = Metrics(ui);
        return new RectF(Bounds.X + i % cols * w, Bounds.Y + i / cols * h - _scroll.Offset, w, h);
    }

    private int CellAt(float x, float y, UiContext ui)
    {
        var (w, h, cols) = Metrics(ui);
        var col = (int)Math.Floor((x - Bounds.X) / w);
        var row = (int)Math.Floor((y - Bounds.Y + _scroll.Offset) / h);
        if (col < 0 || col >= cols || row < 0) return -1;
        var i = row * cols + col;
        return i < _nav.Count ? i : -1;
    }

    protected override void PaintSelf(Canvas canvas, UiContext ui)
    {
        Measure(ui);
        var t = ui.Theme;
        var (_, h, cols) = Metrics(ui);
        var firstRow = Math.Max(0, (int)(_scroll.Offset / h));
        var lastRow = (int)((_scroll.Offset + Bounds.Height) / h);
        canvas.PushClip(Bounds.Outer().Intersect(canvas.Clip));
        try
        {
            for (var r = firstRow; r <= lastRow; r++)
                for (var c = 0; c < cols; c++)
                {
                    var i = r * cols + c;
                    if (i >= _nav.Count) break;
                    var cell = CellRect(i, ui);
                    var selected = i == _nav.Selected;
                    var hovered = i == _hover && Enabled;
                    var dropTarget = _dragging && i == _dragTo && i != _dragFrom;
                    var inner = Lay.Inset(cell, ui.Px(3f));
                    var mark = SelectionColor ?? t.Accent;
                    if (selected) ui.FillRound(canvas, inner, 8f, t.HighContrast ? t.PaperShade : mark, t.HighContrast ? 1f : SelectionColor is null ? 0.16f : 0.22f);
                    else if (hovered) ui.FillRound(canvas, inner, 8f, SelectionColor ?? t.PaperShade, SelectionColor is null ? 1f : 0.1f);
                    if (selected || dropTarget) ui.StrokeRound(canvas, inner, 8f, dropTarget ? 2f : 1.5f, dropTarget ? t.Focus : mark);
                    if (!(_dragging && i == _dragFrom)) PaintCell?.Invoke(canvas, ui, i, cell, selected, hovered);
                }
            if (_dragging && _dragFrom >= 0)
            {
                var cell = CellRect(_dragFrom, ui);
                canvas.PushClip(Bounds.Outer().Intersect(canvas.Clip));
                PaintCell?.Invoke(canvas, ui, _dragFrom, cell.Offset(_px - _dragStart.X, _py - _dragStart.Y), true, true);
                canvas.PopClip();
            }
        }
        finally { canvas.PopClip(); }
        _scroll.Paint(canvas, ui, Bounds, Hovered);
        if (Focused && Root is { } root && root.FocusRingsVisible) ui.StrokeRound(canvas, Bounds, 6f, 2f, t.Focus);
    }

    public override bool OnPointer(PointerEvent e, UiContext ui)
    {
        Measure(ui);
        if (_scroll.Pointer(e, Bounds, ui)) { Invalidate(); return true; }
        if (e.Kind == PointerKind.Wheel) return false;
        switch (e.Kind)
        {
            case PointerKind.Move:
            {
                if (_dragFrom >= 0)
                {
                    _px = e.X; _py = e.Y;
                    if (!_dragging && (MathF.Abs(e.X - _dragStart.X) > ui.Px(6f) || MathF.Abs(e.Y - _dragStart.Y) > ui.Px(6f))) _dragging = CanReorder;
                    if (_dragging) _dragTo = CellAt(e.X, e.Y, ui);
                    Invalidate();
                    return true;
                }
                var cell = CellAt(e.X, e.Y, ui);
                if (cell != _hover) { _hover = cell; Invalidate(); }
                return true;
            }
            case PointerKind.Down when e.Button == PointerButton.Left && !_scroll.InTrack(e.X, e.Y, Bounds, ui):
            {
                var cell = CellAt(e.X, e.Y, ui);
                if (cell < 0) return true;
                Select(cell);
                _dragFrom = cell;
                _dragStart = e;
                _px = e.X; _py = e.Y;
                _dragging = false;
                return true;
            }
            case PointerKind.DoubleClick when e.Button == PointerButton.Left && !_scroll.InTrack(e.X, e.Y, Bounds, ui):
            {
                var cell = CellAt(e.X, e.Y, ui);
                if (cell >= 0) { Select(cell); Activated?.Invoke(cell); }
                _dragFrom = -1;
                return true;
            }
            case PointerKind.Up:
            {
                var from = _dragFrom;
                var to = _dragTo;
                var wasDragging = _dragging;
                _dragFrom = -1; _dragTo = -1; _dragging = false;
                if (wasDragging && from >= 0 && to >= 0 && to != from) { Moved?.Invoke(from, to); Select(to, notify: false); }
                Invalidate();
                return true;
            }
        }
        return false;
    }

    public override void OnHoverChanged(bool hovered)
    {
        if (!hovered && _hover != -1) { _hover = -1; Invalidate(); }
    }

    public override bool OnKey(KeyEvent e, UiContext ui)
    {
        if (!e.Down || _nav.Count == 0) return false;
        Measure(ui);
        if (_nav.Selected >= 0 && ExtraKey is not null && ExtraKey(e, _nav.Selected)) return true;
        var before = _nav.Selected;
        switch (e.VirtualKey)
        {
            case Keys.Left: _nav.Move(-1, 0); break;
            case Keys.Right: _nav.Move(1, 0); break;
            case Keys.Up: _nav.Move(0, -1); break;
            case Keys.Down: _nav.Move(0, 1); break;
            case Keys.Home: _nav.Home(); break;
            case Keys.End: _nav.End(); break;
            case Keys.PageUp: _nav.Page(-1); break;
            case Keys.PageDown: _nav.Page(1); break;
            case Keys.Enter when _nav.Selected >= 0: Activated?.Invoke(_nav.Selected); return true;
            default: return false;
        }
        if (_nav.Selected != before)
        {
            if (_nav.Selected >= 0) RevealCell(_nav.Selected);
            Invalidate();
            SelectionChanged?.Invoke(_nav.Selected);
        }
        return true;
    }
}

/// <summary>A page taller than its window: the widgets on it are placed by a function that is given the page's origin, so scrolling is just placing them again.</summary>
public sealed class ScrollView : Widget, IScrollHost, IClipsChildren
{
    private readonly Scroller _scroll = new();
    private bool _inLayout;

    /// <summary>Places the page's widgets inside the given area (its top is the top of the page, which may be above the window) and returns the page's total height.</summary>
    public Func<RectF, float>? LayoutContent { get; set; }

    public Scroller Scroll => _scroll;

    public RectF ClipBounds => Bounds;

    protected override bool Hittable => true;

    public void Relayout(UiContext ui)
    {
        if (LayoutContent is null || _inLayout) return;
        _inLayout = true;
        try
        {
            var bar = ui.Px(12f);
            var height = LayoutContent(new RectF(Bounds.X, Bounds.Y - _scroll.Offset, Bounds.Width - bar, 0f));
            _scroll.View = Bounds.Height;
            _scroll.Content = height;
            var before = _scroll.Offset;
            _scroll.Set(before);
            if (_scroll.Offset != before) LayoutContent(new RectF(Bounds.X, Bounds.Y - _scroll.Offset, Bounds.Width - bar, 0f));
        }
        finally { _inLayout = false; }
    }

    public void ScrollTo(float offset, UiContext ui)
    {
        _scroll.Set(offset);
        Relayout(ui);
        Invalidate();
    }

    public void Reveal(RectF bounds)
    {
        if (Root is null) return;
        var origin = Bounds.Y - _scroll.Offset;
        var before = _scroll.Offset;
        // a little room round the control, but never so much that a control which would fit whole in the view is cut
        var room = Math.Min(Root.Ui.Px(8f), Math.Max(0f, (Bounds.Height - bounds.Height) / 2f));
        _scroll.Reveal(bounds.Y - origin - room, bounds.Bottom - origin + room);
        if (_scroll.Offset != before) Relayout(Root.Ui);
    }

    protected override void PaintChildren(Canvas canvas, UiContext ui)
    {
        canvas.PushClip(Bounds.Outer().Intersect(canvas.Clip));
        try { base.PaintChildren(canvas, ui); }
        finally { canvas.PopClip(); }
        _scroll.Paint(canvas, ui, Bounds, Hovered);
    }

    public override bool OnPointer(PointerEvent e, UiContext ui)
    {
        if (!_scroll.Pointer(e, Bounds, ui)) return false;
        Relayout(ui);
        Invalidate();
        return true;
    }

    /// <summary>Keys that the control with the keyboard did not use scroll the page: the arrows a line at a time, Page Up and Page Down a screenful, Home and End to the ends.</summary>
    public override bool OnKey(KeyEvent e, UiContext ui)
    {
        if (!e.Down || !_scroll.Needed || Keys.Ctrl(e) || Keys.Alt(e)) return false;
        var line = ui.Px(48f);
        var page = Math.Max(line, Bounds.Height - ui.Px(40f));
        switch (e.VirtualKey)
        {
            case Keys.Down: _scroll.By(line); break;
            case Keys.Up: _scroll.By(-line); break;
            case Keys.PageDown: _scroll.By(page); break;
            case Keys.PageUp: _scroll.By(-page); break;
            case Keys.Home: _scroll.Set(0f); break;
            case Keys.End: _scroll.Set(_scroll.Max); break;
            default: return false;
        }
        Relayout(ui);
        Invalidate();
        return true;
    }
}
