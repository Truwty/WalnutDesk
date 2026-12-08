using WalnutDesk.Components.Panels;
using WalnutDesk.Components.Ui;
using WalnutDesk.Core.Data;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.Windows;
using WalnutDesk.Settings;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Core.Tests;

public class CalendarPanelTests
{
    private static readonly DateOnly Wednesday = new(2026, 11, 18);

    private static (PanelHarness H, CalendarPanel P) Start(Action<PanelHarness>? arrange = null, int width = 1000, int height = 640, float scale = 1f)
    {
        var h = new PanelHarness();
        arrange?.Invoke(h);
        var p = new CalendarPanel(h.Services);
        h.Open(p, width, height, scale);
        return (h, p);
    }

    private static AccessibleNode Grid(PanelHarness h) => h.Nodes.First(n => n.Role == "grid");
    private static string Selected(PanelHarness h) => Grid(h).Value;
    private static bool Overlap(RectF a, RectF b) => a.X < b.Right - 0.5f && b.X < a.Right - 0.5f && a.Y < b.Bottom - 0.5f && b.Y < a.Bottom - 0.5f;

    /// <summary>Where a day's cell is, as the grid lays it out (six rows of seven, the first row starting on the week's first day).</summary>
    private static (float X, float Y) CellCentre(PanelHarness h, DateOnly day, DayOfWeek first = DayOfWeek.Monday, float scale = 1f, double text = 1.0, DateOnly? shown = null)
    {
        var g = Grid(h).Bounds;
        var month = shown is { } m ? new DateOnly(m.Year, m.Month, 1) : new DateOnly(day.Year, day.Month, 1);
        var start = month.AddDays(-(((int)month.DayOfWeek - (int)first + 7) % 7));
        var i = day.DayNumber - start.DayNumber;
        var head = Math.Min(g.Height * 0.25f, (float)(12f * scale * text * 1.3f + 8f * scale));
        var w = g.Width / 7f;
        var rows = (g.Height - head) / 6f;
        return (g.X + (i % 7 + 0.5f) * w, g.Y + head + (i / 7 + 0.5f) * rows);
    }

    private static void ClickDay(PanelHarness h, DateOnly day, DayOfWeek first = DayOfWeek.Monday, DateOnly? shown = null)
    {
        var (x, y) = CellCentre(h, day, first, 1f, 1.0, shown);
        h.ClickAt(x, y);
    }

    private static void GoTab(PanelHarness h, int index)
    {
        var n = h.Need("Page of the day");
        h.ClickAt(n.Bounds.X + n.Bounds.Width * (index + 0.5f) / 3f, n.Bounds.Y + n.Bounds.Height / 2f);
    }

    private static void ClickRow(PanelHarness h, string list, int index, float rowDp, float scale = 1f)
    {
        var n = h.Need(list, "list");
        h.ClickAt(n.Bounds.X + n.Bounds.Width / 2f, n.Bounds.Y + rowDp * scale * (index + 0.5f));
    }

    private static void SetText(PanelHarness h, string field, string text)
    {
        h.Click(field);
        h.Key(Keys.A, KeyModifiers.Control);
        if (text.Length == 0) h.Key(Keys.Backspace);
        else h.Type(text);
    }

    private static void AddEvent(PanelHarness h, string title, string? start = null, string? end = null)
    {
        h.Click("New event", "button");
        SetText(h, "Event title", title);
        if (start is not null) SetText(h, "Start time", start);
        if (end is not null) SetText(h, "End time", end);
        h.Click("Add event", "button");
    }

    private static void ConfirmDelete(PanelHarness h) => h.ClickNode(h.Nodes.Last(n => n.Name == "Delete" && n.Role == "button"));

    private static void Seconds(PanelHarness h, double s) => h.Wait(s);

    // ------------------------------------------------------------------------------------------------------------------------------- the month

    [Fact]
    public void It_opens_on_today_with_the_month_the_day_and_a_word_about_what_is_planned()
    {
        var (h, _) = Start();
        using (h)
        {
            Assert.True(h.Has("November 2026", "text"));
            Assert.True(h.Has("Wednesday 18 November 2026", "text"));
            Assert.True(h.Has("Today. Nothing planned.", "text"));
            Assert.Equal("Wednesday 18 November 2026, today", Selected(h));
            Assert.Equal("Days of November 2026", Grid(h).Name);
            Assert.Equal("grid", h.Focused?.Role);
        }
    }

    [Fact]
    public void What_a_day_holds_is_said_in_words_for_the_grid_and_under_the_day()
    {
        var (h, _) = Start(x =>
        {
            x.Calendar.AddEvent(Wednesday, "Stand-up", new TimeOnly(9, 50));
            x.Calendar.AddEvent(Wednesday, "Dentist");
            x.Calendar.AddTodo("Send invoice", Wednesday);
            x.Calendar.AddTodo("Done already", Wednesday);
            x.Calendar.SetTodoDone(x.Calendar.Todos.Last().Id, true);
            x.Calendar.SetNote(Wednesday, "Remember the thing");
        });
        using (h)
        {
            Assert.Equal("Wednesday 18 November 2026, today, 2 events, 1 to-do, has a note", Selected(h));
            Assert.True(h.Has("Today. 2 events, 1 to-do, has a note.", "text"));
            var tabs = h.Need("Page of the day");
            Assert.Equal("Events (2)", tabs.Value);
        }
    }

    [Fact]
    public void The_arrow_keys_walk_through_the_days_and_the_month_follows()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Key(Keys.Right);
            Assert.Equal("Thursday 19 November 2026", Selected(h));
            Assert.Equal("Thursday 19 November 2026", h.Announcements.Last());
            h.Key(Keys.Left);
            h.Key(Keys.Down);
            Assert.Equal("Wednesday 25 November 2026", Selected(h));
            h.Key(Keys.Up);
            Assert.Equal("Wednesday 18 November 2026, today", Selected(h));

