using System.Text;
using WalnutDesk.Core.Apps;
using WalnutDesk.Core.Data;
using WalnutDesk.Core.IO;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Core.Tests;

public class DataFileTests : IDisposable
{
    private readonly TempFolder _dir = new();
    private readonly FakeScheduler _clock = new();
    public void Dispose() => _dir.Dispose();

    private static AppEntry App(string name, string target = null!) => new("id-" + name, name, target ?? @"C:\Apps\" + name + ".lnk", AppKind.Shortcut);

    [Fact]
    public void A_missing_file_reads_as_nothing_yet()
    {
        var store = new DrawerStore(_dir.File("drawer.json"), _clock);
        Assert.Equal(LoadOutcome.Missing, store.Load());
        Assert.Empty(store.Pinned);
    }

    [Fact]
    public void A_damaged_file_is_kept_aside_and_the_last_good_copy_is_used()
    {
        var path = _dir.File("drawer.json");
        var first = new DrawerStore(path, _clock);
        first.Load();
        first.Pin(App("Alpha"));
        first.Flush();
        first.Pin(App("Beta"));
        first.Flush();                                       // the previous version (Alpha only) is now the backup

        File.WriteAllText(path, "{ this is not json");
        var again = new DrawerStore(path, _clock);
        Assert.Equal(LoadOutcome.RecoveredFromBackup, again.Load());
        Assert.Equal(new[] { "Alpha" }, again.Pinned.Select(p => p.Name));
        Assert.Single(Directory.GetFiles(_dir.Path, "drawer.json.bad-*"));
        Assert.Equal("{ this is not json", File.ReadAllText(Directory.GetFiles(_dir.Path, "drawer.json.bad-*")[0]));
    }

    [Fact]
    public void A_damaged_file_with_no_backup_starts_fresh_but_is_never_deleted()
    {
        var path = _dir.File("memo.json");
        File.WriteAllText(path, "\0\0\0 garbage");
        var memo = new MemoStore(path, _clock);
        Assert.Equal(LoadOutcome.StartedFresh, memo.Load());
        Assert.Single(memo.Pages);
        Assert.Equal(string.Empty, memo.Current.Text);
        Assert.Single(Directory.GetFiles(_dir.Path, "memo.json.bad-*"));
    }

    [Fact]
    public void A_file_of_the_wrong_shape_counts_as_damaged()
    {
        var path = _dir.File("post.json");
        File.WriteAllText(path, "[1,2,3]");
        var post = new PostBox(path, _clock);
        Assert.Equal(LoadOutcome.StartedFresh, post.Load());
        Assert.Empty(post.Letters);
    }

    [Fact]
    public void A_file_lost_between_saves_comes_back_from_its_backup()
    {
        var path = _dir.File("drawer.json");
        var s = new DrawerStore(path, _clock);
        s.Load();
        s.Pin(App("Alpha")); s.Flush();
        s.Pin(App("Beta")); s.Flush();
        File.Delete(path);
        var again = new DrawerStore(path, _clock);
        Assert.Equal(LoadOutcome.RecoveredFromBackup, again.Load());
        Assert.Single(again.Pinned);
    }

    [Fact]
    public void Only_a_few_damaged_files_are_kept_aside()
    {
        var path = _dir.File("memo.json");
        for (var i = 0; i < 9; i++)
        {
            File.WriteAllText(path, "broken " + i);
            new MemoStore(path, _clock).Load();
            Thread.Sleep(3);                                  // the aside names carry a timestamp
        }
        Assert.True(Directory.GetFiles(_dir.Path, "memo.json.bad-*").Length <= 5);
    }

    [Fact]
    public void A_write_leaves_no_temporary_files_and_a_refusing_disk_keeps_the_data_in_memory()
    {
        var path = _dir.File("memo.json");
        Directory.CreateDirectory(path);                       // the file's place is taken by a folder: the swap cannot happen
        var memo = new MemoStore(path, _clock, saveDelay: TimeSpan.FromMilliseconds(100));
        memo.SetText("keep me");
        memo.Flush();
        Assert.True(memo.HasUnsavedChanges);
        Assert.Equal("keep me", memo.Current.Text);
        Directory.Delete(path);
        _clock.Advance(TimeSpan.FromSeconds(6));               // it tries again by itself
        Assert.False(memo.HasUnsavedChanges);
        Assert.Contains("keep me", File.ReadAllText(path));
        Assert.Empty(Directory.GetFiles(_dir.Path, ".*.tmp"));
    }

    [Fact]
    public void Changes_are_written_once_after_a_pause_and_at_once_on_flush()
    {
        var path = _dir.File("drawer.json");
        var s = new DrawerStore(path, _clock, saveDelay: TimeSpan.FromMilliseconds(300));
        s.Load();
        s.Pin(App("A")); s.Pin(App("B")); s.Pin(App("C"));
        Assert.False(File.Exists(path));
        _clock.Advance(TimeSpan.FromMilliseconds(250));
        Assert.False(File.Exists(path));
        _clock.Advance(TimeSpan.FromMilliseconds(100));
        Assert.True(File.Exists(path));

        s.Pin(App("D"));
        s.Flush();
        Assert.Contains("\"D\"", File.ReadAllText(path).Replace("\"name\": \"D\"", "\"D\""));
    }

    [Fact]
    public void Control_characters_and_long_text_are_cleaned_from_text_that_comes_from_files()
    {
        Assert.Equal("a  b", Clean.Line("a\0 b\n", 50));
        Assert.Equal("abc", Clean.Line("abcdef", 3));
        Assert.Equal("ab", Clean.Line("ab\U0001F680", 3));                 // a pair is never cut in two
        Assert.Equal("one\ntwo\tx", Clean.Block("one\r\ntwo\tx\u0007", 100));
    }
}

public class DrawerStoreTests : IDisposable
{
    private readonly TempFolder _dir = new();
    private readonly FakeScheduler _clock = new();
    public void Dispose() => _dir.Dispose();

