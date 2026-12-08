using System.Globalization;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.Windows;
using WalnutDesk.Rendering.Drawing;
using WalnutDesk.Rendering.Text;

namespace WalnutDesk.Components.Ui;

/// <summary>What a day has in it, for the little marks under its number in the month grid.</summary>
public readonly record struct DayMarks(int Events, int Todos, bool Note)
{
    public bool Any => Events > 0 || Todos > 0 || Note;
}

/// <summary>
/// A month as a grid of weeks: the weekday names across the top and six rows of days, the days of the neighbouring months shown faintly at the ends. It does not own the
/// date. The panel gives it the month to show and the day that is chosen, and the grid says what the person did (chose a day, opened it, turned the wheel); the panel decides
/// what that means. The marks under a day's number are shaped differently (a dot for events, a ring for things to do, a bar for a note) so that they do not depend on colour.
/// </summary>
public sealed class MonthGrid : Widget
{
    public const int Weeks = 6;
    public const int Cells = Weeks * 7;

    private DateOnly _month = new(2000, 1, 1);
    private DateOnly _selected = new(2000, 1, 1);
    private int _hover = -1;

    /// <summary>The first day of the month shown.</summary>
    public DateOnly Month
    {
        get => _month;
        set
        {
            value = new DateOnly(value.Year, value.Month, 1);
            if (value == _month) return;
            _month = value;
            Invalidate();
        }
    }

    public DateOnly Selected
    {
        get => _selected;
        set
        {
            if (value == _selected) return;
            _selected = value;
            Invalidate();
        }
    }

    public DateOnly Today { get; set; } = new(2000, 1, 1);
    public DayOfWeek FirstDay { get; set; } = DayOfWeek.Monday;
    public CultureInfo Culture { get; set; } = CultureInfo.CurrentCulture;
    public Func<DateOnly, DayMarks>? Marks { get; set; }
    /// <summary>The chosen day in words for a screen reader.</summary>
    public Func<DateOnly, string>? DescribeDay { get; set; }

    /// <summary>The person chose a day with the pointer or the arrow keys.</summary>
    public event Action<DateOnly>? DayChosen;
    /// <summary>The person opened the chosen day (Enter, or a double click).</summary>
    public event Action<DateOnly>? Activated;
    /// <summary>The wheel was turned: how many months to move (-1 is back).</summary>
    public event Action<int>? Browsed;

    public override string Role => "grid";
    public override string ValueText => DescribeDay?.Invoke(_selected) ?? _selected.ToString("D", Culture);
    public override bool Focusable => true;
    protected override bool Hittable => true;

    /// <summary>The day in the top left cell: the first of the month, moved back to the start of its week.</summary>
    public DateOnly FirstShown => _month.AddDays(-(((int)_month.DayOfWeek - (int)FirstDay + 7) % 7));

    public DateOnly DayAt(int cell) => FirstShown.AddDays(cell);

    /// <summary>Where a cell is on the panel, in pixels.</summary>
    public RectF CellRect(int cell, UiContext ui)
    {
        var head = HeaderHeight(ui);
        var w = Bounds.Width / 7f;
        var h = Math.Max(1f, (Bounds.Height - head) / Weeks);
        return new RectF(Bounds.X + cell % 7 * w, Bounds.Y + head + cell / 7 * h, w, h);
    }

    private float HeaderHeight(UiContext ui) => Math.Min(Bounds.Height * 0.25f, ui.LineHeight(ui.Theme.SansBold, 12f, 1.3f) + ui.Px(8f));

    private int CellAt(float x, float y, UiContext ui)
    {
        var head = HeaderHeight(ui);
        if (!Bounds.Contains(x, y) || y < Bounds.Y + head) return -1;
        var w = Bounds.Width / 7f;
        var h = Math.Max(1f, (Bounds.Height - head) / Weeks);
        var c = (int)Math.Floor((x - Bounds.X) / w);
        var r = (int)Math.Floor((y - Bounds.Y - head) / h);
        return c is < 0 or > 6 || r is < 0 or >= Weeks ? -1 : r * 7 + c;
    }