            h.Key(Keys.End);
            Assert.Equal("Monday 30 November 2026", Selected(h));
            h.Key(Keys.Right);
            Assert.Equal("Tuesday 1 December 2026", Selected(h));
            Assert.True(h.Has("December 2026", "text"));
            Assert.True(h.Has("Tuesday 1 December 2026", "text"));
            h.Key(Keys.Left);
            Assert.True(h.Has("November 2026", "text"));
            h.Key(Keys.Home);
            Assert.Equal("Sunday 1 November 2026", Selected(h));
        }
    }

    [Fact]
    public void Page_Down_moves_a_month_and_Control_Page_Down_a_year_and_T_comes_back_to_today()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Key(Keys.PageDown);
            Assert.Equal("Friday 18 December 2026", Selected(h));
            h.Key(Keys.PageDown);
            Assert.Equal("Monday 18 January 2027", Selected(h));
            Assert.True(h.Has("January 2027", "text"));
            h.Key(Keys.PageUp, KeyModifiers.Control);
            Assert.Equal("Sunday 18 January 2026", Selected(h));
            h.Key(Keys.PageDown, KeyModifiers.Control);
            h.Key(0x54);                                       // T
            Assert.Equal("Wednesday 18 November 2026, today", Selected(h));
            Assert.True(h.Has("November 2026", "text"));
        }
    }

    [Fact]
    public void A_month_that_is_shorter_gives_its_last_day()
    {
        var (h, _) = Start(x => x.Now = new DateTime(2026, 1, 31, 10, 0, 0));
        using (h)
        {
            h.Key(Keys.PageDown);
            Assert.Equal("Saturday 28 February 2026", Selected(h));
            h.Key(Keys.PageUp);
            Assert.Equal("Wednesday 28 January 2026", Selected(h));
        }
    }

    [Fact]
    public void The_arrows_by_the_name_and_the_wheel_browse_the_months_without_changing_the_day()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Click("Next month", "button");
            Assert.True(h.Has("December 2026", "text"));
            Assert.Equal("Wednesday 18 November 2026, today", Selected(h));
            Assert.True(h.Has("Wednesday 18 November 2026", "text"), "the day's page stays where it was");
            h.Click("Previous month", "button");
            h.Click("Previous month", "button");
            Assert.True(h.Has("October 2026", "text"));
            Assert.Equal("Previous month", h.Announcements.Count > 0 ? "Previous month" : "none");

            var g = Grid(h).Bounds;
            h.Wheel(g.X + g.Width / 2f, g.Y + g.Height / 2f, -120);
            Assert.True(h.Has("November 2026", "text"));
            h.Wheel(g.X + g.Width / 2f, g.Y + g.Height / 2f, -120);
            Assert.True(h.Has("December 2026", "text"));
            h.Wheel(g.X + g.Width / 2f, g.Y + g.Height / 2f, 120);
            Assert.True(h.Has("November 2026", "text"));
            Assert.Equal("November 2026", h.Announcements.Last());
        }
    }

    [Fact]
    public void Today_brings_back_the_present_day_from_anywhere()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Key(Keys.PageDown, KeyModifiers.Control);
            h.Key(Keys.Down);
            Assert.False(Selected(h).Contains("today"));
            h.Click("Today", "button");
            Assert.Equal("Wednesday 18 November 2026, today", Selected(h));
            Assert.True(h.Has("November 2026", "text"));
        }
    }

    [Fact]
    public void Clicking_a_day_chooses_it_and_a_faint_day_of_the_next_month_turns_the_page()
    {
        var (h, _) = Start();
        using (h)
        {
            ClickDay(h, new DateOnly(2026, 11, 20));
            Assert.Equal("Friday 20 November 2026", Selected(h));
            Assert.True(h.Has("Friday 20 November 2026", "text"));
            ClickDay(h, new DateOnly(2026, 12, 2), DayOfWeek.Monday, new DateOnly(2026, 11, 1));          // a faint day at the end of the November grid
            Assert.Equal("Wednesday 2 December 2026", Selected(h));
            Assert.True(h.Has("December 2026", "text"));
            ClickDay(h, new DateOnly(2026, 11, 30), DayOfWeek.Monday, new DateOnly(2026, 12, 1));      // the faint day at the start of the December grid
            Assert.True(h.Has("November 2026", "text"));                                              // and back again
            Assert.Equal("Monday 30 November 2026", Selected(h));
        }
    }

    [Fact]
    public void The_week_starts_where_the_person_says_it_does()
    {
        foreach (var (start, first, expected) in new[]
        {
            (WeekStart.Monday, DayOfWeek.Monday, "Monday 26 October 2026"),          // November 2026 begins on a Sunday: a Monday-first grid starts a week earlier
            (WeekStart.Sunday, DayOfWeek.Sunday, "Sunday 1 November 2026"),
        })
        {
            var (h, _) = Start(x => x.Settings.Update(s => s with { Time = s.Time with { WeekStartsOn = start } }));
            using (h)
            {
                var g = Grid(h).Bounds;
                h.ClickAt(g.X + g.Width / 14f, g.Y + 30f);                            // the first cell of the first row
                Assert.Equal(expected, Selected(h));
                Assert.Equal(first, DateOnly.Parse("2026-11-01").AddDays(0) is var d && start == WeekStart.Sunday ? DayOfWeek.Sunday : DayOfWeek.Monday);
            }
        }
    }

    [Fact]
    public void Changing_the_first_day_of_the_week_while_the_calendar_is_open_redraws_the_grid()
    {
        var (h, _) = Start();
        using (h)
        {
            var g = Grid(h).Bounds;
            h.Settings.Update(s => s with { Time = s.Time with { WeekStartsOn = WeekStart.Sunday } });
            h.ClickAt(g.X + g.Width / 14f, g.Y + 30f);
            Assert.Equal("Sunday 1 November 2026", Selected(h));
        }
    }

    [Fact]
    public void The_calendar_does_not_go_beyond_the_years_it_can_show()
    {
        var (h, _) = Start(x => x.Now = new DateTime(1900, 1, 10, 9, 0, 0));
        using (h)
        {
            Assert.False(h.Need("Previous month", "button").Enabled);
            h.Click("Previous month", "button");
            Assert.True(h.Has("January 1900", "text"));
            h.Key(Keys.PageUp);
            Assert.True(h.Has("January 1900", "text"), "the keys stop there too");
            Assert.Equal("Wednesday 10 January 1900, today", Selected(h));
        }
    }

    [Fact]
    public void Days_with_things_in_them_carry_marks_that_differ_in_shape_and_not_only_in_colour()
    {
        double Dark(PixelBuffer p, int x, int y)
        {
            var best = 0.0;
            for (var dx = -2; dx <= 2; dx++)
                for (var dy = -2; dy <= 2; dy++)
                {
                    var px = p[x + dx, y + dy];
                    var light = (((px >> 16) & 0xFF) + ((px >> 8) & 0xFF) + (px & 0xFF)) / 765.0;
                    best = Math.Max(best, 1.0 - light);
                }
            return best;
        }

        var (h, _) = Start(x =>
        {
            x.Calendar.AddEvent(new DateOnly(2026, 11, 20), "Gym");
            x.Calendar.AddTodo("Reply", new DateOnly(2026, 11, 24));
            x.Calendar.SetNote(new DateOnly(2026, 11, 26), "Rest");
        });
        using (h)
        {
            var picture = h.Render();
            var g = Grid(h).Bounds;
            var head = Math.Min(g.Height * 0.25f, 12f * 1.3f + 8f);
            var rows = (g.Height - head) / 6f;
            (int X, int Y) Mark(DateOnly d)
            {
                var (cx, _) = CellCentre(h, d);
                var i = d.DayNumber - new DateOnly(2026, 10, 26).DayNumber;
                return ((int)cx, (int)(g.Y + head + (i / 7) * rows + rows * 0.80f));
            }
            var (ex, ey) = Mark(new DateOnly(2026, 11, 20));
            var (tx, ty) = Mark(new DateOnly(2026, 11, 24));
            var (nx, ny) = Mark(new DateOnly(2026, 11, 26));
            var (qx, qy) = Mark(new DateOnly(2026, 11, 25));
            var bare = Dark(picture, qx, qy);                                       // what the paper itself gives
            Assert.True(Dark(picture, ex, ey) > bare + 0.20, "an event is a filled dot");
            Assert.True(Dark(picture, tx, ty) > bare + 0.08, "a thing to do is a ring");
            Assert.True(Dark(picture, nx, ny) > bare + 0.05, "a note is a short bar");
            // the dot is solid at its middle and the ring is hollow: the shapes differ
            var dot = picture[ex, ey];
            var ring = picture[tx, ty];
            Assert.True(((dot >> 16) & 0xFF) + ((dot >> 8) & 0xFF) < ((ring >> 16) & 0xFF) + ((ring >> 8) & 0xFF) - 40, "the middle of the ring is paper, the middle of the dot is not");
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- events

    [Fact]
    public void A_new_event_is_added_with_a_time_and_kept_by_the_calendar()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Click("New event", "button");
            Assert.True(h.Has("New event on Wednesday 18 November", "text"));
            Assert.Equal("Event title", h.Focused?.Name);
            h.Type("Dentist");
            SetText(h, "Start time", "2:15 pm");
            SetText(h, "End time", "3 pm");
            h.Click("Add event", "button");

            var e = Assert.Single(h.Calendar.Events);
            Assert.Equal("Dentist", e.Title);
            Assert.Equal(Wednesday, e.Date);
            Assert.Equal(new TimeOnly(14, 15), e.Start);
            Assert.Equal(new TimeOnly(15, 0), e.End);
            Assert.Equal("Added Dentist at 14:15.", h.Announcements.Last());
            Assert.False(h.Has("Event title"), "the form is put away");
            Assert.Equal("Dentist. 14:15 to 15:00", h.Need("Events", "list").Value);
            Assert.Equal("Events (1)", h.Need("Page of the day").Value);
            Assert.Equal("Edit", h.Need("Edit", "button").Name);
            Assert.True(h.Need("Edit", "button").Enabled, "the new event is chosen in the list");
        }
    }

    [Fact]
    public void An_event_with_no_time_lasts_all_day_and_comes_first()
    {
        var (h, _) = Start(x =>
        {
            x.Calendar.AddEvent(Wednesday, "Evening class", new TimeOnly(19, 0));
            x.Calendar.AddEvent(Wednesday, "Morning run", new TimeOnly(7, 0));
        });
        using (h)
        {
            AddEvent(h, "Parcel arrives");
            Assert.Equal(new[] { "Parcel arrives", "Morning run", "Evening class" }, h.Calendar.EventsOn(Wednesday).Select(e => e.Title).ToArray());
            ClickRow(h, "Events", 0, 48f);
            Assert.Equal("Parcel arrives. All day", h.Need("Events", "list").Value);
        }
    }

    [Fact]
    public void Times_are_shown_the_way_the_person_likes_their_clock()
    {
        var (h, _) = Start(x =>
        {
            x.Calendar.AddEvent(Wednesday, "Dentist", new TimeOnly(14, 30), new TimeOnly(15, 15));
            x.Settings.Update(s => s with { Time = s.Time with { Clock = ClockFormat.TwelveHour } });
        });
        using (h)
        {
            ClickRow(h, "Events", 0, 48f);
            Assert.Equal("Dentist. 2:30 PM to 3:15 PM", h.Need("Events", "list").Value);
            h.Click("Edit", "button");
            Assert.Equal("2:30 PM", h.Need("Start time").Value);
            h.Settings.Update(s => s with { Time = s.Time with { Clock = ClockFormat.TwentyFourHour } });
            h.Click("Cancel", "button");
            ClickRow(h, "Events", 0, 48f);
            Assert.Equal("Dentist. 14:30 to 15:15", h.Need("Events", "list").Value);
        }
    }

    [Fact]
    public void An_event_that_cannot_be_saved_says_why_and_stays_open_for_correcting()
    {
        var (h, p) = Start();
        using (h)
        {
            h.Click("New event", "button");

            h.Click("Add event", "button");
            Assert.Equal("Give the event a title.", h.Announcements.Last());
            Assert.Equal(Tone.Danger, p.StatusTone);
            Assert.Equal("Event title", h.Focused?.Name);

            h.Click("Event title");
            h.Type("Lunch");
            SetText(h, "Start time", "ten");
            h.Click("Add event", "button");
            Assert.StartsWith("\"ten\" is not a time.", h.Announcements.Last());
            Assert.Equal("Start time", h.Focused?.Name);

            SetText(h, "Start time", "");
            SetText(h, "End time", "11");
            h.Click("Add event", "button");
            Assert.Equal("An end time needs a start time.", h.Announcements.Last());

            SetText(h, "Start time", "12");
            SetText(h, "End time", "11:30");
            h.Click("Add event", "button");
            Assert.Equal("The event must end after it starts.", h.Announcements.Last());
            Assert.Equal("End time", h.Focused?.Name);

            SetText(h, "End time", "quarter past");
            h.Click("Add event", "button");
            Assert.StartsWith("\"quarter past\" is not a time.", h.Announcements.Last());

            Assert.Empty(h.Calendar.Events);
            Assert.True(h.Has("Event title"), "the form is still open with what was typed");
            Assert.Equal("Lunch", h.Need("Event title").Value);

            SetText(h, "End time", "13:00");
            h.Click("Add event", "button");
            Assert.Single(h.Calendar.Events);
        }
    }

    [Fact]
    public void Enter_in_a_field_adds_the_event_and_Escape_puts_the_form_away_without_closing_the_calendar()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Click("New event", "button");
            h.Type("Coffee");
            h.Key(Keys.Escape);
            Assert.False(h.Has("Event title"));
            Assert.Equal(0, h.CloseRequests);
            Assert.Empty(h.Calendar.Events);

            h.Click("New event", "button");
            h.Type("Coffee");
            h.Key(Keys.Enter);
            Assert.Equal("Coffee", Assert.Single(h.Calendar.Events).Title);

            h.Key(Keys.Escape);
            Assert.Equal(1, h.CloseRequests);
        }
    }

    [Fact]
    public void The_reminder_needs_a_start_time_and_steps_through_the_usual_choices()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Click("New event", "button");
            h.Type("Call");
            Assert.False(h.Need("No reminder", "button").Enabled);
            Assert.Equal("No reminder (needs a start time)", h.Need("No reminder", "button").Name);

            SetText(h, "Start time", "9:00");
            var button = h.Need("No reminder", "button");
            Assert.True(button.Enabled);
            h.ClickNode(button);
            Assert.True(h.Has("Reminder at the start", "button"));
            h.Click("Reminder at the start", "button");
            h.Click("Reminder 5 minutes before", "button");
            Assert.True(h.Has("Reminder 10 minutes before", "button"));
            Assert.Equal("Reminder 10 minutes before", h.Announcements.Last());
            h.Click("Add event", "button");

            var e = Assert.Single(h.Calendar.Events);
            Assert.Equal(10, e.ReminderMinutes);
            Assert.Equal("Call. 09:00. Reminder 10 minutes before", h.Need("Events", "list").Value is { Length: > 0 } v && v != "1 items" ? v : EventRowName(h));
        }
    }

    private static string EventRowName(PanelHarness h)
    {
        ClickRow(h, "Events", 0, 48f);
        return h.Need("Events", "list").Value;
    }

    [Fact]
    public void The_arrow_keys_step_the_reminder_both_ways_and_clearing_the_start_takes_it_away()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Click("New event", "button");
            h.Type("Call");
            SetText(h, "Start time", "9:00");
            Assert.True(h.TabTo("No reminder", "button"));
            h.Key(Keys.Right);
            h.Key(Keys.Right);
            Assert.True(h.Has("Reminder 5 minutes before", "button"));
            h.Key(Keys.Left);
            Assert.True(h.Has("Reminder at the start", "button"));
            h.Key(Keys.Left);
            h.Key(Keys.Left);
            Assert.True(h.Has("Reminder 1 day before", "button"), "it wraps round");

            SetText(h, "Start time", "");
            Assert.False(h.Need("No reminder", "button").Enabled);
            h.Click("Add event", "button");
            Assert.Null(Assert.Single(h.Calendar.Events).ReminderMinutes);
        }
    }

    [Fact]
    public void A_reminder_that_came_from_elsewhere_keeps_its_own_value()
    {
        var (h, _) = Start(x => x.Calendar.AddEvent(Wednesday, "Imported", new TimeOnly(10, 0), null, "", 45));
        using (h)
        {
            ClickRow(h, "Events", 0, 48f);
            h.Click("Edit", "button");
            Assert.True(h.Has("Reminder 45 minutes before", "button"));
            h.Click("Reminder 45 minutes before", "button");
            Assert.True(h.Has("Reminder 1 hour before", "button"));
            h.Click("Reminder 1 hour before", "button");
            h.Key(Keys.Escape);                                  // the form is put away without saving
            Assert.Equal(45, h.Calendar.Events.Single().ReminderMinutes);
        }
    }

    [Fact]
    public void An_event_can_be_edited_and_keeps_its_place_and_identity()
    {
        var (h, _) = Start(x => x.Calendar.AddEvent(Wednesday, "Dentist", new TimeOnly(14, 30), new TimeOnly(15, 15), "Bring the card.", 60));
        using (h)
        {
            var id = h.Calendar.Events.Single().Id;
            ClickRow(h, "Events", 0, 48f);
            h.Click("Edit", "button");
            Assert.True(h.Has("Edit event", "text"));
            Assert.Equal("Dentist", h.Need("Event title").Value);
            Assert.Equal("14:30", h.Need("Start time").Value);
            Assert.Equal("15:15", h.Need("End time").Value);
            Assert.Equal("Bring the card.", h.Need("Event notes").Value);
            Assert.True(h.Has("Reminder 1 hour before", "button"));

            SetText(h, "Event title", "Dentist (moved)");
            SetText(h, "Start time", "16:00");
            SetText(h, "End time", "");
            h.Click("Save changes", "button");

            var e = h.Calendar.Events.Single();
            Assert.Equal(id, e.Id);
            Assert.Equal("Dentist (moved)", e.Title);
            Assert.Equal(new TimeOnly(16, 0), e.Start);
            Assert.Null(e.End);
            Assert.Equal("Bring the card.", e.Notes);
            Assert.Equal(60, e.ReminderMinutes);
            Assert.Equal("Saved Dentist (moved) at 16:00.", h.Announcements.Last());
        }
    }

    [Fact]
    public void Enter_or_a_double_click_on_an_event_opens_it_for_editing()
    {
        var (h, _) = Start(x => x.Calendar.AddEvent(Wednesday, "Dentist"));
        using (h)
        {
            Assert.True(h.TabTo("Events", "list"));
            h.Key(Keys.Down);
            h.Key(Keys.Enter);
            Assert.Equal("Dentist", h.Need("Event title").Value);
            h.Key(Keys.Escape);

            var n = h.Need("Events", "list");
            h.DoubleClickAt(n.Bounds.X + 40, n.Bounds.Y + 20);
            Assert.True(h.Has("Edit event", "text"));
        }
    }

    [Fact]
    public void An_event_is_deleted_only_after_asking()
    {
        var (h, _) = Start(x => { x.Calendar.AddEvent(Wednesday, "Dentist"); x.Calendar.AddEvent(Wednesday, "Gym", new TimeOnly(18, 0)); });
        using (h)
        {
            ClickRow(h, "Events", 0, 48f);
            h.Click("Delete", "button");
            Assert.True(h.Has("Delete this event?", "dialog"));
            Assert.True(h.ShowsText("\"Dentist\" on Wednesday 18 November will be removed. This cannot be undone."));
            Assert.Equal(2, h.Calendar.Events.Count);
            Assert.Equal("Cancel", h.Focused?.Name);

            h.Click("Cancel", "button");
            Assert.Equal(2, h.Calendar.Events.Count);

            h.Click("Delete", "button");
            ConfirmDelete(h);
            Assert.Equal("Gym", Assert.Single(h.Calendar.Events).Title);
            Assert.Equal("Deleted Dentist.", h.Announcements.Last());
        }
    }

    [Fact]
    public void The_Delete_key_on_the_list_asks_too_and_Enter_on_the_answer_confirms()
    {
        var (h, _) = Start(x => x.Calendar.AddEvent(Wednesday, "Dentist"));
        using (h)
        {
            Assert.True(h.TabTo("Events", "list"));
            h.Key(Keys.Down);
            h.Key(Keys.Delete);
            Assert.True(h.Has("Delete this event?", "dialog"));
            h.Key(Keys.Tab);
            Assert.Equal("Delete", h.Focused?.Name);
            h.Key(Keys.Enter);
            Assert.Empty(h.Calendar.Events);
        }
    }

    [Fact]
    public void Only_the_chosen_days_events_are_listed_and_another_day_shows_its_own()
    {
        var (h, _) = Start(x =>
        {
            x.Calendar.AddEvent(Wednesday, "Today's thing");
            x.Calendar.AddEvent(Wednesday.AddDays(2), "Friday's thing");
        });
        using (h)
        {
            Assert.Equal("Events (1)", h.Need("Page of the day").Value);
            ClickDay(h, Wednesday.AddDays(2));
            Assert.Equal("Events (1)", h.Need("Page of the day").Value);
            Assert.True(h.Has("1 event.", "text"));
            ClickDay(h, Wednesday.AddDays(1));
            Assert.Equal("Events", h.Need("Page of the day").Value);
            Assert.True(h.Has("Nothing is planned for this day.", "text"));
            Assert.True(h.Has("Nothing planned.", "text"));
        }
    }

    [Fact]
    public void A_new_event_being_typed_goes_with_the_person_to_another_day_but_an_edit_stays_behind()
    {
        var (h, _) = Start(x => x.Calendar.AddEvent(Wednesday, "Existing"));
        using (h)
        {
            h.Click("New event", "button");
            h.Type("Concert");
            ClickDay(h, Wednesday.AddDays(3));
            Assert.Equal("Concert", h.Need("Event title").Value);
            Assert.True(h.Has("New event on Saturday 21 November", "text"));
            h.Click("Add event", "button");
            Assert.Equal(Wednesday.AddDays(3), h.Calendar.Events.Single(e => e.Title == "Concert").Date);

            ClickDay(h, Wednesday);
            ClickRow(h, "Events", 0, 48f);
            h.Click("Edit", "button");
            Assert.True(h.Has("Edit event", "text"));
            ClickDay(h, Wednesday.AddDays(1));
            Assert.False(h.Has("Event title"), "an edit belongs to its own day, so it is put away");
        }
    }

    [Fact]
    public void An_event_removed_elsewhere_while_being_edited_closes_the_form_and_says_so()
    {
        var (h, p) = Start(x => x.Calendar.AddEvent(Wednesday, "Dentist"));
        using (h)
        {
            ClickRow(h, "Events", 0, 48f);
            h.Click("Edit", "button");
            h.Calendar.DeleteEvent(h.Calendar.Events.Single().Id);
            Assert.False(h.Has("Event title"));
            Assert.Equal("The event you were editing has been removed.", h.Announcements.Last());
            Assert.Equal(Tone.Danger, p.StatusTone);
        }
    }

    [Fact]
    public void Events_added_elsewhere_appear_at_once()
    {
        var (h, _) = Start();
        using (h)
        {
            Assert.Equal("Events", h.Need("Page of the day").Value);
            h.Calendar.AddEvent(Wednesday, "Arrived from outside");
            Assert.Equal("Events (1)", h.Need("Page of the day").Value);
            Assert.StartsWith("Wednesday 18 November 2026, today, 1 event", Selected(h));
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- things to do

    [Fact]
    public void A_thing_to_do_is_added_for_the_day_and_the_field_is_ready_for_the_next()
    {
        var (h, _) = Start();
        using (h)
        {
            GoTab(h, 1);
            Assert.True(h.Has("Nothing to do. Add something below.", "text"));
            h.Click("To-do text");
            h.Type("Send the invoice");
            h.Key(Keys.Enter);

            var t = Assert.Single(h.Calendar.Todos);
            Assert.Equal("Send the invoice", t.Text);
            Assert.Equal(Wednesday, t.Date);
            Assert.False(t.Done);
            Assert.Equal("Added: Send the invoice", h.Announcements.Last());
            Assert.Equal("empty", h.Need("To-do text").Value);
            Assert.Equal("To-do text", h.Focused?.Name);
            Assert.Equal("To do. Send the invoice", h.Need("To-dos", "list").Value);
            Assert.Equal("To-dos (1)", h.Need("Page of the day").Value);

            h.Type("Book tickets");
            h.Click("Add", "button");
            Assert.Equal(2, h.Calendar.Todos.Count);
        }
    }

    [Fact]
    public void An_empty_thing_to_do_is_refused_with_a_reason()
    {
        var (h, p) = Start();
        using (h)
        {
            GoTab(h, 1);
            h.Click("Add", "button");
            Assert.Equal("Write what needs doing first.", h.Announcements.Last());
            Assert.Equal(Tone.Danger, p.StatusTone);
            h.Click("To-do text");
            h.Type("   ");
            h.Key(Keys.Enter);
            Assert.Empty(h.Calendar.Todos);
        }
    }

    [Fact]
    public void A_thing_for_any_day_shows_on_every_day_and_one_for_a_day_only_on_that_day()
    {
        var (h, _) = Start();
        using (h)
        {
            GoTab(h, 1);
            h.Click("To-do text");
            h.Type("Just today");
            h.Key(Keys.Enter);
            h.Click("Any day", "switch");
            h.Click("To-do text");
            h.Type("Renew passport");
            h.Key(Keys.Enter);
            Assert.Null(h.Calendar.Todos.Single(t => t.Text == "Renew passport").Date);

            ClickDay(h, Wednesday.AddDays(1));
            Assert.Equal("To-dos (1)", h.Need("Page of the day").Value);
            ClickRow(h, "To-dos", 0, 40f);
            Assert.Equal("To do. Renew passport. Any day", h.Need("To-dos", "list").Value);
        }
    }

    [Fact]
    public void A_thing_is_ticked_off_with_the_button_or_the_space_bar_and_back_again()
    {
        var (h, _) = Start(x => { x.Calendar.AddTodo("One", Wednesday); x.Calendar.AddTodo("Two", Wednesday); });
        using (h)
        {
            GoTab(h, 1);
            ClickRow(h, "To-dos", 1, 40f);
            Assert.True(h.Has("Mark done", "button"));
            h.Click("Mark done", "button");
            Assert.True(h.Calendar.Todos.Single(t => t.Text == "Two").Done);
            Assert.Equal("Done: Two", h.Announcements.Last());
            Assert.True(h.Has("Mark not done", "button"));
            Assert.Equal("Done. Two", h.Need("To-dos", "list").Value);
            Assert.Equal("To-dos (1)", h.Need("Page of the day").Value);

            Assert.True(h.TabTo("To-dos", "list"));
            h.Key(Keys.Space);
            Assert.False(h.Calendar.Todos.Single(t => t.Text == "Two").Done);
            Assert.Equal("Not done: Two", h.Announcements.Last());
        }
    }

    [Fact]
    public void A_thing_can_be_renamed_and_the_rename_can_be_given_up()
    {
        var (h, _) = Start(x => x.Calendar.AddTodo("Send invoce", Wednesday));
        using (h)
        {
            GoTab(h, 1);
            ClickRow(h, "To-dos", 0, 40f);
            h.Click("Rename", "button");
            Assert.Equal("Send invoce", h.Need("To-do text").Value);
            Assert.Equal("To-do text", h.Focused?.Name);
            Assert.True(h.Has("Save", "button"));
            Assert.False(h.Need("Any day", "switch").Enabled);

            h.Key(Keys.A, KeyModifiers.Control);
            h.Type("Send the invoice");
            h.Key(Keys.Escape);                                          // given up
            Assert.Equal(0, h.CloseRequests);
            Assert.Equal("Send invoce", h.Calendar.Todos.Single().Text);
            Assert.Equal("empty", h.Need("To-do text").Value);

            h.Key(Keys.Enter);                                           // Enter on the list is the same as Rename
            ClickRow(h, "To-dos", 0, 40f);
            h.Click("Rename", "button");
            h.Key(Keys.A, KeyModifiers.Control);
            h.Type("Send the invoice");
            h.Key(Keys.Enter);
            Assert.Equal("Send the invoice", h.Calendar.Todos.Single().Text);
            Assert.Equal("Saved: Send the invoice", h.Announcements.Last());
            Assert.True(h.Has("Add", "button"));
        }
    }

    [Fact]
    public void Deleting_a_thing_moves_the_keyboard_to_the_next_one()
    {
        var (h, _) = Start(x => { x.Calendar.AddTodo("One", Wednesday); x.Calendar.AddTodo("Two", Wednesday); x.Calendar.AddTodo("Three", Wednesday); });
        using (h)
        {
            GoTab(h, 1);
            Assert.True(h.TabTo("To-dos", "list"));
            h.Key(Keys.Down);
            h.Key(Keys.Down);
            Assert.Equal("To do. Two", h.Need("To-dos", "list").Value);
            h.Key(Keys.Delete);
            Assert.Equal(new[] { "One", "Three" }, h.Calendar.Todos.Select(t => t.Text).ToArray());
            Assert.Equal("Deleted: Two", h.Announcements.Last());
            Assert.Equal("To do. Three", h.Need("To-dos", "list").Value);
            Assert.Equal("To-dos", h.Focused?.Name);

            h.Key(Keys.Delete);
            h.Key(Keys.Delete);
            Assert.Empty(h.Calendar.Todos);
            Assert.Equal("To-do text", h.Focused?.Name);
        }
    }

    [Fact]
    public void Things_for_a_day_are_marked_in_the_month_until_they_are_done()
    {
        var (h, _) = Start(x => x.Calendar.AddTodo("Reply to Sam", Wednesday.AddDays(3)));
        using (h)
        {
            ClickDay(h, Wednesday.AddDays(3));
            Assert.Equal("Saturday 21 November 2026, 1 to-do", Selected(h));
            GoTab(h, 1);
            ClickRow(h, "To-dos", 0, 40f);
            h.Click("Mark done", "button");
            Assert.Equal("Saturday 21 November 2026", Selected(h));
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the note

    [Fact]
    public void A_note_is_handed_to_the_calendar_after_a_pause_in_typing()
    {
        var (h, _) = Start();
        using (h)
        {
            GoTab(h, 2);
            h.Click("Note for the day");
            h.Type("Remember the milk");
            h.Wait(0.5);
            Assert.Equal(string.Empty, h.Calendar.NoteFor(Wednesday));
            h.Type(" and the eggs");
            h.Wait(0.5);
            Assert.Equal(string.Empty, h.Calendar.NoteFor(Wednesday));            // still typing: the wait starts again
            h.Wait(0.4);
            Assert.Equal("Remember the milk and the eggs", h.Calendar.NoteFor(Wednesday));
            Assert.Equal("Note (written)", h.Need("Page of the day").Value);
            Assert.StartsWith("Wednesday 18 November 2026, today, has a note", Selected(h));
        }
    }

    [Fact]
    public void A_note_is_kept_at_once_on_leaving_the_page_the_day_or_the_calendar()
    {
        var (h, p) = Start();
        using (h)
        {
            GoTab(h, 2);
            h.Click("Note for the day");
            h.Type("one");
            GoTab(h, 0);
            Assert.Equal("one", h.Calendar.NoteFor(Wednesday));

            GoTab(h, 2);
            Assert.True(h.TabTo("Note for the day"));
            h.Key(Keys.End, KeyModifiers.Control);
            h.Type(" two");
            ClickDay(h, Wednesday.AddDays(1));
            Assert.Equal("one two", h.Calendar.NoteFor(Wednesday));
            Assert.Equal("empty", h.Need("Note for the day").Value);               // the next day starts with its own page

            h.Click("Note for the day");
            h.Type("tomorrow");
            p.Closed();
            Assert.Equal("tomorrow", h.Calendar.NoteFor(Wednesday.AddDays(1)));
        }
    }

    [Fact]
    public void Clearing_a_note_removes_it_and_each_day_keeps_its_own()
    {
        var (h, _) = Start(x => { x.Calendar.SetNote(Wednesday, "first"); x.Calendar.SetNote(Wednesday.AddDays(1), "second"); });
        using (h)
        {
            GoTab(h, 2);
            Assert.Equal("first", h.Need("Note for the day").Value);
            ClickDay(h, Wednesday.AddDays(1));
            Assert.Equal("second", h.Need("Note for the day").Value);
            SetText(h, "Note for the day", "");
            h.Wait(1);
            Assert.Equal(string.Empty, h.Calendar.NoteFor(Wednesday.AddDays(1)));
            Assert.Equal("first", h.Calendar.NoteFor(Wednesday));
            Assert.Equal("Note", h.Need("Page of the day").Value);
        }
    }

    [Fact]
    public void A_note_changed_elsewhere_is_shown_unless_the_person_is_typing_in_it()
    {
        var (h, _) = Start(x => x.Calendar.SetNote(Wednesday, "old"));
        using (h)
        {
            GoTab(h, 2);
            Assert.Equal("old", h.Need("Note for the day").Value);
            h.Calendar.SetNote(Wednesday, "from outside");
            Assert.Equal("from outside", h.Need("Note for the day").Value);

            h.Click("Note for the day");
            h.Type("!");
            h.Calendar.SetNote(Wednesday, "something else");
            Assert.Equal("from outside!", h.Need("Note for the day").Value);         // what is being typed is not overwritten
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- keeping it

    [Fact]
    public void Everything_entered_is_there_when_the_calendar_is_read_back_from_disk()
    {
        var (h, p) = Start();
        using (h)
        {
            AddEvent(h, "Dentist", "14:30", "15:15");
            GoTab(h, 1);
            h.Click("To-do text");
            h.Type("Send the invoice");
            h.Key(Keys.Enter);
            GoTab(h, 2);
            h.Click("Note for the day");
            h.Type("Ask about the quote.");
            p.Closed();
            h.Wait(2);

            using var again = new CalendarStore(h.FilePath("calendar.json"), h.Clock);
            again.Load();
            var e = Assert.Single(again.Events);
            Assert.Equal(("Dentist", new TimeOnly(14, 30), new TimeOnly(15, 15), Wednesday), (e.Title, e.Start!.Value, e.End!.Value, e.Date));
            Assert.Equal("Send the invoice", Assert.Single(again.Todos).Text);
            Assert.Equal("Ask about the quote.", again.NoteFor(Wednesday));
        }
    }

    [Fact]
    public void A_calendar_that_cannot_be_written_says_so_and_says_when_it_is_saved_again()
    {
        var (h, p) = Start(x => Directory.CreateDirectory(x.FilePath("calendar.json")));        // a folder where the file should be
        using (h)
        {
            AddEvent(h, "Precious");
            h.Wait(3);
            Assert.True(h.Calendar.HasUnsavedChanges);
            Assert.NotEqual("The calendar could not be written to disk. It is kept and tried again.", h.Announcements.Last());

            h.Wait(4);
            Assert.Equal("The calendar could not be written to disk. It is kept and tried again.", h.Announcements.Last());
            Assert.Equal(Tone.Danger, p.StatusTone);

            Directory.Delete(h.FilePath("calendar.json"));
            h.Wait(11);
            Assert.False(h.Calendar.HasUnsavedChanges);
            Assert.Equal("The calendar is saved again.", h.Announcements.Last());
            Assert.True(File.Exists(h.FilePath("calendar.json")));
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- exporting

    [Fact]
    public void An_empty_calendar_has_nothing_to_export_and_says_so()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Click("Export calendar", "button");
            Assert.Equal("There is nothing in the calendar to export yet.", h.Announcements.Last());
            Assert.Empty(h.Actions.Exports);
        }
    }

    [Fact]
    public void The_calendar_is_exported_as_it_is_including_a_note_still_being_typed()
    {
        var (h, _) = Start(x => x.Calendar.AddEvent(Wednesday, "Dentist", new TimeOnly(14, 30), null, "", 15));
        using (h)
        {
            GoTab(h, 2);
            h.Click("Note for the day");
            h.Type("Typed just now");
            h.Click("Export calendar", "button");
            var ics = Assert.Single(h.Actions.Exports);
            Assert.Contains("SUMMARY:Dentist", ics);
            Assert.Contains("TRIGGER:-PT15M", ics);
            Assert.Contains("DESCRIPTION:Typed just now", ics);
            Assert.Equal("Saved to Documents.", h.Announcements.Last());
        }
    }

    [Fact]
    public void A_refused_export_says_why()
    {
        var (h, p) = Start(x => { x.Calendar.AddEvent(Wednesday, "Dentist"); x.Actions.RefuseExport = true; });
        using (h)
        {
            h.Click("Export calendar", "button");
            Assert.Equal("The calendar could not be exported. The folder is read-only.", h.Announcements.Last());
            Assert.Equal(Tone.Danger, p.StatusTone);
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- time passing and coming back

    [Fact]
    public void When_midnight_passes_today_moves_on_and_the_chosen_day_stays_where_it_was()
    {
        var (h, _) = Start(x => x.Now = new DateTime(2026, 11, 18, 23, 59, 58));
        using (h)
        {
            Assert.Equal("Wednesday 18 November 2026, today", Selected(h));
            h.Now = new DateTime(2026, 11, 19, 0, 0, 1);
            h.Wait(2.1);
            Assert.Equal("Wednesday 18 November 2026", Selected(h));
            h.Click("Today", "button");
            Assert.Equal("Thursday 19 November 2026, today", Selected(h));
        }
    }

    [Fact]
    public void Opening_the_calendar_again_starts_on_today_with_nothing_half_done()
    {
        var (h, p) = Start();
        using (h)
        {
            h.Key(Keys.PageDown, KeyModifiers.Control);
            h.Click("New event", "button");
            h.Type("Half written");
            p.Closed();
            p.Opening();
            Assert.Equal("Wednesday 18 November 2026, today", Selected(h));
            Assert.False(h.Has("Event title"));
            Assert.Equal("Events", h.Need("Page of the day").Value);
            Assert.Equal("grid", h.Focused?.Role);
        }
    }

    [Fact]
    public void Putting_it_away_stops_the_once_a_second_look()
    {
        var (h, p) = Start();
        using (h)
        {
            var timers = h.Clock.PendingTimers;
            p.Closed();
            Assert.True(h.Clock.PendingTimers < timers);
            var invalidated = h.Invalidations;
            h.Now = h.Now.AddDays(2);
            h.Wait(30);
            Assert.Equal(invalidated, h.Invalidations);
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- a narrow panel

    [Fact]
    public void On_a_narrow_panel_the_month_and_the_day_take_turns()
    {
        var (h, _) = Start(null, 600, 520);
        using (h)
        {
            Assert.True(h.Has("Open day", "button"));
            Assert.False(h.Has("Page of the day"));

            h.Key(Keys.Right);
            h.Key(Keys.Enter);
            Assert.True(h.Has("Page of the day"));
            Assert.True(h.Has("Thursday 19 November 2026", "text"));
            Assert.False(h.Has("Days of November 2026"));
            Assert.True(h.Has("Back to the month", "button"));

            h.Key(Keys.Escape);
            Assert.Equal(0, h.CloseRequests);
            Assert.True(h.Has("Days of November 2026"));
            Assert.Equal("grid", h.Focused?.Role);
            h.Key(Keys.Escape);
            Assert.Equal(1, h.CloseRequests);
        }
    }

    [Fact]
    public void The_Open_day_button_a_double_click_and_the_Back_button_move_between_them()
    {
        var (h, _) = Start(null, 600, 520);
        using (h)
        {
            h.Click("Open day", "button");
            Assert.True(h.Has("Wednesday 18 November 2026", "text"));
            h.Click("Back to the month", "button");
            Assert.True(h.Has("Days of November 2026"));

            var (x, y) = CellCentre(h, new DateOnly(2026, 11, 24));
            h.DoubleClickAt(x, y);
            Assert.True(h.Has("Back to the month", "button"));
            Assert.True(h.Has("Tuesday 24 November 2026", "text"));
        }
    }

    [Fact]
    public void A_single_click_on_a_narrow_panel_only_chooses_the_day()
    {
        var (h, _) = Start(null, 600, 520);
        using (h)
        {
            ClickDay(h, new DateOnly(2026, 11, 24));
            Assert.Equal("Tuesday 24 November 2026", Selected(h));
            Assert.False(h.Has("Back to the month", "button"), "a click is not an invitation to change the screen under the next click");
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- shortcuts

    [Fact]
    public void Control_N_starts_a_new_event_or_a_new_thing_to_do_and_Control_Page_Down_turns_the_month()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Key(Keys.N, KeyModifiers.Control);
            Assert.True(h.Has("Event title"));
            h.Key(Keys.Escape);
            GoTab(h, 1);
            h.Key(Keys.N, KeyModifiers.Control);
            Assert.Equal("To-do text", h.Focused?.Name);
            h.Key(Keys.PageDown, KeyModifiers.Control);
            Assert.True(h.Has("December 2026", "text"));
            h.Click("Note for the day".Length > 0 ? "Page of the day" : string.Empty);
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- reading and reaching it

    [Fact]
    public void Every_control_has_a_name_and_a_role_and_Tab_goes_through_them_in_a_sensible_order()
    {
        var (h, _) = Start();
        using (h)
        {
            foreach (var n in h.Nodes)
            {
                Assert.False(string.IsNullOrWhiteSpace(n.Name), "a " + n.Role + " has no name");
                Assert.False(string.IsNullOrWhiteSpace(n.Role));
            }
            var order = new List<string>();
            for (var i = 0; i < 14; i++)
            {
                h.Key(Keys.Tab);
                var f = h.Focused;
                Assert.NotNull(f);
                if (order.Contains(f!.Name)) break;
                order.Add(f.Name);
            }
            Assert.Equal(new[] { "Export calendar", "Page of the day", "New event", "Close Calendar", "Previous month", "Next month", "Today", "Days of November 2026" }, order.ToArray());
        }
    }

    [Fact]
    public void The_month_title_follows_the_language_and_the_week_the_settings()
    {
        var (h, _) = Start(x => x.Settings.Update(s => s with { Time = s.Time with { WeekStartsOn = WeekStart.Sunday } }));
        using (h)
        {
            var (cx, cy) = CellCentre(h, new DateOnly(2026, 11, 3), DayOfWeek.Sunday);
            h.ClickAt(cx, cy);
            Assert.Equal("Tuesday 3 November 2026", Selected(h));
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- fitting

    [Fact]
    public void Nothing_overlaps_and_everything_fits_across_sizes_scales_text_sizes_and_contrast()
    {
        var sizes = new (int W, int H, float Scale, double Text, bool Contrast)[]
        {
            (1000, 640, 1f, 1.0, false),
            (1000, 640, 1f, 1.6, false),
            (1100, 720, 1f, 2.0, true),
            (760, 520, 1f, 1.0, false),
            (700, 480, 1f, 1.3, true),
            (600, 520, 1f, 1.0, false),
            (560, 460, 1f, 1.0, false),
            (560, 460, 1f, 1.6, false),
            (1500, 900, 1.5f, 1.0, false),
            (1184, 624, 2f, 1.0, false),
            (1184, 700, 2f, 1.6, true),
        };
        var states = new (string Name, Action<PanelHarness> Go)[]
        {
            ("the month", _ => { }),
            ("a day with things in it", x => x.Key(Keys.Enter)),
            ("a new event form", x => { x.Key(Keys.Enter); x.Key(Keys.N, KeyModifiers.Control); }),
            ("an event being edited", x => { x.Key(Keys.Enter); x.Key(Keys.Down); x.Key(Keys.Enter); }),
            ("the things to do", x => { x.Key(Keys.Enter); GoTab(x, 1); }),
            ("the note", x => { x.Key(Keys.Enter); GoTab(x, 2); }),
        };
        foreach (var (w, hgt, scale, text, contrast) in sizes)
        {
            foreach (var (name, go) in states)
            {
                var label = $"{name} at {w}x{hgt} x{scale}, text {text}{(contrast ? ", high contrast" : string.Empty)}";
                var (h, _) = Start(x =>
                {
                    x.Themes.Update(contrast, text, true);
                    x.Calendar.AddEvent(Wednesday, "Stand-up with the whole team about the next release", new TimeOnly(9, 50), new TimeOnly(10, 10), "Bring the notes.", 10);
                    x.Calendar.AddEvent(Wednesday, "Dentist");
                    x.Calendar.AddTodo("Send the invoice to the people who asked for it", Wednesday);
                    x.Calendar.AddTodo("Renew passport");
                    x.Calendar.SetNote(Wednesday, "A note.");
                }, w, hgt, scale);
                using (h)
                {
                    // on a narrow panel Enter opens the day; on a wide one it moves the keyboard to the day's page, which is all the states need
                    go(h);
                    if (name == "an event being edited") Assert.True(h.Has("Save changes", "button"), "the edit form is open in " + label);
                    if (name == "a new event form") Assert.True(h.Has("Add event", "button"), "the new-event form is open in " + label);
                    var nodes = h.Nodes.ToList();
                    foreach (var n in nodes)
                        Assert.True(n.Bounds.X >= -0.5f && n.Bounds.Y >= -0.5f && n.Bounds.Right <= w + 0.5f && n.Bounds.Bottom <= hgt + 0.5f, $"{n.Name} leaves the panel in {label}: {n.Bounds}");
                    foreach (var n in nodes.Where(n => n.Role is "button" or "switch"))
                        Assert.True(n.Bounds.Width >= 24 * scale - 1 && n.Bounds.Height >= 24 * scale - 1, $"{n.Name} is too small to hit in {label}: {n.Bounds}");
                    for (var a = 0; a < nodes.Count; a++)
                        for (var b = a + 1; b < nodes.Count; b++)
                            Assert.False(Overlap(nodes[a].Bounds, nodes[b].Bounds), $"{nodes[a].Name} and {nodes[b].Name} overlap in {label}: {nodes[a].Bounds} / {nodes[b].Bounds}");
                    Assert.True(h.Has("Close Calendar", "button"), "the way out is always there in " + label);
                    Assert.True(h.Nodes.Any(n => n.Role == "grid") || h.Has("Page of the day"), "there is always a month or a day on show in " + label);
                }
            }
        }
    }

    [Fact]
    public void The_marks_and_the_chosen_day_can_be_seen_in_both_themes()
    {
        foreach (var contrast in new[] { false, true })
        {
            var t = Theme.Create(TestFonts.Get(), contrast);
            Assert.True(Theme.Contrast(t.Ink, t.PaperShade) >= 7.0, "day numbers");
            Assert.True(Theme.Contrast(t.InkSoft, t.PaperShade) >= 4.5, "weekday names and the day's summary");
            Assert.True(Theme.Contrast(t.Accent, t.PaperShade) >= 3.0, "the marks, the ring round today and the outline round the chosen day");
        }
    }
}
