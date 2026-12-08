using System.Globalization;
using WalnutDesk.Components.Ui;
using WalnutDesk.Core.Data;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.Windows;
using WalnutDesk.Rendering.Drawing;
using WalnutDesk.Rendering.Text;
using WalnutDesk.Settings;

namespace WalnutDesk.Components.Panels;

/// <summary>
/// The desk calendar: a month of days and, for the day that is chosen, a page with its events, its things to do and a note. Everything is kept on disk by the calendar store
/// (a moment after each change) and can be written out as an iCalendar file. On a wide panel the month and the day's page sit side by side; on a narrow one they take turns.
/// The month is browsed with the arrow keys, Page Up and Page Down, the wheel or the arrows beside the month's name, and "today" is one key or one button away.
/// </summary>
public sealed class CalendarPanel : PanelBase
{
    private const int MinYear = 1900;
    private const int MaxYear = 2999;
    private static readonly int?[] StandardReminders = { null, 0, 5, 10, 15, 30, 60, 120, 1440 };

    private enum Page { Events, Todos, Note }

    // the month
    private readonly Button _previous = new(string.Empty, Glyph.ChevronLeft) { Name = "Previous month" };
    private readonly Button _next = new(string.Empty, Glyph.ChevronRight) { Name = "Next month" };
    private readonly Button _today = new("Today", Glyph.Calendar);
    private readonly Label _monthTitle = new() { Font = LabelFont.SerifBold, SizeDp = 19f, Align = TextAlign.Center };
    private readonly MonthGrid _grid = new() { Name = "Days of the month" };
    private readonly Button _openDay = new("Open day", Glyph.Page);
    private readonly Button _export = new("Export calendar", Glyph.Export) { Hint = "Saves an iCalendar file that other calendar programs can read" };
    private readonly Separator _divider = new() { Vertical = true };

    // the day
    private readonly Button _back = new(string.Empty, Glyph.ChevronLeft) { Name = "Back to the month" };
    private readonly Label _dayTitle = new() { Font = LabelFont.SerifBold, SizeDp = 20f, Wrap = true, MaxLines = 2 };
    private readonly Label _daySummary = new() { SizeDp = 13f, Tone = Tone.Soft };
    private readonly Segmented _tabs = new() { Name = "Page of the day" };

    // events: the list ...
    private readonly ListBox _events = new() { Name = "Events", RowHeightDp = 48f };
    private readonly Label _noEvents = new("Nothing is planned for this day.") { Wrap = true, SizeDp = 14f, Tone = Tone.Soft, Align = TextAlign.Center };
    private readonly Button _newEvent = new("New event", Glyph.Plus);
    private readonly Button _editEvent = new("Edit", Glyph.Page);
    private readonly Button _deleteEvent = new("Delete", Glyph.Trash);

    // ... and the form for one event
    private readonly Label _formTitle = new() { Font = LabelFont.SerifBold, SizeDp = 16f, MaxLines = 1 };
    private readonly TextBox _title = new(false, CalendarStore.TitleLength) { Name = "Event title", Placeholder = "What is happening?" };
    private readonly Label _fromLabel = new("From") { SizeDp = 13f, Tone = Tone.Soft };
    private readonly TextBox _start = new(false, 16) { Name = "Start time", Placeholder = "All day" };
    private readonly Label _toLabel = new("to") { SizeDp = 13f, Tone = Tone.Soft, Align = TextAlign.Center };
    private readonly TextBox _end = new(false, 16) { Name = "End time", Placeholder = "No end" };
    private readonly Button _reminderButton = new("No reminder", Glyph.Clock);
    private readonly TextBox _notes = new(true, CalendarStore.NotesLength) { Name = "Event notes", Placeholder = "Notes (optional)" };
    private readonly Button _save = new("Add event", Glyph.Check, ButtonStyle.Primary);
    private readonly Button _cancel = new("Cancel", Glyph.Close);

    // things to do
    private readonly ListBox _todos = new() { Name = "To-dos", RowHeightDp = 40f };
    private readonly Label _noTodos = new("Nothing to do. Add something below.") { Wrap = true, SizeDp = 14f, Tone = Tone.Soft, Align = TextAlign.Center };
    private readonly TextBox _todoText = new(false, CalendarStore.TitleLength) { Name = "To-do text", Placeholder = "Something to do" };
    private readonly Button _todoAdd = new("Add", Glyph.Plus, ButtonStyle.Primary);
    private readonly Button _todoCancel = new("Cancel", Glyph.Close);
    private readonly Button _todoDone = new("Mark done", Glyph.Check);
    private readonly Button _todoRename = new("Rename", Glyph.Page);
    private readonly Button _todoDelete = new("Delete", Glyph.Trash);
    private readonly Toggle _anyDay = new("Any day") { Hint = "Not tied to a date: it shows on every day until it is done" };

    // the note
    private readonly TextBox _note = new(true, CalendarStore.DayNoteLength)
    {
        Name = "Note for the day", Placeholder = "Write anything about this day.", Font = LabelFont.Serif, SizeDp = 15f, LineSpacing = 1.5f,
    };

    private readonly Dictionary<DateOnly, DayMarks> _marks = new();
    private List<CalendarEvent> _eventRows = new();
    private List<TodoItem> _todoRows = new();
    private List<int?> _choices = new(StandardReminders);
    private DateOnly _month;
    private DateOnly _day;
    private Page _page = Page.Events;
    private bool _compact;
    private bool _showDay;
    private bool _eventForm;
    private string? _editingEvent;
    private string? _selectedEvent;
    private string? _selectedTodo;
    private string? _editingTodo;
    private int? _reminder;
    private bool _syncing;
    private bool _subscribed;
    private bool _noteDirty;
    private DateOnly _noteDay;
    private IDisposable? _noteTimer;
    private IDisposable? _beat;
    private double _dirtySinceMs = double.NaN;
    private bool _writeFailing;