    private static AppEntry App(string name) => new("id-" + name, name, @"C:\Apps\" + name + ".lnk", AppKind.Shortcut);

    private DrawerStore Open()
    {
        var s = new DrawerStore(_dir.File("drawer.json"), _clock);
        s.Load();
        return s;
    }

    [Fact]
    public void Pinning_keeps_order_and_refuses_duplicates()
    {
        var s = Open();
        Assert.True(s.Pin(App("Notepad")));
        Assert.True(s.Pin(App("Calc")));
        Assert.False(s.Pin(App("Notepad")));
        Assert.Equal(new[] { "Notepad", "Calc" }, s.Pinned.Select(p => p.Name));
        Assert.True(s.IsPinned(App("Calc")));
    }

    [Fact]
    public void The_drawer_holds_a_limited_number()
    {
        var s = Open();
        for (var i = 0; i < DrawerStore.MaxPinned; i++) Assert.True(s.Pin(App("App" + i)));
        Assert.False(s.Pin(App("One too many")));
        Assert.Equal(DrawerStore.MaxPinned, s.Pinned.Count);
    }

    [Fact]
    public void Unpinning_and_reordering_work_and_are_remembered()
    {
        var s = Open();
        foreach (var n in new[] { "A", "B", "C", "D" }) s.Pin(App(n));
        Assert.True(s.Unpin(App("B")));
        Assert.False(s.Unpin(App("B")));
        Assert.True(s.Move(2, 0));
        Assert.False(s.Move(0, 0));
        Assert.False(s.Move(0, 9));
        Assert.Equal(new[] { "D", "A", "C" }, s.Pinned.Select(p => p.Name));
        s.Flush();

        var again = Open();
        Assert.Equal(new[] { "D", "A", "C" }, again.Pinned.Select(p => p.Name));
    }

    [Fact]
    public void A_pin_is_only_ever_started_if_the_start_menu_still_lists_that_program()
    {
        var s = Open();
        s.Pin(App("Present"));
        s.Pin(App("Uninstalled"));
        var index = new AppIndex(new[] { App("Present") });
        Assert.NotNull(DrawerStore.Resolve(s.Pinned[0], index));
        Assert.Null(DrawerStore.Resolve(s.Pinned[1], index));
        // a pin that claims a program the Start Menu does not list resolves to nothing, whatever its target says
        var forged = new PinnedApp("x", "Present", @"C:\Windows\System32\cmd.exe", AppKind.Shortcut);
        Assert.Null(DrawerStore.Resolve(forged, index));
    }

    [Fact]
    public void A_hand_edited_file_is_cleaned_when_it_is_read()
    {
        File.WriteAllText(_dir.File("drawer.json"), """
            { "version": 1, "pinned": [
              { "id": "1", "name": "Good", "target": "C:\\a.lnk", "kind": "Shortcut" },
              { "id": "2", "name": "", "target": "C:\\b.lnk", "kind": "Shortcut" },
              { "id": "3", "name": "No target", "target": "", "kind": "Shortcut" },
              { "id": "4", "name": "good", "target": "c:\\A.LNK", "kind": "Shortcut" },
              { "id": "5", "name": "Bad\u0007Name", "target": "C:\\c.lnk", "kind": "Url" },
              null
            ] }
            """);
        var s = Open();
        Assert.Equal(new[] { "Good", "Bad Name" }, s.Pinned.Select(p => p.Name));
    }
}

public class PostBoxTests : IDisposable
{
    private readonly TempFolder _dir = new();
    private readonly FakeScheduler _clock = new();
    private DateTimeOffset _now = new(2026, 11, 17, 10, 0, 0, TimeSpan.Zero);
    public void Dispose() => _dir.Dispose();

