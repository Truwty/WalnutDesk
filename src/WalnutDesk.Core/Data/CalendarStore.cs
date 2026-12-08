using WalnutDesk.Core.IO;
using WalnutDesk.Core.Scheduling;

namespace WalnutDesk.Core.Data;

/// <summary>A dated event, all day or with a start (and an end) time, with an optional reminder some minutes before it starts.</summary>
public sealed record CalendarEvent(string Id, DateOnly Date, TimeOnly? Start, TimeOnly? End, string Title, string Notes = "", int? ReminderMinutes = null)
{
    public bool AllDay => Start is null;

    /// <summary>When the reminder is due (local time), or null when there is none (an all-day event has no start time to count back from).</summary>
    public DateTime? ReminderAt => ReminderMinutes is { } m && Start is { } s ? Date.ToDateTime(s).AddMinutes(-m) : null;
}

/// <summary>A thing to do, with or without a day.</summary>
public sealed record TodoItem(string Id, DateOnly? Date, string Text, bool Done);

public sealed class CalendarFileData
{
    public int Version { get; set; } = 1;
    public List<CalendarEvent> Events { get; set; } = new();
    public List<TodoItem> Todos { get; set; } = new();
    /// <summary>A note for a day, keyed by the day written as yyyy-MM-dd.</summary>
    public Dictionary<string, string> Notes { get; set; } = new();
    /// <summary>The time (local) up to which reminders have been looked at, so a reminder is given once, even across restarts.</summary>
    public DateTime? RemindersCheckedUntil { get; set; }
}

/// <summary>
/// The calendar: events, things to do, and a note for any day. Kept on disk (changes are written a moment later), exportable as an iCalendar (.ics) file that other
/// calendar programs read.
/// </summary>
public sealed class CalendarStore : IDisposable
{
    public const int MaxEvents = 5000;
    public const int MaxTodos = 2000;
    public const int MaxNotes = 3700;
    public const int TitleLength = 200;
    public const int NotesLength = 4000;
    public const int DayNoteLength = 20_000;

    private readonly DataFile<CalendarFileData> _file;
    private readonly IScheduler _scheduler;
    private readonly TimeSpan _delay;
    private List<CalendarEvent> _events = new();
    private List<TodoItem> _todos = new();
    private Dictionary<string, string> _notes = new();
    private IDisposable? _pending;
    private bool _dirty;

    public CalendarStore(string path, IScheduler scheduler, ILog? log = null, TimeSpan? saveDelay = null)
    {
        _file = new DataFile<CalendarFileData>(path, log);
        _scheduler = scheduler;
        _delay = saveDelay ?? TimeSpan.FromMilliseconds(400);
    }

    public event Action? Changed;

    public IReadOnlyList<CalendarEvent> Events => _events;
    public IReadOnlyList<TodoItem> Todos => _todos;

    /// <summary>How many days have a note.</summary>
    public int NoteCount => _notes.Count;

    /// <summary>True from a change until it has been written to disk (stays true while the disk refuses it, and the write is tried again).</summary>
    public bool HasUnsavedChanges => _dirty;

    /// <summary>How long after a change the calendar is written.</summary>
    public TimeSpan SaveDelay => _delay;
    public DateTime? RemindersCheckedUntil { get; private set; }

    private static string Key(DateOnly d) => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------------------------------------------------------------------- loading