    public CalendarPanel(PanelServices services) : base(services, PanelId.Calendar, "Calendar")
    {
        _tabs.Options = new[] { "Events", "To-dos", "Note" };
        _grid.Marks = d => _marks.TryGetValue(d, out var m) ? m : default;
        _grid.DescribeDay = Describe;

        foreach (var w in new Widget[]
        {
            _previous, _monthTitle, _next, _today, _grid, _openDay, _export, _divider, _back, _dayTitle, _daySummary, _tabs,
            _events, _noEvents, _newEvent, _editEvent, _deleteEvent,
            _formTitle, _title, _fromLabel, _start, _toLabel, _end, _reminderButton, _notes, _save, _cancel,
            _todos, _noTodos, _todoText, _todoAdd, _todoCancel, _todoDone, _todoRename, _todoDelete, _anyDay,
            _note,
        }) Content.Add(w);
        Content.Add(CloseButton);       // the Tab key goes through the calendar's own controls first

        _previous.Clicked += () => Browse(-1);
        _next.Clicked += () => Browse(1);
        _today.Clicked += () => GoToToday();
        _grid.DayChosen += d => ChooseDay(d);
        _grid.Browsed += Browse;
        _grid.Activated += _ => OpenDay();
        _openDay.Clicked += OpenDay;
        _back.Clicked += BackToMonth;
        _export.Clicked += Export;
        _tabs.Changed += i => ShowPage((Page)i, focus: false);

        _events.NameOf = EventName;
        _events.PaintRow = PaintEvent;
        _events.SelectionChanged += i => { _selectedEvent = i >= 0 && i < _eventRows.Count ? _eventRows[i].Id : null; UpdateButtons(); };
        _events.Activated += i => { if (i >= 0 && i < _eventRows.Count) BeginEvent(_eventRows[i]); };
        _events.ExtraKey = (e, i) =>
        {
            if (e.VirtualKey != Keys.Delete || Keys.Ctrl(e) || Keys.Alt(e) || i < 0 || i >= _eventRows.Count) return false;
            AskDeleteEvent();
            return true;
        };
        _newEvent.Clicked += () => BeginEvent(null);
        _editEvent.Clicked += () =>
        {
            if (SelectedEvent is { } e) BeginEvent(e);
        };
        _deleteEvent.Clicked += AskDeleteEvent;
        _save.Clicked += SaveEvent;
        _cancel.Clicked += () => CloseEventForm(focusList: true);
        _title.Submitted += SaveEvent;
        _start.Submitted += SaveEvent;
        _end.Submitted += SaveEvent;
        _start.TextChanged += UpdateReminderButton;
        _reminderButton.Clicked += () => CycleReminder(1);

        _todos.NameOf = TodoName;
        _todos.PaintRow = PaintTodo;
        _todos.SelectionChanged += i => { _selectedTodo = i >= 0 && i < _todoRows.Count ? _todoRows[i].Id : null; UpdateButtons(); };
        _todos.Activated += i => { if (i >= 0 && i < _todoRows.Count) BeginTodoEdit(_todoRows[i]); };
        _todos.ExtraKey = (e, i) =>
        {
            if (Keys.Ctrl(e) || Keys.Alt(e) || i < 0 || i >= _todoRows.Count) return false;
            switch (e.VirtualKey)
            {
                case Keys.Space: ToggleTodo(); return true;
                case Keys.Delete: DeleteTodo(); return true;
            }
            return false;
        };
        _todoAdd.Clicked += AddOrSaveTodo;
        _todoText.Submitted += AddOrSaveTodo;
        _todoCancel.Clicked += () => CancelTodoEdit(focusList: true);
        _todoDone.Clicked += ToggleTodo;
        _todoRename.Clicked += () =>
        {
            if (SelectedTodo is { } t) BeginTodoEdit(t);
        };
        _todoDelete.Clicked += DeleteTodo;

        _note.TextChanged += OnNoteTyped;
        _note.KeyFilter = e =>
        {
            if (!Keys.Ctrl(e) || e.VirtualKey is not (Keys.PageUp or Keys.PageDown)) return false;
            Browse(e.VirtualKey == Keys.PageUp ? -1 : 1);
            return true;
        };
    }

    private CalendarStore Calendar => Services.Calendar;
    private CultureInfo Culture => Services.Culture;
    private DateOnly Today() => DateOnly.FromDateTime(Services.Now());
    private static DateOnly FirstOf(DateOnly d) => new(d.Year, d.Month, 1);
    private CalendarEvent? SelectedEvent => _selectedEvent is null ? null : _eventRows.FirstOrDefault(e => e.Id == _selectedEvent);
    private TodoItem? SelectedTodo => _selectedTodo is null ? null : _todoRows.FirstOrDefault(t => t.Id == _selectedTodo);