    private PostBox Open(int max = 100)
    {
        var p = new PostBox(_dir.File("post.json"), _clock, clock: () => _now) { MaxLetters = max };
        p.Load();
        return p;
    }

    [Fact]
    public void Letters_arrive_newest_first_and_unread()
    {
        var p = Open();
        p.Add("Hotkeys", "Ctrl+Alt+D is taken", "Another program has it.", LetterKind.Warning);
        _now = _now.AddMinutes(1);
        p.Add("Calendar", "Dentist", "At 14:30");
        Assert.Equal(new[] { "Dentist", "Ctrl+Alt+D is taken" }, p.Letters.Select(l => l.Title));
        Assert.Equal(2, p.Unread);
        Assert.All(p.Letters, l => Assert.False(l.Read));
    }

    [Fact]
    public void Reading_and_dismissing_change_the_unread_count()
    {
        var p = Open();
        var a = p.Add("S", "One")!;
        var b = p.Add("S", "Two")!;
        p.Add("S", "Three");
        Assert.True(p.MarkRead(a.Id));
        Assert.False(p.MarkRead(a.Id));
        Assert.Equal(2, p.Unread);
        Assert.True(p.Dismiss(b.Id));
        Assert.Equal(2, p.Letters.Count);
        Assert.True(p.MarkAllRead());
        Assert.Equal(0, p.Unread);
        p.DismissAll();
        Assert.Empty(p.Letters);
    }

    [Fact]
    public void Letters_about_the_same_thing_are_grouped_into_one_with_a_count()
    {
        var p = Open();
        var first = p.Add("Hotkeys", "Could not take Ctrl+Alt+D", "", LetterKind.Warning, group: "hotkey:drawer")!;
        p.MarkRead(first.Id);
        p.Add("Other", "Something else");
        var again = p.Add("Hotkeys", "Could not take Ctrl+Alt+D", "Still taken.", LetterKind.Warning, group: "hotkey:drawer")!;
        Assert.Equal(2, p.Letters.Count);
        Assert.Equal(first.Id, again.Id);
        Assert.Equal(2, again.Count);
        Assert.False(again.Read);                               // it is news again
        Assert.Equal("Could not take Ctrl+Alt+D", p.Letters[0].Title);   // and it is on top
    }