    public LoadOutcome Load()
    {
        var data = _file.Load(out var outcome);
        _events = new List<CalendarEvent>();
        _todos = new List<TodoItem>();
        _notes = new Dictionary<string, string>();
        RemindersCheckedUntil = data?.RemindersCheckedUntil;
        if (data is null) return outcome;

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in data.Events ?? new())
        {
            if (e is null || _events.Count >= MaxEvents) continue;
            var clean = NormaliseEvent(e);
            if (clean is null) continue;
            if (!ids.Add(clean.Id)) clean = clean with { Id = Clean.NewId() };
            _events.Add(clean);
        }
        foreach (var t in data.Todos ?? new())
        {
            if (t is null || _todos.Count >= MaxTodos) continue;
            var text = Clean.Line(t.Text, TitleLength);
            if (text.Length == 0) continue;
            var id = Clean.Line(t.Id, 64);
            if (id.Length == 0 || !ids.Add(id)) id = Clean.NewId();
            _todos.Add(new TodoItem(id, t.Date, text, t.Done));
        }
        foreach (var (k, v) in data.Notes ?? new())
        {
            if (_notes.Count >= MaxNotes) break;
            if (!DateOnly.TryParseExact(k, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d)) continue;
            var text = Clean.Block(v, DayNoteLength);
            if (text.Trim().Length > 0) _notes[Key(d)] = text;
        }
        return outcome;
    }

    private static CalendarEvent? NormaliseEvent(CalendarEvent e)
    {
        var title = Clean.Line(e.Title, TitleLength);
        if (title.Length == 0) return null;
        var id = Clean.Line(e.Id, 64);
        if (id.Length == 0) id = Clean.NewId();
        var start = e.Start;
        var end = start is null ? null : e.End;
        if (start is { } s && end is { } en && en <= s) end = null;              // an end that is not after the start means "no end"
        int? reminder = e.ReminderMinutes is { } m && start is not null ? Math.Clamp(m, 0, 60 * 24 * 14) : null;
        return new CalendarEvent(id, e.Date, start, end, title, Clean.Block(e.Notes, NotesLength), reminder);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- events

    /// <summary>The events of a day: those lasting all day first, then by start time.</summary>
    public IReadOnlyList<CalendarEvent> EventsOn(DateOnly day) =>
        _events.Where(e => e.Date == day).OrderBy(e => e.Start is null ? 0 : 1).ThenBy(e => e.Start).ThenBy(e => e.Title, StringComparer.CurrentCultureIgnoreCase).ToList();

    /// <summary>Adds an event. Returns it as stored, or null when it is not acceptable (no title, or the calendar is full).</summary>
    public CalendarEvent? AddEvent(DateOnly day, string title, TimeOnly? start = null, TimeOnly? end = null, string notes = "", int? reminderMinutes = null)
    {
        if (_events.Count >= MaxEvents) return null;
        var clean = NormaliseEvent(new CalendarEvent(Clean.NewId(), day, start, end, title, notes, reminderMinutes));
        if (clean is null) return null;
        _events.Add(clean);
        Touched();
        return clean;
    }

    public CalendarEvent? UpdateEvent(CalendarEvent changed)
    {
        var i = _events.FindIndex(e => e.Id == changed.Id);
        if (i < 0) return null;
        var clean = NormaliseEvent(changed with { Id = _events[i].Id });
        if (clean is null) return null;
        _events[i] = clean;
        Touched();
        return clean;
    }

    public bool DeleteEvent(string id)
    {
        var removed = _events.RemoveAll(e => e.Id == id) > 0;
        if (removed) Touched();
        return removed;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- things to do

    public IReadOnlyList<TodoItem> TodosOn(DateOnly day) => _todos.Where(t => t.Date == day).ToList();
    public IReadOnlyList<TodoItem> UndatedTodos => _todos.Where(t => t.Date is null).ToList();

    public TodoItem? AddTodo(string text, DateOnly? day = null)
    {
        var clean = Clean.Line(text, TitleLength);
        if (clean.Length == 0 || _todos.Count >= MaxTodos) return null;
        var item = new TodoItem(Clean.NewId(), day, clean, false);
        _todos.Add(item);
        Touched();
        return item;
    }

    public bool SetTodoDone(string id, bool done)
    {
        var i = _todos.FindIndex(t => t.Id == id);
        if (i < 0 || _todos[i].Done == done) return false;
        _todos[i] = _todos[i] with { Done = done };
        Touched();
        return true;
    }

    public bool UpdateTodoText(string id, string text)
    {
        var i = _todos.FindIndex(t => t.Id == id);
        var clean = Clean.Line(text, TitleLength);
        if (i < 0 || clean.Length == 0 || _todos[i].Text == clean) return false;
        _todos[i] = _todos[i] with { Text = clean };
        Touched();
        return true;
    }

    public bool DeleteTodo(string id)
    {
        var removed = _todos.RemoveAll(t => t.Id == id) > 0;
        if (removed) Touched();
        return removed;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- notes for a day

    public string NoteFor(DateOnly day) => _notes.TryGetValue(Key(day), out var n) ? n : string.Empty;

    /// <summary>Sets the note for a day; an empty note removes it.</summary>
    public void SetNote(DateOnly day, string text)
    {
        var clean = Clean.Block(text, DayNoteLength);
        var key = Key(day);
        if (clean.Trim().Length == 0)
        {
            if (_notes.Remove(key)) Touched();
            return;
        }
        if (_notes.TryGetValue(key, out var old) && old == clean) return;
        if (!_notes.ContainsKey(key) && _notes.Count >= MaxNotes) return;
        _notes[key] = clean;
        Touched();
    }

    // ------------------------------------------------------------------------------------------------------------------------------- what a month shows

    /// <summary>The days of a month (1 to 31) that have an event, a thing to do, or a note: for the dots in the month grid.</summary>
    public IReadOnlySet<int> DaysWithContent(int year, int month)
    {
        var days = new HashSet<int>();
        foreach (var e in _events) if (e.Date.Year == year && e.Date.Month == month) days.Add(e.Date.Day);
        foreach (var t in _todos) if (t.Date is { } d && d.Year == year && d.Month == month && !t.Done) days.Add(d.Day);
        foreach (var k in _notes.Keys)
            if (DateOnly.TryParseExact(k, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) && d.Year == year && d.Month == month) days.Add(d.Day);
        return days;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- reminders

    /// <summary>The events whose reminder time falls after <paramref name="after"/> and up to <paramref name="until"/> (local times).</summary>
    public IReadOnlyList<CalendarEvent> DueReminders(DateTime after, DateTime until) =>
        _events.Where(e => e.ReminderAt is { } at && at > after && at <= until).OrderBy(e => e.ReminderAt).ToList();

    public void MarkRemindersChecked(DateTime until)
    {
        if (RemindersCheckedUntil == until) return;
        RemindersCheckedUntil = until;
        Touched(raise: false);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- export

    /// <summary>Everything as an iCalendar file's text.</summary>
    public string ExportIcs(DateTimeOffset now) =>
        IcsWriter.Write(_events, _todos, _notes.Select(kv => (DateOnly.ParseExact(kv.Key, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), kv.Value)), now);

    // ------------------------------------------------------------------------------------------------------------------------------- saving

    private void Touched(bool raise = true)
    {
        _dirty = true;
        _pending?.Dispose();
        _pending = _scheduler.After(_delay, Flush);
        if (raise) Changed?.Invoke();
    }

    public void Flush()
    {
        _pending?.Dispose();
        _pending = null;
        if (!_dirty) return;
        var data = new CalendarFileData { Events = _events.ToList(), Todos = _todos.ToList(), Notes = new Dictionary<string, string>(_notes), RemindersCheckedUntil = RemindersCheckedUntil };
        if (_file.TrySave(data)) _dirty = false;
        else _pending = _scheduler.After(TimeSpan.FromSeconds(10), Flush);
    }

    public void Dispose() => Flush();
}

/// <summary>Writes the calendar as an iCalendar (RFC 5545) file: events (with their reminders), things to do, and the day notes as journal entries.</summary>
public static class IcsWriter
{
    public static string Write(IEnumerable<CalendarEvent> events, IEnumerable<TodoItem> todos, IEnumerable<(DateOnly Day, string Note)> notes, DateTimeOffset now)
    {
        var lines = new List<string>
        {
            "BEGIN:VCALENDAR",
            "VERSION:2.0",
            "PRODID:-//" + Escape(Branding.ProductName) + "//Calendar//EN",
            "CALSCALE:GREGORIAN",
        };
        var stamp = now.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", System.Globalization.CultureInfo.InvariantCulture);

        foreach (var e in events.OrderBy(e => e.Date).ThenBy(e => e.Start))
        {
            lines.Add("BEGIN:VEVENT");
            lines.Add($"UID:{e.Id}@walnutdesk.local");
            lines.Add($"DTSTAMP:{stamp}");
            if (e.Start is { } s)
            {
                lines.Add("DTSTART:" + Local(e.Date, s));
                if (e.End is { } en) lines.Add("DTEND:" + Local(e.Date, en));
            }
            else
            {
                lines.Add("DTSTART;VALUE=DATE:" + Day(e.Date));
                lines.Add("DTEND;VALUE=DATE:" + Day(e.Date.AddDays(1)));
            }
            lines.Add("SUMMARY:" + Escape(e.Title));
            if (e.Notes.Length > 0) lines.Add("DESCRIPTION:" + Escape(e.Notes));
            if (e.ReminderMinutes is { } m && e.Start is not null)
            {
                lines.Add("BEGIN:VALARM");
                lines.Add("ACTION:DISPLAY");
                lines.Add("DESCRIPTION:" + Escape(e.Title));
                lines.Add(m == 0 ? "TRIGGER:PT0S" : $"TRIGGER:-PT{m}M");
                lines.Add("END:VALARM");
            }
            lines.Add("END:VEVENT");
        }

        foreach (var t in todos)
        {
            lines.Add("BEGIN:VTODO");
            lines.Add($"UID:{t.Id}@walnutdesk.local");
            lines.Add($"DTSTAMP:{stamp}");
            lines.Add("SUMMARY:" + Escape(t.Text));
            if (t.Date is { } d) lines.Add("DUE;VALUE=DATE:" + Day(d));
            lines.Add(t.Done ? "STATUS:COMPLETED" : "STATUS:NEEDS-ACTION");
            lines.Add("END:VTODO");
        }

        foreach (var (day, note) in notes.OrderBy(n => n.Day))
        {
            lines.Add("BEGIN:VJOURNAL");
            lines.Add($"UID:note-{Day(day)}@walnutdesk.local");
            lines.Add($"DTSTAMP:{stamp}");
            lines.Add("DTSTART;VALUE=DATE:" + Day(day));
            lines.Add("SUMMARY:Note");
            lines.Add("DESCRIPTION:" + Escape(note));
            lines.Add("END:VJOURNAL");
        }

        lines.Add("END:VCALENDAR");
        return string.Concat(lines.Select(l => Fold(l) + "\r\n"));
    }

    private static string Day(DateOnly d) => d.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);
    private static string Local(DateOnly d, TimeOnly t) => Day(d) + "T" + t.ToString("HHmmss", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Escapes text for a value: backslash, semicolon and comma get a backslash before them, and a new-line becomes \n.</summary>
    public static string Escape(string text) =>
        text.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "\\n");

    /// <summary>Breaks a line into pieces of at most 75 bytes (UTF-8) as the format asks, each continuation starting with a space, never splitting a character.</summary>
    public static string Fold(string line)
    {
        if (System.Text.Encoding.UTF8.GetByteCount(line) <= 75) return line;
        var sb = new System.Text.StringBuilder();
        var bytes = 0;
        var limit = 75;
        for (var i = 0; i < line.Length;)
        {
            var len = char.IsHighSurrogate(line[i]) && i + 1 < line.Length ? 2 : 1;
            var n = System.Text.Encoding.UTF8.GetByteCount(line.AsSpan(i, len));
            if (bytes + n > limit)
            {
                sb.Append("\r\n ");
                bytes = 1;                      // the space that starts a continuation line counts
                limit = 75;
            }
            sb.Append(line, i, len);
            bytes += n;
            i += len;
        }
        return sb.ToString();
    }
}

/// <summary>
/// Puts a letter in the post box when an event's reminder comes due. It looks every few seconds, remembers (in the calendar's file) how far it has looked, so a
/// reminder is given once, and when the desk was not running at the time it still gives a reminder that came due in the last few hours.
/// </summary>
public sealed class ReminderService : IDisposable
{
    private readonly CalendarStore _calendar;
    private readonly PostBox _post;
    private readonly IScheduler _scheduler;
    private readonly Func<DateTime> _now;
    private readonly ILog _log;
    private IDisposable? _timer;

    public static readonly TimeSpan CatchUp = TimeSpan.FromHours(6);

    public ReminderService(CalendarStore calendar, PostBox post, IScheduler scheduler, Func<DateTime>? now = null, ILog? log = null)
    {
        _calendar = calendar;
        _post = post;
        _scheduler = scheduler;
        _now = now ?? (() => DateTime.Now);
        _log = log ?? NullLog.Instance;
    }

    public void Start()
    {
        _timer?.Dispose();
        Check();
        _timer = _scheduler.Every(TimeSpan.FromSeconds(20), () => Check());
    }

    /// <summary>Gives the reminders that came due since the last look. Returns how many were given.</summary>
    public int Check()
    {
        var now = _now();
        var after = _calendar.RemindersCheckedUntil is { } last && last <= now ? last : now - CatchUp;
        if (after < now - CatchUp) after = now - CatchUp;
        if (_calendar.RemindersCheckedUntil is { } future && future > now) after = now;       // the clock went backwards

        var given = 0;
        foreach (var e in _calendar.DueReminders(after, now))
        {
            var when = e.Start is { } s ? s.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture) : string.Empty;
            var body = e.Date.ToString("dddd d MMMM", System.Globalization.CultureInfo.CurrentCulture) + (when.Length > 0 ? " at " + when : string.Empty) + (e.Notes.Length > 0 ? "\n" + e.Notes : string.Empty);
            _post.Add("Calendar", e.Title, body, LetterKind.Info, "reminder:" + e.Id + ":" + e.Date.DayNumber);
            _log.Info("Calendar", "reminder.given", ("event", e.Id));
            given++;
        }
        _calendar.MarkRemindersChecked(now);
        return given;
    }

    public void Dispose() => _timer?.Dispose();
}