    /// <summary>The cell that holds the chosen day, or -1 when the month shown does not include it.</summary>
    public int SelectedCell
    {
        get
        {
            var n = _selected.DayNumber - FirstShown.DayNumber;
            return n is >= 0 and < Cells ? n : -1;
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- input

    public override bool OnPointer(PointerEvent e, UiContext ui)
    {
        switch (e.Kind)
        {
            case PointerKind.Move:
            {
                var cell = CellAt(e.X, e.Y, ui);
                if (cell != _hover) { _hover = cell; Invalidate(); }
                return true;
            }
            case PointerKind.Down when e.Button == PointerButton.Left:
            {
                var cell = CellAt(e.X, e.Y, ui);
                if (cell >= 0) DayChosen?.Invoke(DayAt(cell));
                return true;
            }
            case PointerKind.DoubleClick when e.Button == PointerButton.Left:
            {
                var cell = CellAt(e.X, e.Y, ui);
                if (cell >= 0)
                {
                    var day = DayAt(cell);
                    DayChosen?.Invoke(day);
                    Activated?.Invoke(day);
                }
                return true;
            }
            case PointerKind.Up:
                return true;
            case PointerKind.Wheel when e.WheelDelta != 0:
                Browsed?.Invoke(e.WheelDelta > 0 ? -1 : 1);
                return true;
        }
        return false;
    }

    public override void OnHoverChanged(bool hovered)
    {
        if (!hovered && _hover != -1) { _hover = -1; Invalidate(); }
    }

    private void MoveTo(Func<DateOnly, DateOnly> move)
    {
        DateOnly target;
        try { target = move(_selected); }
        catch (ArgumentOutOfRangeException) { return; }                      // the ends of the calendar: stay where we are
        if (target.Year is < 2 or > 9990 || target == _selected) return;         // keeps the six weeks shown clear of the ends of the calendar
        DayChosen?.Invoke(target);
    }

    public override bool OnKey(KeyEvent e, UiContext ui)
    {
        if (!e.Down) return false;
        var ctrl = Keys.Ctrl(e);
        if (Keys.Alt(e)) return false;
        switch (e.VirtualKey)
        {
            case Keys.Left: MoveTo(d => d.AddDays(-1)); return true;
            case Keys.Right: MoveTo(d => d.AddDays(1)); return true;
            case Keys.Up: MoveTo(d => d.AddDays(-7)); return true;
            case Keys.Down: MoveTo(d => d.AddDays(7)); return true;
            case Keys.PageUp: MoveTo(d => ctrl ? d.AddYears(-1) : d.AddMonths(-1)); return true;
            case Keys.PageDown: MoveTo(d => ctrl ? d.AddYears(1) : d.AddMonths(1)); return true;
            case Keys.Home: MoveTo(d => new DateOnly(d.Year, d.Month, 1)); return true;
            case Keys.End: MoveTo(d => new DateOnly(d.Year, d.Month, DateTime.DaysInMonth(d.Year, d.Month))); return true;
            case Keys.Enter or Keys.Space: Activated?.Invoke(_selected); return true;
            case 0x54 when !ctrl: DayChosen?.Invoke(Today); return true;            // T: back to today
        }
        return false;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- painting

    protected override void PaintSelf(Canvas canvas, UiContext ui)
    {
        if (Bounds.Width < 20f || Bounds.Height < 20f) return;
        var t = ui.Theme;
        var head = HeaderHeight(ui);
        var cellW = Bounds.Width / 7f;
        var cellH = Math.Max(1f, (Bounds.Height - head) / Weeks);
        var info = Culture.DateTimeFormat;

        // the weekday names, and a rule under them
        var long_ = cellW >= ui.Px(46f);
        for (var c = 0; c < 7; c++)
        {
            var dow = (DayOfWeek)(((int)FirstDay + c) % 7);
            var name = long_ ? info.GetAbbreviatedDayName(dow) : info.GetShortestDayName(dow);
            ui.DrawText(canvas, name, t.SansBold, 12f, new RectF(Bounds.X + c * cellW, Bounds.Y, cellW, head), t.InkSoft, TextAlign.Center, VAlign.Middle, true);
        }
        canvas.FillRect(new RectF(Bounds.X + ui.Px(4f), Bounds.Y + head - 1f, Bounds.Width - ui.Px(8f), Math.Max(1f, ui.Px(1f))), ui.Brush(t.Rule));

        var numberPx = Math.Min(ui.FontPx(15f), Math.Min(cellW, cellH) * 0.42f);
        var numberDp = numberPx / (ui.Scale * t.TextScale);
        var marksRoom = cellH >= ui.Px(34f);
        var first = FirstShown;

        for (var i = 0; i < Cells; i++)
        {
            var day = first.AddDays(i);
            var cell = CellRect(i, ui);
            var inner = Lay.Inset(cell, Math.Max(1f, ui.Px(2f)));
            var inMonth = day.Month == _month.Month && day.Year == _month.Year;
            var chosen = day == _selected;
            var today = day == Today;

            if (chosen)
            {
                if (t.HighContrast)
                {
                    ui.FillRound(canvas, inner, 6f, t.PaperShade);
                    ui.StrokeRound(canvas, inner, 6f, 3f, t.Accent);
                }
                else
                {
                    ui.FillRound(canvas, inner, 6f, t.Accent, 0.16f);
                    ui.StrokeRound(canvas, inner, 6f, 1.5f, t.Accent);
                }
            }
            else if (i == _hover && Enabled) ui.FillRound(canvas, inner, 6f, t.PaperShade);

            var cx = cell.X + cell.Width / 2f;
            var cy = cell.Y + cell.Height * (marksRoom ? 0.40f : 0.50f);
            var ink = inMonth ? t.Ink : t.HighContrast ? t.InkSoft : t.InkFaint;
            if (today)
            {
                var r = numberPx * 0.95f;
                canvas.StrokeCircle(cx, cy, r, Math.Max(2f, ui.Px(t.HighContrast ? 3f : 2f)), ui.Brush(t.HighContrast ? t.Ink : t.Accent));
            }
            ui.DrawText(canvas, day.Day.ToString(CultureInfo.InvariantCulture), today || chosen ? t.SansBold : t.Sans, numberDp,
                new RectF(cell.X, cy - numberPx, cell.Width, numberPx * 2f), ink, TextAlign.Center, VAlign.Middle, false);

            if (marksRoom && Marks?.Invoke(day) is { Any: true } marks) PaintMarks(canvas, ui, marks, cx, cell.Bottom - cell.Height * 0.20f, cellW, inMonth);
        }

        if (Focused && Root is { } root && root.FocusRingsVisible)
        {
            var cell = SelectedCell;
            if (cell >= 0) ui.FocusRing(canvas, CellRect(cell, ui), 6f);
            else ui.StrokeRound(canvas, Bounds, 6f, 2f, t.Focus);
        }
    }

    private static void PaintMarks(Canvas canvas, UiContext ui, DayMarks marks, float cx, float y, float cellW, bool inMonth)
    {
        var t = ui.Theme;
        var colour = t.HighContrast ? t.Ink : t.Accent;
        var opacity = inMonth ? 1f : 0.55f;
        var count = (marks.Events > 0 ? 1 : 0) + (marks.Todos > 0 ? 1 : 0) + (marks.Note ? 1 : 0);
        var step = Math.Max(ui.Px(7f), Math.Min(ui.Px(11f), cellW * 0.2f));
        var x = cx - step * (count - 1) / 2f;
        var r = Math.Max(1.8f, ui.Px(2.6f));
        if (marks.Events > 0)
        {
            canvas.FillCircle(x, y, r, ui.Brush(colour), opacity);
            x += step;
        }
        if (marks.Todos > 0)
        {
            canvas.StrokeCircle(x, y, r, Math.Max(1f, ui.Px(1.2f)), ui.Brush(colour), opacity);
            x += step;
        }
        if (marks.Note) canvas.FillRoundRect(new RectF(x - r * 1.3f, y - r * 0.45f, r * 2.6f, Math.Max(1.5f, r * 0.9f)), r * 0.4f, ui.Brush(t.HighContrast ? t.Ink : t.Brass), opacity);
    }
}