    [Fact]
    public void The_oldest_read_letters_go_first_when_the_box_is_full()
    {
        var p = Open(max: 3);
        var a = p.Add("S", "A")!;
        p.Add("S", "B");
        p.Add("S", "C");
        p.MarkRead(a.Id);
        p.Add("S", "D");
        Assert.Equal(new[] { "D", "C", "B" }, p.Letters.Select(l => l.Title));
        p.Add("S", "E");                                         // nothing read now: the oldest of all goes
        Assert.Equal(new[] { "E", "D", "C" }, p.Letters.Select(l => l.Title));
    }

    [Fact]
    public void A_post_box_that_is_off_takes_no_letters()
    {
        var p = Open();
        p.Enabled = false;
        Assert.Null(p.Add("S", "Nope"));
        Assert.Empty(p.Letters);
    }

    [Fact]
    public void Letter_text_is_cleaned_and_limited_and_an_empty_title_is_refused()
    {
        var p = Open();
        var l = p.Add("S\0ource", new string('x', 500) + "\n", "line1\r\nline2\u0007", LetterKind.Info)!;
        Assert.Equal(PostBox.TitleLength, l.Title.Length);
        Assert.Equal("S ource", l.Source);
        Assert.Equal("line1\nline2", l.Body);
        Assert.Null(p.Add("S", "   \n  "));
    }

    [Fact]
    public void Letters_are_remembered_across_runs_and_arrival_is_announced()
    {
        var p = Open();
        Letter? heard = null;
        p.Arrived += l => heard = l;
        p.Add("S", "Remember me", "body", LetterKind.Error);
        Assert.Equal("Remember me", heard?.Title);
        p.Flush();

        var again = Open();
        Assert.Equal("Remember me", again.Letters[0].Title);
        Assert.Equal(LetterKind.Error, again.Letters[0].Kind);
        Assert.False(again.Letters[0].Read);
    }
}

public class MemoStoreTests : IDisposable
{
    private readonly TempFolder _dir = new();
    private readonly FakeScheduler _clock = new();
    public void Dispose() => _dir.Dispose();

    private MemoStore Open(double seconds = 2)
    {
        var m = new MemoStore(_dir.File("memo.json"), _clock, saveDelay: TimeSpan.FromSeconds(seconds));
        m.Load();
        return m;
    }

    [Fact]
    public void A_new_pad_has_one_empty_page()
    {
        var m = Open();
        Assert.Single(m.Pages);
        Assert.Equal("Empty page", MemoStore.TitleOf(m.Current));
    }

    [Fact]
    public void Typing_is_saved_a_moment_after_the_last_keystroke_and_not_before()
    {
        var m = Open();
        m.SetText("h");
        _clock.Advance(TimeSpan.FromSeconds(1.5));
        m.SetText("hello");                                    // another keystroke: the wait starts again
        _clock.Advance(TimeSpan.FromSeconds(1.5));
        Assert.False(File.Exists(_dir.File("memo.json")));
        Assert.True(m.HasUnsavedChanges);
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.True(File.Exists(_dir.File("memo.json")));
        Assert.False(m.HasUnsavedChanges);
        Assert.Equal("hello", Open().Current.Text);
    }

    [Fact]
    public void Closing_or_exiting_flushes_what_is_waiting()
    {
        var m = Open();
        m.SetText("unsaved");
        m.Dispose();
        Assert.Equal("unsaved", Open().Current.Text);
    }