    public override SizeI PreferredSize(float scale, SizeI available)
    {
        var grow = Math.Max(1f, MathF.Sqrt(Theme.TextScale));
        return FitTo(scale, available, 1000f, 640f, 560f, 460f, grow);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- life

    protected override void OnOpening()
    {
        if (!_subscribed)
        {
            _subscribed = true;
            Calendar.Changed += OnCalendarChanged;
            Services.Settings.Changed += OnSettings;
        }
        var today = Today();
        _day = today;
        _month = FirstOf(today);
        _page = Page.Events;
        _showDay = false;
        _eventForm = false;
        _editingEvent = null;
        _selectedEvent = _selectedTodo = _editingTodo = null;
        _todoText.Text = string.Empty;
        _anyDay.Set(false, notify: false);
        _tabs.Select(0, notify: false);
        LoadNote();
        RefreshAll();
        _beat?.Dispose();
        _beat = Services.Scheduler.Every(TimeSpan.FromSeconds(1), Beat);
        Root.Focus(_grid, announce: false);
        Say(string.Empty);
    }

    protected override void OnClosed()
    {
        FlushNote();
        if (_subscribed)
        {
            _subscribed = false;
            Calendar.Changed -= OnCalendarChanged;
            Services.Settings.Changed -= OnSettings;
        }
        _beat?.Dispose();
        _beat = null;
        _noteTimer?.Dispose();
        _noteTimer = null;
    }

    protected override void OnDispose() => OnClosed();

    private void OnSettings(DeskSettings before, DeskSettings after)
    {
        if (before.Time.WeekStartsOn != after.Time.WeekStartsOn || before.Time.Clock != after.Time.Clock) RefreshAll();
    }

    private void OnCalendarChanged()
    {
        if (_editingEvent is not null && Calendar.Events.All(e => e.Id != _editingEvent))
        {
            CloseEventForm(focusList: false);
            Say("The event you were editing has been removed.", Tone.Danger);
        }
        if (_editingTodo is not null && Calendar.Todos.All(t => t.Id != _editingTodo)) CancelTodoEdit(focusList: false);
        if (!_noteDirty && !_note.Focused && Calendar.NoteFor(_day) != _note.Text) LoadNote();
        RefreshAll();
    }

    /// <summary>Once a second while open: a new day begins at midnight, and a calendar that cannot be written is said to be so.</summary>
    private void Beat()
    {
        if (Today() != _grid.Today) RefreshAll();
        UpdateSaveState();
    }

    private void UpdateSaveState()
    {
        if (!Calendar.HasUnsavedChanges)
        {
            _dirtySinceMs = double.NaN;
            if (_writeFailing)
            {
                _writeFailing = false;
                Say("The calendar is saved again.");
            }
            return;
        }
        if (double.IsNaN(_dirtySinceMs)) _dirtySinceMs = Ui.NowMs;
        if (!_writeFailing && Ui.NowMs - _dirtySinceMs > Calendar.SaveDelay.TotalMilliseconds + 4000)
        {
            // it should have been written by now: the disk is refusing it. It is kept in memory and tried again, and the person is told rather than left to think it is safe
            _writeFailing = true;
            Say("The calendar could not be written to disk. It is kept and tried again.", Tone.Danger);
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- words

    private string Clock(TimeOnly t) => ClockText.Format(t, Services.Settings.Current.Time.Clock, Culture);

    private string When(CalendarEvent e) => e.Start is not { } s ? "All day" : e.End is { } en ? Clock(s) + " to " + Clock(en) : Clock(s);

    private static string ReminderText(int? minutes) => minutes switch
    {
        null => "No reminder",
        0 => "Reminder at the start",
        1440 => "Reminder 1 day before",
        60 => "Reminder 1 hour before",
        > 60 and var m when m % 60 == 0 => $"Reminder {m / 60} hours before",
        1 => "Reminder 1 minute before",
        var m => $"Reminder {m} minutes before",
    };

    private string DayName(DateOnly d) => d.ToString("dddd d MMMM yyyy", Culture);

    private static string Count(int n, string one, string many) => n == 1 ? "1 " + one : n + " " + many;

    /// <summary>What a day has in it, in words: for the grid's reader and for the line under the day's name.</summary>
    private List<string> Contents(DateOnly d)
    {
        var parts = new List<string>();
        var events = Calendar.EventsOn(d).Count;
        var todos = Calendar.TodosOn(d).Count(t => !t.Done);
        if (events > 0) parts.Add(Count(events, "event", "events"));
        if (todos > 0) parts.Add(Count(todos, "to-do", "to-dos"));
        if (Calendar.NoteFor(d).Length > 0) parts.Add("has a note");
        return parts;
    }

    private string Describe(DateOnly d)
    {
        var parts = new List<string> { DayName(d) };
        if (d == Today()) parts.Add("today");
        parts.AddRange(Contents(d));
        return string.Join(", ", parts);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- showing it

    private void RefreshAll()
    {
        var time = Services.Settings.Current.Time;
        var today = Today();
        _grid.Culture = Culture;
        _grid.FirstDay = time.WeekStartsOn == WeekStart.Sunday ? DayOfWeek.Sunday : DayOfWeek.Monday;
        _grid.Today = today;
        _grid.Month = _month;
        _grid.Selected = _day;
        BuildMarks();
        _monthTitle.Text = _month.ToString("MMMM yyyy", Culture);
        _grid.Name = "Days of " + _monthTitle.Text;
        _previous.Enabled = !(_month.Year <= MinYear && _month.Month == 1);
        _next.Enabled = !(_month.Year >= MaxYear && _month.Month == 12);

        _dayTitle.Text = DayName(_day);
        _openDay.Hint = DayName(_day);
        RefreshEvents();
        RefreshTodos();
        var parts = Contents(_day);
        var summary = parts.Count == 0 ? "Nothing planned." : string.Join(", ", parts) + ".";
        _daySummary.Text = _day == today ? "Today. " + summary : summary;
        var openTodos = _todoRows.Count(t => !t.Done);
        _tabs.Options = new[]
        {
            _eventRows.Count > 0 ? $"Events ({_eventRows.Count})" : "Events",
            openTodos > 0 ? $"To-dos ({openTodos})" : "To-dos",
            Calendar.NoteFor(_day).Length > 0 || _noteDirty && _note.Text.Trim().Length > 0 ? "Note (written)" : "Note",
        };
        UpdateEventFormTexts();
        UpdateButtons();
        if (Size.Width > 1) Layout();
        KeepTheKeyboardSomewhereUsable();
        Root.RequestPaint();
    }

    private void BuildMarks()
    {
        _marks.Clear();
        var from = _grid.FirstShown;
        var to = from.AddDays(MonthGrid.Cells - 1);
        var events = new Dictionary<DateOnly, int>();
        var todos = new Dictionary<DateOnly, int>();
        foreach (var e in Calendar.Events)
            if (e.Date >= from && e.Date <= to) events[e.Date] = events.GetValueOrDefault(e.Date) + 1;
        foreach (var t in Calendar.Todos)
            if (t.Date is { } d && !t.Done && d >= from && d <= to) todos[d] = todos.GetValueOrDefault(d) + 1;
        for (var i = 0; i < MonthGrid.Cells; i++)
        {
            var d = from.AddDays(i);
            var marks = new DayMarks(events.GetValueOrDefault(d), todos.GetValueOrDefault(d), Calendar.NoteFor(d).Length > 0);
            if (marks.Any) _marks[d] = marks;
        }
    }

    private void RefreshEvents()
    {
        _eventRows = Calendar.EventsOn(_day).ToList();
        _events.Count = _eventRows.Count;
        var index = _selectedEvent is null ? -1 : _eventRows.FindIndex(e => e.Id == _selectedEvent);
        if (index >= 0) _events.Select(index, notify: false);
        else
        {
            _events.ClearSelection(notify: false);
            _selectedEvent = null;
        }
    }

    private void RefreshTodos()
    {
        _todoRows = Calendar.TodosOn(_day).Concat(Calendar.UndatedTodos).ToList();
        _todos.Count = _todoRows.Count;
        var index = _selectedTodo is null ? -1 : _todoRows.FindIndex(t => t.Id == _selectedTodo);
        if (index >= 0) _todos.Select(index, notify: false);
        else
        {
            _todos.ClearSelection(notify: false);
            _selectedTodo = null;
        }
    }

    private void UpdateButtons()
    {
        var ev = SelectedEvent;
        _editEvent.Enabled = _deleteEvent.Enabled = ev is not null;
        var todo = SelectedTodo;
        _todoDone.Enabled = _todoRename.Enabled = _todoDelete.Enabled = todo is not null;
        _todoDone.Text = todo is { Done: true } ? "Mark not done" : "Mark done";
        _todoDone.Glyph = todo is { Done: true } ? Glyph.Minus : Glyph.Check;
        _todoAdd.Text = _editingTodo is null ? "Add" : "Save";
        _todoAdd.Glyph = _editingTodo is null ? Glyph.Plus : Glyph.Check;
        _anyDay.Enabled = _editingTodo is null;
        _export.Enabled = true;
    }

    private void UpdateEventFormTexts()
    {
        _formTitle.Text = _editingEvent is null ? "New event on " + _day.ToString("dddd d MMMM", Culture) : "Edit event";
        _save.Text = _editingEvent is null ? "Add event" : "Save changes";
        UpdateReminderButton();
    }

    private string EventName(int i)
    {
        if (i < 0 || i >= _eventRows.Count) return string.Empty;
        var e = _eventRows[i];
        return e.Title + ". " + When(e) + (e.ReminderMinutes is null ? string.Empty : ". " + ReminderText(e.ReminderMinutes));
    }

    private string TodoName(int i)
    {
        if (i < 0 || i >= _todoRows.Count) return string.Empty;
        var t = _todoRows[i];
        return (t.Done ? "Done. " : "To do. ") + t.Text + (t.Date is null ? ". Any day" : string.Empty);
    }

    private void PaintEvent(Canvas canvas, UiContext ui, int index, RectF row, bool selected, bool hovered)
    {
        if (index < 0 || index >= _eventRows.Count) return;
        var t = ui.Theme;
        var e = _eventRows[index];
        var inner = Lay.Inset(row, ui.Px(14f), ui.Px(6f));
        var half = inner.Height / 2f;
        ui.DrawText(canvas, e.Title, selected ? t.SansBold : t.Sans, 14f, new RectF(inner.X, inner.Y, inner.Width, half), t.Ink, TextAlign.Left, VAlign.Middle, true);
        var detail = When(e) + (e.ReminderMinutes is null ? string.Empty : " - " + ReminderText(e.ReminderMinutes).ToLowerInvariant());
        ui.DrawText(canvas, detail, t.Sans, 12f, new RectF(inner.X, inner.Y + half, inner.Width, half), t.InkSoft, TextAlign.Left, VAlign.Middle, true);
    }

    private void PaintTodo(Canvas canvas, UiContext ui, int index, RectF row, bool selected, bool hovered)
    {
        if (index < 0 || index >= _todoRows.Count) return;
        var t = ui.Theme;
        var item = _todoRows[index];
        var inner = Lay.Inset(row, ui.Px(12f), ui.Px(6f));
        var box = Math.Min(inner.Height, ui.Px(20f));
        var boxRect = new RectF(inner.X, inner.Y + (inner.Height - box) / 2f, box, box);
        ui.StrokeRound(canvas, boxRect, 4f, 1.5f, t.Ink);
        if (item.Done) Glyphs.Draw(canvas, Glyph.Check, Lay.Inset(boxRect, box * 0.12f), t.Ink);

        var tag = item.Date is null ? "any day" : string.Empty;
        var tagW = tag.Length == 0 ? 0f : ui.TextWidth(t.Sans, 11f, tag) + ui.Px(8f);
        var textBox = new RectF(boxRect.Right + ui.Px(10f), inner.Y, Math.Max(1f, inner.Right - boxRect.Right - ui.Px(10f) - tagW), inner.Height);
        var colour = item.Done ? t.InkSoft : t.Ink;
        ui.DrawText(canvas, item.Text, selected && !item.Done ? t.SansBold : t.Sans, 14f, textBox, colour, TextAlign.Left, VAlign.Middle, true);
        if (item.Done)
        {
            // struck through: a line across the text that is there, not across the room the box has
            var shown = Math.Min(textBox.Width, ui.TextWidth(t.Sans, 14f, item.Text));
            var y = textBox.Y + textBox.Height / 2f;
            canvas.Line(textBox.X, y, textBox.X + shown, y, Math.Max(1f, ui.Px(1.2f)), ui.Brush(colour), LineCap.Butt);
        }
        if (tag.Length > 0)
            ui.DrawText(canvas, tag, t.Sans, 11f, new RectF(inner.Right - tagW, inner.Y, tagW, inner.Height), t.InkSoft, TextAlign.Right, VAlign.Middle, true);
    }

    /// <summary>The keyboard was on something that has gone (a form that closed, a button that is out of use): it moves on rather than being left there.</summary>
    private void KeepTheKeyboardSomewhereUsable()
    {
        if (Sheet.IsOpen || Root.Focused is not { } f || f == CloseButton) return;
        if (f.Visible && f.Enabled) return;
        Root.Focus(_compact && _showDay ? _tabs : _grid.Visible ? _grid : CloseButton, announce: false);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the month

    private void Browse(int months)
    {
        var next = _month.AddMonths(months);
        if (next.Year < MinYear || next.Year > MaxYear) return;
        _month = next;
        RefreshAll();
        Announce(_monthTitle.Text);
    }

    private void GoToToday()
    {
        ChooseDay(Today());
    }

    private void ChooseDay(DateOnly day)
    {
        if (day.Year < MinYear || day.Year > MaxYear) return;
        FlushNote();
        var changed = day != _day;
        _day = day;
        _month = FirstOf(day);
        if (changed)
        {
            if (_editingEvent is not null) CloseEventForm(focusList: false);        // an edit belongs to its own day; a new event carries on to the day now shown
            if (_editingTodo is not null) CancelTodoEdit(focusList: false);
            _selectedEvent = _selectedTodo = null;
            LoadNote();
        }
        RefreshAll();
        Announce(Describe(day));
    }

    private void OpenDay()
    {
        if (_compact)
        {
            _showDay = true;
            Layout();
            Root.RequestPaint();
        }
        FocusPage();
    }

    private void BackToMonth()
    {
        FlushNote();
        _showDay = false;
        Layout();
        Root.Focus(_grid, announce: false);
        Root.RequestPaint();
    }

    private void FocusPage()
    {
        Widget target = _page switch
        {
            Page.Events => _eventForm ? _title : _events.Visible ? _events : _newEvent,
            Page.Todos => _todoText,
            _ => _note,
        };
        Root.Focus(target.Visible && target.Enabled ? target : _tabs, announce: false);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the pages of a day

    private void ShowPage(Page page, bool focus)
    {
        if (page == _page && !focus) { Layout(); return; }
        if (_page == Page.Note) FlushNote();
        _page = page;
        if (_tabs.SelectedIndex != (int)page) _tabs.Select((int)page, notify: false);
        Layout();
        Root.RequestPaint();
        if (focus) FocusPage();
    }

    // ------------------------------------------------------------------------------------------------------------------------------- events

    private void BeginEvent(CalendarEvent? existing)
    {
        if (existing is null)
        {
            if (!_eventForm || _editingEvent is not null)
            {
                _title.Text = string.Empty;
                _start.Text = string.Empty;
                _end.Text = string.Empty;
                _notes.Text = string.Empty;
                SetReminder(null);
            }
            _editingEvent = null;
        }
        else
        {
            _editingEvent = existing.Id;
            _title.Text = existing.Title;
            _start.Text = existing.Start is { } s ? Clock(s) : string.Empty;
            _end.Text = existing.End is { } e ? Clock(e) : string.Empty;
            _notes.Text = existing.Notes;
            SetReminder(existing.ReminderMinutes);
        }
        _eventForm = true;
        if (_page != Page.Events) { _page = Page.Events; _tabs.Select(0, notify: false); }
        UpdateEventFormTexts();
        Layout();
        Root.RequestPaint();
        Root.Focus(_title, announce: false);
        Say(existing is null ? "New event." : "Editing " + existing.Title + ".");
    }

    private void CloseEventForm(bool focusList)
    {
        _eventForm = false;
        _editingEvent = null;
        UpdateEventFormTexts();
        Layout();
        Root.RequestPaint();
        if (focusList) Root.Focus(_events.Visible ? _events : _newEvent, announce: false);
    }

    private void SaveEvent()
    {
        var title = _title.Text.Trim();
        if (title.Length == 0)
        {
            Say("Give the event a title.", Tone.Danger);
            Root.Focus(_title, announce: false);
            return;
        }
        TimeOnly? start = null, end = null;
        if (!string.IsNullOrWhiteSpace(_start.Text))
        {
            if (!ClockText.TryParse(_start.Text, out var s))
            {
                Say($"\"{_start.Text.Trim()}\" is not a time. Try 9:30 or 2:15 pm, or leave it empty for an all-day event.", Tone.Danger);
                Root.Focus(_start, announce: false);
                return;
            }
            start = s;
        }
        if (!string.IsNullOrWhiteSpace(_end.Text))
        {
            if (start is null)
            {
                Say("An end time needs a start time.", Tone.Danger);
                Root.Focus(_start, announce: false);
                return;
            }
            if (!ClockText.TryParse(_end.Text, out var en))
            {
                Say($"\"{_end.Text.Trim()}\" is not a time. Try 10:45 or 3 pm, or leave it empty.", Tone.Danger);
                Root.Focus(_end, announce: false);
                return;
            }
            if (en <= start)
            {
                Say("The event must end after it starts.", Tone.Danger);
                Root.Focus(_end, announce: false);
                return;
            }
            end = en;
        }
        var reminder = start is null ? null : _reminder;

        CalendarEvent? stored;
        if (_editingEvent is null)
        {
            stored = Calendar.AddEvent(_day, title, start, end, _notes.Text, reminder);
            if (stored is null)
            {
                Say($"The calendar is full ({CalendarStore.MaxEvents} events). Delete some first.", Tone.Danger);
                return;
            }
        }
        else
        {
            var existing = Calendar.Events.FirstOrDefault(e => e.Id == _editingEvent);
            if (existing is null)
            {
                CloseEventForm(focusList: true);
                Say("That event has been removed, so nothing was saved.", Tone.Danger);
                return;
            }
            stored = Calendar.UpdateEvent(existing with { Title = title, Start = start, End = end, Notes = _notes.Text, ReminderMinutes = reminder });
            if (stored is null)
            {
                Say("The event could not be saved.", Tone.Danger);
                return;
            }
        }

        var wasNew = _editingEvent is null;
        _selectedEvent = stored.Id;
        _eventForm = false;
        _editingEvent = null;
        RefreshAll();
        Root.Focus(_events.Visible ? _events : _newEvent, announce: false);
        Say((wasNew ? "Added " : "Saved ") + stored.Title + (stored.Start is null ? "." : " at " + Clock(stored.Start.Value) + "."));
    }

    private void AskDeleteEvent()
    {
        if (SelectedEvent is not { } e) return;
        Ask("Delete this event?", $"\"{e.Title}\" on {_day.ToString("dddd d MMMM", Culture)} will be removed. This cannot be undone.", "Delete", true, () =>
        {
            var gone = Calendar.DeleteEvent(e.Id);
            _selectedEvent = null;
            RefreshAll();
            Root.Focus(_events.Visible ? _events : _newEvent, announce: false);
            Say(gone ? "Deleted " + e.Title + "." : "That event had already been removed.");
        });
    }

    // ------------------------------------------------------------------------------------------------------------------------------- reminders

    private void SetReminder(int? minutes)
    {
        _reminder = minutes;
        _choices = StandardReminders.ToList();
        if (minutes is not null && !_choices.Contains(minutes)) _choices.Add(minutes);       // a reminder that came from elsewhere keeps its own value
        _choices = _choices.OrderBy(m => m ?? -1).ToList();
        UpdateReminderButton();
    }

    private void CycleReminder(int step)
    {
        if (!_reminderButton.Enabled) return;
        var i = _choices.IndexOf(_reminder);
        _reminder = _choices[((i < 0 ? 0 : i) + step + _choices.Count) % _choices.Count];
        UpdateReminderButton();
        Announce(ReminderText(_reminder));
    }

    private void UpdateReminderButton()
    {
        var hasStart = !string.IsNullOrWhiteSpace(_start.Text);
        if (!hasStart) _reminder = null;
        _reminderButton.Enabled = hasStart;
        _reminderButton.Text = hasStart ? ReminderText(_reminder) : "No reminder (needs a start time)";
        _reminderButton.Hint = hasStart ? "Press to change it" : "A reminder counts back from the start time";
        _reminderButton.Invalidate();
    }

    // ------------------------------------------------------------------------------------------------------------------------------- things to do

    private void AddOrSaveTodo()
    {
        var text = _todoText.Text.Trim();
        if (text.Length == 0)
        {
            Say("Write what needs doing first.", Tone.Danger);
            Root.Focus(_todoText, announce: false);
            return;
        }
        if (_editingTodo is { } id)
        {
            var changed = Calendar.UpdateTodoText(id, text);
            CancelTodoEdit(focusList: false);
            Say(changed ? "Saved: " + text : "Nothing was changed.");
            Root.Focus(_todos.Visible ? _todos : _todoText, announce: false);
            return;
        }
        var item = Calendar.AddTodo(text, _anyDay.Checked ? null : _day);
        if (item is null)
        {
            Say($"The to-do list is full ({CalendarStore.MaxTodos} items). Delete some first.", Tone.Danger);
            return;
        }
        _selectedTodo = item.Id;
        _todoText.Text = string.Empty;
        RefreshAll();
        Root.Focus(_todoText, announce: false);          // ready for the next one
        Say("Added: " + item.Text);
    }

    private void BeginTodoEdit(TodoItem item)
    {
        _editingTodo = item.Id;
        _selectedTodo = item.Id;
        _todoText.Text = item.Text;
        UpdateButtons();
        Layout();
        Root.RequestPaint();
        Root.Focus(_todoText, announce: false);
        Say("Editing: " + item.Text);
    }

    private void CancelTodoEdit(bool focusList)
    {
        if (_editingTodo is null) return;
        _editingTodo = null;
        _todoText.Text = string.Empty;
        UpdateButtons();
        Layout();
        Root.RequestPaint();
        if (focusList) Root.Focus(_todos.Visible ? _todos : _todoText, announce: false);
    }

    private void ToggleTodo()
    {
        if (SelectedTodo is not { } t) return;
        Calendar.SetTodoDone(t.Id, !t.Done);
        Say(t.Done ? "Not done: " + t.Text : "Done: " + t.Text);
    }

    private void DeleteTodo()
    {
        if (SelectedTodo is not { } t) return;
        var index = _todos.SelectedIndex;
        if (_editingTodo == t.Id) CancelTodoEdit(focusList: false);
        Calendar.DeleteTodo(t.Id);
        // the row after it (or the one before, at the end of the list) takes its place so that the keyboard can carry on down the list
        _selectedTodo = null;
        RefreshAll();
        if (_todoRows.Count > 0)
        {
            _todos.Select(Math.Min(index, _todoRows.Count - 1), notify: true);
            Root.Focus(_todos, announce: false);
        }
        else Root.Focus(_todoText, announce: false);
        Say("Deleted: " + t.Text);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the note

    private void LoadNote()
    {
        _noteTimer?.Dispose();
        _noteTimer = null;
        _noteDirty = false;
        _noteDay = _day;
        _syncing = true;
        try
        {
            _note.Text = Calendar.NoteFor(_day);
            _note.ShowFromStart();
        }
        finally { _syncing = false; }
    }

    private void OnNoteTyped()
    {
        if (_syncing) return;
        _noteDirty = true;
        _noteTimer?.Dispose();
        _noteTimer = Services.Scheduler.After(TimeSpan.FromMilliseconds(800), FlushNote);
    }

    /// <summary>Hands the note to the calendar (which writes it to disk a moment later). Done after a pause in typing, and at once on leaving the page, the day or the calendar.</summary>
    private void FlushNote()
    {
        _noteTimer?.Dispose();
        _noteTimer = null;
        if (!_noteDirty) return;
        _noteDirty = false;
        Calendar.SetNote(_noteDay, _note.Text);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- exporting

    private void Export()
    {
        if (Calendar.Events.Count == 0 && Calendar.Todos.Count == 0 && Calendar.NoteCount == 0 && !(_noteDirty && _note.Text.Trim().Length > 0))
        {
            Say("There is nothing in the calendar to export yet.");
            return;
        }
        FlushNote();
        var ics = Calendar.ExportIcs(new DateTimeOffset(Services.Now()));
        var path = Services.Actions.ExportCalendar(ics, out var message);
        if (path is null) Say("The calendar could not be exported. " + message, Tone.Danger);
        else Say(message);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- keys

    protected override bool HandleKey(KeyEvent e)
    {
        if (!e.Down) return false;
        if (e.VirtualKey == Keys.Escape && !Keys.Ctrl(e))
        {
            if (_eventForm && _page == Page.Events) { CloseEventForm(focusList: true); return true; }
            if (_editingTodo is not null && _page == Page.Todos) { CancelTodoEdit(focusList: true); return true; }
            if (_compact && _showDay) { BackToMonth(); return true; }
            return false;
        }
        if (Keys.Ctrl(e) && e.VirtualKey is Keys.PageUp or Keys.PageDown)
        {
            Browse(e.VirtualKey == Keys.PageUp ? -1 : 1);
            return true;
        }
        if (Keys.Ctrl(e) && e.VirtualKey == Keys.N)
        {
            if (_page == Page.Todos) { ShowPage(Page.Todos, focus: true); Root.Focus(_todoText, announce: false); }
            else BeginEvent(null);
            return true;
        }
        if (Root.Focused == _reminderButton && e.VirtualKey is Keys.Left or Keys.Up or Keys.Right or Keys.Down)
        {
            CycleReminder(e.VirtualKey is Keys.Left or Keys.Up ? -1 : 1);
            return true;
        }
        return false;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- layout

    protected override void Layout()
    {
        var body = LayoutFrame(Lay.Inset(Area, Px(18f)));
        var gap = Px(10f);
        _compact = body.Width < Px(760f);
        var showMonth = !_compact || !_showDay;
        var showDayPage = !_compact || _showDay;

        foreach (var w in new Widget[] { _previous, _monthTitle, _next, _today, _grid, _openDay, _export, _divider }) w.Visible = showMonth;
        foreach (var w in new Widget[] { _back, _dayTitle, _daySummary, _tabs }) w.Visible = showDayPage;
        foreach (var w in PageWidgets) w.Visible = false;
        _divider.Visible = showMonth && showDayPage;
        _back.Visible = _compact && showDayPage;
        _openDay.Visible = _compact && showMonth;

        RectF monthArea, dayArea;
        if (_compact) monthArea = dayArea = body;
        else
        {
            var width = Math.Clamp(body.Width * 0.44f, Px(300f), Px(470f));
            monthArea = new RectF(body.X, body.Y, width, body.Height);
            dayArea = RectF.FromLtrb(monthArea.Right + gap * 2f, body.Y, body.Right, body.Bottom);
            _divider.Bounds = new RectF(monthArea.Right + gap - 1f, body.Y, Math.Max(2f, Px(2f)), body.Height);
        }
        if (showMonth) LayoutMonth(monthArea, gap);
        if (showDayPage) LayoutDay(dayArea, gap);
    }

    private IEnumerable<Widget> PageWidgets => new Widget[]
    {
        _events, _noEvents, _newEvent, _editEvent, _deleteEvent,
        _formTitle, _title, _fromLabel, _start, _toLabel, _end, _reminderButton, _notes, _save, _cancel,
        _todos, _noTodos, _todoText, _todoAdd, _todoCancel, _todoDone, _todoRename, _todoDelete, _anyDay,
        _note,
    };

    /// <summary>How tall one row of a list is on screen (the list's own rule: taller when the text is larger).</summary>
    private float RowFor(ListBox list) => Px(list.RowHeightDp) * Math.Max(1f, Theme.TextScale * 0.9f);

    private float RowHeight => Math.Max(Px(34f), Ui.LineHeight(Theme.Sans, 14f) + Px(10f));
    private float FieldHeight => Math.Max(Px(36f), Ui.LineHeight(Theme.Sans, 14f, 1.4f) + Px(18f));
    private float ButtonHeight => Math.Max(Px(36f), Ui.LineHeight(Theme.Sans, 14f) + Px(14f));

    private void LayoutMonth(RectF area, float gap)
    {
        var rowH = RowHeight;
        var buttonH = ButtonHeight;
        var todayW = WantedWidth(_today);
        // the Today button sits beside the month's name when the name has room to be written out; otherwise it moves to the row of buttons under the month
        var titleNeed = Ui.TextWidth(Theme.SerifBold, _monthTitle.SizeDp, _monthTitle.Text) + Px(16f);
        var todayUp = area.Width - rowH * 2f - gap * 2f - todayW - gap >= titleNeed && area.Width >= Px(330f);
        var titleW = Math.Max(Px(60f), area.Width - rowH * 2f - gap * 2f - (todayUp ? todayW + gap : 0f));
        _previous.Bounds = new RectF(area.X, area.Y, rowH, rowH);
        _monthTitle.Bounds = new RectF(area.X + rowH + gap, area.Y, titleW, rowH);
        _next.Bounds = new RectF(_monthTitle.Bounds.Right + gap, area.Y, rowH, rowH);
        _today.Visible = todayUp;
        if (todayUp) _today.Bounds = new RectF(_next.Bounds.Right + gap, area.Y, Math.Max(1f, area.Right - _next.Bounds.Right - gap), rowH);

        var top = area.Y + rowH + gap;
        var gridH = area.Bottom - top;
        var bottomRow = gridH - buttonH - gap >= Px(200f);           // the buttons under the month go first when there is no room
        _export.Visible = bottomRow;
        _openDay.Visible = bottomRow && _compact;
        if (bottomRow)
        {
            gridH -= buttonH + gap;
            var y = area.Bottom - buttonH;
            var row = new List<Button>();
            if (_compact) row.Add(_openDay);
            if (!todayUp) row.Add(_today);
            row.Add(_export);
            _today.Visible = todayUp || row.Contains(_today);
            var cols = Lay.RowOf(new RectF(area.X, y, area.Width, buttonH), gap, Px(40f), row.Select(WantedWidth).ToArray());
            for (var i = 0; i < row.Count; i++) row[i].Bounds = cols[i];
        }
        _grid.Bounds = new RectF(area.X, top, area.Width, Math.Max(1f, gridH));
    }

    private void LayoutDay(RectF area, float gap)
    {
        var rowH = RowHeight;
        var y = area.Y;
        var titleX = area.X;
        var titleW = area.Width;
        if (_compact)
        {
            _back.Bounds = new RectF(area.X, y, rowH, rowH);
            titleX += rowH + gap;
            titleW = Math.Max(1f, titleW - rowH - gap);
        }
        // the day's name is kept to one line by making it a little smaller when it would otherwise wrap (down to about two thirds); beyond that it wraps
        const float TitleDp = 20f;
        var wide = Ui.TextWidth(Theme.SerifBold, TitleDp, _dayTitle.Text);
        _dayTitle.SizeDp = wide > titleW ? Math.Max(TitleDp * 0.66f, TitleDp * titleW / wide * 0.97f) : TitleDp;
        var titleH = Math.Max(rowH, _dayTitle.HeightFor(Ui, titleW));
        _dayTitle.Bounds = new RectF(titleX, y, titleW, titleH);
        y += titleH + gap / 2f;

        var summaryH = Ui.LineHeight(Theme.Sans, 13f, 1.3f);
        var needBelow = rowH + gap + Px(150f);                          // the tabs and enough of a page to be of use
        var showSummary = area.Bottom - (y + summaryH + gap / 2f) >= needBelow;
        _daySummary.Visible = showSummary;
        if (showSummary)
        {
            _daySummary.Bounds = new RectF(area.X, y, area.Width, summaryH);
            y += summaryH + gap / 2f;
        }
        y += gap / 2f;
        _tabs.Bounds = new RectF(area.X, y, area.Width, rowH);
        y += rowH + gap;
        var content = RectF.FromLtrb(area.X, y, area.Right, Math.Max(y, area.Bottom));
        switch (_page)
        {
            case Page.Events: if (_eventForm) LayoutForm(content, gap); else LayoutEventList(content, gap); break;
            case Page.Todos: LayoutTodos(content, gap); break;
            default: LayoutNote(content); break;
        }
    }

    private void LayoutEventList(RectF c, float gap)
    {
        var buttonH = ButtonHeight;
        var listH = c.Height - buttonH - gap;
        var haveList = listH >= RowFor(_events) * 0.75f;
        var listRect = new RectF(c.X, c.Y, c.Width, Math.Max(1f, listH));
        _events.Visible = haveList && _eventRows.Count > 0;
        _noEvents.Visible = haveList && _eventRows.Count == 0;
        _events.Bounds = _noEvents.Bounds = listRect;
        if (c.Height < buttonH) return;
        var cols = Lay.RowOf(new RectF(c.X, c.Bottom - buttonH, c.Width, buttonH), gap, Px(40f), WantedWidth(_newEvent), WantedWidth(_editEvent), WantedWidth(_deleteEvent));
        _newEvent.Bounds = cols[0];
        _editEvent.Bounds = cols[1];
        _deleteEvent.Bounds = cols[2];
        _newEvent.Visible = _editEvent.Visible = _deleteEvent.Visible = true;
    }

    private void LayoutForm(RectF c, float gap)
    {
        var fieldH = FieldHeight;
        var buttonH = ButtonHeight;
        var floor = c.Bottom - buttonH - gap;                           // what is above the Save row must end here
        var y = c.Y;
        var headingH = Ui.LineHeight(Theme.SerifBold, 16f);
        _save.Visible = _cancel.Visible = c.Height >= buttonH;
        if (_save.Visible)
        {
            var cols = Lay.RowOf(new RectF(c.X, c.Bottom - buttonH, c.Width, buttonH), gap, Px(40f), WantedWidth(_save), WantedWidth(_cancel));
            _save.Bounds = cols[0];
            _cancel.Bounds = cols[1];
        }

        if (y + headingH + gap / 2f + fieldH * 2f + gap <= floor)
        {
            _formTitle.Visible = true;
            _formTitle.Bounds = new RectF(c.X, y, c.Width, headingH);
            y += headingH + gap / 2f;
        }
        if (y + fieldH <= floor + 0.5f)
        {
            _title.Visible = true;
            _title.Bounds = new RectF(c.X, y, c.Width, fieldH);
            y += fieldH + gap;
        }

        // the times: "From [start] to [end]" when there is room for the words, otherwise just the two boxes
        if (y + fieldH <= floor + 0.5f)
        {
            var fromW = Ui.TextWidth(Theme.Sans, 13f, "From") + Px(8f);
            var toW = Ui.TextWidth(Theme.Sans, 13f, "to") + Px(16f);
            var timeW = Math.Max(Px(72f), Ui.TextWidth(Theme.Sans, 14f, "12:30 pm") + Px(30f));
            var words = c.Width >= fromW + toW + timeW * 2f + gap * 2f;
            var x = c.X;
            _start.Visible = _end.Visible = true;
            if (words)
            {
                _fromLabel.Visible = _toLabel.Visible = true;
                _fromLabel.Bounds = new RectF(x, y, fromW, fieldH);
                x += fromW + gap / 2f;
                _start.Bounds = new RectF(x, y, timeW, fieldH);
                x += timeW + gap / 2f;
                _toLabel.Bounds = new RectF(x, y, toW, fieldH);
                x += toW + gap / 2f;
                _end.Bounds = new RectF(x, y, timeW, fieldH);
            }
            else
            {
                var half = Math.Max(1f, (c.Width - gap) / 2f);
                _start.Bounds = new RectF(c.X, y, half, fieldH);
                _end.Bounds = new RectF(c.X + half + gap, y, half, fieldH);
            }
            y += fieldH + gap;
        }

        if (y + buttonH <= floor + 0.5f)
        {
            _reminderButton.Visible = true;
            _reminderButton.Bounds = new RectF(c.X, y, c.Width, buttonH);
            y += buttonH + gap;
        }
        if (floor - y >= Px(64f))
        {
            _notes.Visible = true;
            _notes.Bounds = new RectF(c.X, y, c.Width, floor - y);
        }
    }

    private void LayoutTodos(RectF c, float gap)
    {
        var fieldH = FieldHeight;
        var buttonH = ButtonHeight;
        var showActions = c.Height >= buttonH + gap + fieldH + RowFor(_todos) * 0.75f + gap;
        var y = c.Bottom;
        if (showActions)
        {
            y -= buttonH;
            var wanted = new[] { WantedWidth(_todoDone), WantedWidth(_todoRename), WantedWidth(_todoDelete), Ui.TextWidth(Theme.Sans, 14f, "Any day") + Px(64f) };
            var cols = Lay.RowOf(new RectF(c.X, y, c.Width, buttonH), gap, Px(40f), wanted);
            _todoDone.Bounds = cols[0];
            _todoRename.Bounds = cols[1];
            _todoDelete.Bounds = cols[2];
            _anyDay.Bounds = cols[3];
            _todoDone.Visible = _todoRename.Visible = _todoDelete.Visible = _anyDay.Visible = true;
            y -= gap;
        }
        var showInput = y - c.Y >= fieldH;
        if (showInput)
        {
            y -= fieldH;
            var editing = _editingTodo is not null;
            var addW = WantedWidth(_todoAdd);
            var cancelW = WantedWidth(_todoCancel);
            var widths = editing ? new[] { 1000f, addW, cancelW } : new[] { 1000f, addW };
            var cols = Lay.RowOf(new RectF(c.X, y, c.Width, fieldH), gap, Px(40f), widths.Select((w, i) => i == 0 ? Math.Max(Px(80f), c.Width - addW - (editing ? cancelW + gap : 0f) - gap) : w).ToArray());
            _todoText.Bounds = cols[0];
            _todoAdd.Bounds = cols[1];
            _todoText.Visible = _todoAdd.Visible = true;
            _todoCancel.Visible = editing;
            if (editing) _todoCancel.Bounds = cols[2];
            y -= gap;
        }
        var listH = y - c.Y;
        var haveList = listH >= RowFor(_todos) * 0.75f;
        _todos.Visible = haveList && _todoRows.Count > 0;
        _noTodos.Visible = haveList && _todoRows.Count == 0;
        _todos.Bounds = _noTodos.Bounds = new RectF(c.X, c.Y, c.Width, Math.Max(1f, listH));
    }

    private void LayoutNote(RectF c)
    {
        _note.Visible = c.Height >= Px(60f);
        _note.Bounds = c;
    }
}