    [Fact]
    public void Pages_can_be_added_turned_to_and_removed_and_the_pad_never_ends_up_with_none()
    {
        var m = Open();
        m.SetText("first");
        Assert.True(m.AddPage());
        m.SetText("second");
        Assert.True(m.AddPage());
        m.SetText("third");
        Assert.Equal(3, m.Pages.Count);
        Assert.Equal(2, m.CurrentIndex);

        m.Select(0);
        Assert.Equal("first", m.Current.Text);
        m.DeletePage(0);
        Assert.Equal(new[] { "second", "third" }, m.Pages.Select(p => p.Text));
        Assert.Equal(0, m.CurrentIndex);

        m.DeletePage(0);
        m.DeletePage(0);
        Assert.Single(m.Pages);
        Assert.Equal(string.Empty, m.Current.Text);
    }

    [Fact]
    public void The_page_being_read_and_the_pages_are_remembered()
    {
        var m = Open();
        m.SetText("one");
        m.AddPage();
        m.SetText("two");
        m.Select(0);
        m.Flush();
        var again = Open();
        Assert.Equal(2, again.Pages.Count);
        Assert.Equal(0, again.CurrentIndex);
        Assert.Equal("two", again.Pages[1].Text);
    }

    [Fact]
    public void Page_titles_come_from_the_first_line_with_something_on_it()
    {
        var m = Open();
        m.SetText("\n\n   Shopping list   \nmilk");
        Assert.Equal("Shopping list", MemoStore.TitleOf(m.Current));
        m.SetText(new string('w', 100));
        Assert.Equal(40, MemoStore.TitleOf(m.Current).Length);
    }

    [Fact]
    public void Text_is_stored_with_plain_new_lines_and_without_control_characters()
    {
        var m = Open();
        m.SetText("a\r\nb\rc\u0000d");
        Assert.Equal("a\nb\ncd", m.Current.Text);
    }

    [Fact]
    public void Pages_are_limited_in_number_and_in_size()
    {
        var m = Open();
        for (var i = 0; i < MemoStore.MaxPages + 5; i++) m.AddPage();
        Assert.Equal(MemoStore.MaxPages, m.Pages.Count);
        m.SetText(new string('x', MemoStore.MaxLength + 500));
        Assert.Equal(MemoStore.MaxLength, m.Current.Text.Length);
    }

    [Fact]
    public void Text_in_other_scripts_and_emoji_survives_a_round_trip()
    {
        var m = Open();
        var text = "日本語のメモ — café — \U0001F680 \U0001F469\u200D\U0001F4BB — العربية";
        m.SetText(text);
        m.Flush();
        Assert.Equal(text, Open().Current.Text);
        Assert.Equal(text, new UTF8Encoding(false).GetString(new UTF8Encoding(false).GetBytes(text)));
    }
}

public class CalendarStoreTests : IDisposable
{
    private readonly TempFolder _dir = new();
    private readonly FakeScheduler _clock = new();
    public void Dispose() => _dir.Dispose();

    private static readonly DateOnly Day = new(2026, 11, 17);

    private CalendarStore Open()
    {
        var c = new CalendarStore(_dir.File("calendar.json"), _clock);
        c.Load();
        return c;
    }

    [Fact]
    public void Events_of_a_day_come_all_day_ones_first_then_by_time()
    {
        var c = Open();
        c.AddEvent(Day, "Late", new TimeOnly(18, 0));
        c.AddEvent(Day, "Early", new TimeOnly(8, 30));
        c.AddEvent(Day, "Birthday");
        c.AddEvent(Day.AddDays(1), "Tomorrow");
        Assert.Equal(new[] { "Birthday", "Early", "Late" }, c.EventsOn(Day).Select(e => e.Title));
    }

    [Fact]
    public void An_event_needs_a_title_and_an_end_must_be_after_its_start()
    {
        var c = Open();
        Assert.Null(c.AddEvent(Day, "   "));
        var e = c.AddEvent(Day, "Meeting", new TimeOnly(10, 0), new TimeOnly(9, 0), reminderMinutes: 15)!;
        Assert.Null(e.End);
        Assert.Equal(15, e.ReminderMinutes);
        var allDay = c.AddEvent(Day, "Holiday", reminderMinutes: 15)!;
        Assert.Null(allDay.ReminderMinutes);                     // an all-day event has no time to count back from
    }

    [Fact]
    public void Events_can_be_changed_and_deleted()
    {
        var c = Open();
        var e = c.AddEvent(Day, "Draft", new TimeOnly(9, 0))!;
        var changed = c.UpdateEvent(e with { Title = "Final", Notes = "bring slides", Start = new TimeOnly(11, 0) })!;
        Assert.Equal("Final", changed.Title);
        Assert.Equal("Final", c.EventsOn(Day)[0].Title);
        Assert.Null(c.UpdateEvent(e with { Id = "nope" }));
        Assert.True(c.DeleteEvent(e.Id));
        Assert.False(c.DeleteEvent(e.Id));
        Assert.Empty(c.EventsOn(Day));
    }

    [Fact]
    public void Things_to_do_can_be_added_ticked_edited_and_removed()
    {
        var c = Open();
        var a = c.AddTodo("Buy milk", Day)!;
        var b = c.AddTodo("Someday")!;
        Assert.Equal(new[] { "Buy milk" }, c.TodosOn(Day).Select(t => t.Text));
        Assert.Equal(new[] { "Someday" }, c.UndatedTodos.Select(t => t.Text));
        Assert.True(c.SetTodoDone(a.Id, true));
        Assert.False(c.SetTodoDone(a.Id, true));
        Assert.True(c.TodosOn(Day)[0].Done);
        Assert.True(c.UpdateTodoText(b.Id, "Much later"));
        Assert.False(c.UpdateTodoText(b.Id, "  "));
        Assert.True(c.DeleteTodo(a.Id));
        Assert.Null(c.AddTodo(" "));
    }

    [Fact]
    public void A_note_can_be_kept_for_any_day_and_an_empty_note_removes_it()
    {
        var c = Open();
        c.SetNote(Day, "Remember the passport");
        Assert.Equal("Remember the passport", c.NoteFor(Day));
        Assert.Equal(string.Empty, c.NoteFor(Day.AddDays(1)));
        c.SetNote(Day, "  \n ");
        Assert.Equal(string.Empty, c.NoteFor(Day));
    }

    [Fact]
    public void The_month_grid_knows_which_days_have_something_on()
    {
        var c = Open();
        c.AddEvent(new DateOnly(2026, 11, 3), "E");
        c.AddTodo("open", new DateOnly(2026, 11, 9));
        var done = c.AddTodo("done", new DateOnly(2026, 11, 10))!;
        c.SetTodoDone(done.Id, true);
        c.SetNote(new DateOnly(2026, 11, 20), "n");
        c.AddEvent(new DateOnly(2026, 12, 1), "other month");
        Assert.Equal(new[] { 3, 9, 20 }, c.DaysWithContent(2026, 11).OrderBy(d => d));
    }

    [Fact]
    public void Everything_is_remembered_across_runs()
    {
        var c = Open();
        c.AddEvent(Day, "Review", new TimeOnly(14, 30), new TimeOnly(15, 15), "agenda; items, more", 10);
        c.AddTodo("File taxes", Day);
        c.SetNote(Day, "multi\nline");
        c.Flush();

        var again = Open();
        var e = again.EventsOn(Day).Single();
        Assert.Equal(new TimeOnly(14, 30), e.Start);
        Assert.Equal(new TimeOnly(15, 15), e.End);
        Assert.Equal("agenda; items, more", e.Notes);
        Assert.Equal(10, e.ReminderMinutes);
        Assert.Equal("File taxes", again.TodosOn(Day).Single().Text);
        Assert.Equal("multi\nline", again.NoteFor(Day));
    }

    [Fact]
    public void A_hand_edited_file_has_what_cannot_be_used_left_out()
    {
        File.WriteAllText(_dir.File("calendar.json"), """
            { "events": [
                { "id": "a", "date": "2026-11-17", "start": null, "title": "Fine" },
                { "id": "b", "date": "2026-11-17", "title": "" },
                { "id": "a", "date": "2026-11-18", "title": "Same id" },
                null ],
              "todos": [ { "id": "t", "text": "x\u0007y", "done": false }, { "id": "u", "text": "" } ],
              "notes": { "2026-11-17": "ok", "not a date": "ignored", "2026-11-18": "   " } }
            """);
        var c = Open();
        Assert.Equal(2, c.Events.Count);
        Assert.NotEqual(c.Events[0].Id, c.Events[1].Id);
        Assert.Equal("x y", c.Todos.Single().Text);
        Assert.Equal("ok", c.NoteFor(new DateOnly(2026, 11, 17)));
        Assert.Equal(string.Empty, c.NoteFor(new DateOnly(2026, 11, 18)));
    }

    [Fact]
    public void Reminders_fall_due_between_two_moments_and_only_once()
    {
        var c = Open();
        c.AddEvent(Day, "Dentist", new TimeOnly(14, 30), reminderMinutes: 15);
        var at = new DateTime(2026, 11, 17, 14, 15, 0);
        Assert.Empty(c.DueReminders(at.AddMinutes(-5), at.AddSeconds(-1)));
        Assert.Single(c.DueReminders(at.AddMinutes(-5), at));
        Assert.Empty(c.DueReminders(at, at.AddHours(1)));       // the start of the window is not included
    }

    // ------------------------------------------------------------------------------------------------------------------------------- iCalendar

    [Fact]
    public void The_export_is_a_well_formed_icalendar_file()
    {
        var c = Open();
        c.AddEvent(Day, "Holiday");
        c.AddEvent(Day, "Review, part 1; draft", new TimeOnly(14, 30), new TimeOnly(15, 0), "line one\nline two \\ done", 15);
        var todo = c.AddTodo("File taxes", Day)!;
        c.SetTodoDone(todo.Id, true);
        c.SetNote(Day, "A note");
        var ics = c.ExportIcs(new DateTimeOffset(2026, 11, 17, 9, 0, 0, TimeSpan.Zero));

        Assert.StartsWith("BEGIN:VCALENDAR\r\nVERSION:2.0\r\n", ics);
        Assert.EndsWith("END:VCALENDAR\r\n", ics);
        Assert.Contains("DTSTART;VALUE=DATE:20261117\r\n", ics);
        Assert.Contains("DTEND;VALUE=DATE:20261118\r\n", ics);
        Assert.Contains("DTSTART:20261117T143000\r\n", ics);
        Assert.Contains("DTEND:20261117T150000\r\n", ics);
        Assert.Contains("DTSTAMP:20261117T090000Z\r\n", ics);
        Assert.Contains("SUMMARY:Review\\, part 1\\; draft\r\n", ics);
        Assert.Contains("DESCRIPTION:line one\\nline two \\\\ done\r\n", ics);
        Assert.Contains("BEGIN:VALARM\r\nACTION:DISPLAY\r\nDESCRIPTION:Review\\, part 1\\; draft\r\nTRIGGER:-PT15M\r\nEND:VALARM\r\n", ics);
        Assert.Contains("BEGIN:VTODO", ics);
        Assert.Contains("STATUS:COMPLETED\r\n", ics);
        Assert.Contains("DUE;VALUE=DATE:20261117\r\n", ics);
        Assert.Contains("BEGIN:VJOURNAL", ics);
        Assert.Equal(ics.Split("\r\n").Count(l => l.StartsWith("BEGIN:")), ics.Split("\r\n").Count(l => l.StartsWith("END:")));
        Assert.DoesNotContain("\n", ics.Replace("\r\n", string.Empty));       // every line ends with CR LF
    }

    [Fact]
    public void Long_lines_are_folded_at_75_bytes_without_breaking_a_character_and_unfold_to_the_original()
    {
        var title = string.Concat(Enumerable.Repeat("Ünïcödé 日本語 \U0001F680 ", 12));
        var c = Open();
        c.AddEvent(Day, title);
        var ics = c.ExportIcs(DateTimeOffset.UtcNow);
        foreach (var physical in ics.Split("\r\n"))
            Assert.True(Encoding.UTF8.GetByteCount(physical) <= 75, $"line of {Encoding.UTF8.GetByteCount(physical)} bytes");
        var unfolded = ics.Replace("\r\n ", string.Empty);
        Assert.Contains("SUMMARY:" + IcsWriter.Escape(title.Trim()) + "\r\n", unfolded);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- reminders into the post box

    private (CalendarStore Calendar, PostBox Post, ReminderService Reminders) Wire(Func<DateTime> now)
    {
        var cal = Open();
        var post = new PostBox(_dir.File("post.json"), _clock);
        post.Load();
        return (cal, post, new ReminderService(cal, post, _clock, now));
    }

    [Fact]
    public void A_reminder_that_falls_due_puts_one_letter_in_the_post_box()
    {
        var now = new DateTime(2026, 11, 17, 14, 0, 0);
        var (cal, post, reminders) = Wire(() => now);
        cal.AddEvent(Day, "Dentist", new TimeOnly(14, 30), notes: "Bring the form", reminderMinutes: 15);
        reminders.Check();
        Assert.Empty(post.Letters);
        now = new DateTime(2026, 11, 17, 14, 16, 0);
        Assert.Equal(1, reminders.Check());
        Assert.Equal(1, post.Letters.Count);
        Assert.Equal("Dentist", post.Letters[0].Title);
        Assert.Contains("14:30", post.Letters[0].Body);
        Assert.Contains("Bring the form", post.Letters[0].Body);
        Assert.Equal("Calendar", post.Letters[0].Source);
        Assert.Equal(0, reminders.Check());                      // not again
        now = new DateTime(2026, 11, 17, 15, 0, 0);
        Assert.Equal(0, reminders.Check());
    }

    [Fact]
    public void A_reminder_that_came_due_while_the_desk_was_closed_is_still_given_but_not_an_old_one_and_not_twice()
    {
        var now = new DateTime(2026, 11, 17, 8, 0, 0);
        var (cal, post, reminders) = Wire(() => now);
        cal.AddEvent(Day, "Recent", new TimeOnly(9, 0), reminderMinutes: 0);
        cal.AddEvent(Day, "Ancient", new TimeOnly(1, 0), reminderMinutes: 0);
        cal.Flush();

        now = new DateTime(2026, 11, 17, 10, 0, 0);               // the desk was not running between 8 and 10
        var (cal2, post2, reminders2) = Wire(() => now);
        Assert.Equal(1, reminders2.Check());
        Assert.Equal("Recent", post2.Letters.Single().Title);

        now = now.AddMinutes(30);
        cal2.Flush();                                              // and after another restart it is not given again
        var (_, post3, reminders3) = Wire(() => now);
        Assert.Equal(0, reminders3.Check());
        Assert.Empty(post3.Letters.Where(l => l.Title == "Recent" && l.Count > 1));
    }

    [Fact]
    public void A_clock_set_back_does_not_repeat_reminders()
    {
        var now = new DateTime(2026, 11, 17, 14, 20, 0);
        var (cal, post, reminders) = Wire(() => now);
        cal.AddEvent(Day, "Once", new TimeOnly(14, 30), reminderMinutes: 15);
        Assert.Equal(1, reminders.Check());
        now = new DateTime(2026, 11, 17, 12, 0, 0);               // the clock went back two hours
        Assert.Equal(0, reminders.Check());
        now = new DateTime(2026, 11, 17, 14, 21, 0);
        Assert.Equal(1, reminders.Check());                        // the same moment is reached again: that is a different pass, and the letter is grouped
        Assert.Single(post.Letters);
    }
}
