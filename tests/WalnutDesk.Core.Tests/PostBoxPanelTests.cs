using WalnutDesk.Components.Panels;
using WalnutDesk.Components.Ui;
using WalnutDesk.Core.Data;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.Windows;
using WalnutDesk.Settings;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Core.Tests;

public class PostBoxPanelTests
{
    private static (PanelHarness H, PostBoxPanel P) Start(Action<PanelHarness>? arrange = null, int width = 900, int height = 600, float scale = 1f)
    {
        var h = new PanelHarness();
        arrange?.Invoke(h);
        var p = new PostBoxPanel(h.Services);
        h.Open(p, width, height, scale);
        return (h, p);
    }

    /// <summary>Puts letters in the box, oldest first, each the given time ago (so the newest is at the top of the list).</summary>
    private static void Letters(PanelHarness h, params (TimeSpan Ago, string Title, string Body, LetterKind Kind, string? Group)[] letters)
    {
        var now = h.Now;
        foreach (var l in letters)
        {
            h.Now = now - l.Ago;
            h.Post.Add("Walnut Desk", l.Title, l.Body, l.Kind, l.Group);
        }
        h.Now = now;
    }

    private static readonly (TimeSpan Ago, string Title, string Body, LetterKind Kind, string? Group)[] Five =
    {
        (TimeSpan.FromDays(2), "The desk is ready", "Walnut Desk is running.\nSecond line.", LetterKind.Info, null),
        (TimeSpan.FromHours(30), "Shortcut taken", "Another program has Ctrl+Alt+C.", LetterKind.Warning, "hotkey:c"),
        (TimeSpan.FromHours(3), "The pad could not be saved", "The disk refused the write.", LetterKind.Error, null),
        (TimeSpan.FromMinutes(20), "Stand-up in 10 minutes", "Calendar reminder.", LetterKind.Info, null),
        (TimeSpan.FromMinutes(2), "Graphics reduced", "Drawing took too long.", LetterKind.Warning, null),
    };

    /// <summary>Five letters, the three older ones already read and the two newest not.</summary>
    private static void FiveLetters(PanelHarness h)
    {
        Letters(h, Five.Take(3).ToArray());
        h.Post.MarkAllRead();
        var now = h.Now;
        foreach (var l in Five.Skip(3))
        {
            h.Now = now - l.Ago;
            h.Post.Add("Walnut Desk", l.Title, l.Body, l.Kind, l.Group);
        }
        h.Now = now;
    }

    private static AccessibleNode List(PanelHarness h) => h.Need("Letters", "list");

    /// <summary>Where the middle of a row of the list is (the list's rows are 62 dp tall).</summary>
    private static (float X, float Y) Row(PanelHarness h, int index, float scale = 1f)
    {
        var b = List(h).Bounds;
        return (b.X + 60 * scale, b.Y + (index + 0.5f) * 62f * scale);
    }

    private static bool Overlap(RectF a, RectF b) => a.X < b.Right - 0.5f && b.X < a.Right - 0.5f && a.Y < b.Bottom - 0.5f && b.Y < a.Bottom - 0.5f;

    // ------------------------------------------------------------------------------------------------------------------------------- opening

    [Fact]
    public void It_lists_the_letters_newest_first_and_opening_the_box_reads_nothing()
    {
        var (h, _) = Start(FiveLetters);
        using (h)
        {
            Assert.Equal("5 items", List(h).Value);
            Assert.True(h.Has("2 unread of 5 letters."));
            Assert.True(h.Has("Choose a letter to read it."));
            Assert.Equal(2, h.Post.Unread);
            Assert.Equal("Graphics reduced", h.Post.Letters[0].Title);
            Assert.Equal("The desk is ready", h.Post.Letters[4].Title);
            Assert.True(List(h).Focused);
            Assert.False(h.Has("Letter text"), "nothing is shown until a letter is chosen");
        }
    }

    [Fact]
    public void Choosing_a_letter_with_the_keyboard_shows_it_and_marks_it_read()
    {
        var (h, _) = Start(FiveLetters);
        using (h)
        {
            h.Key(Keys.Down);
            Assert.Equal("Warning. Graphics reduced. 2 minutes ago", List(h).Value);
            Assert.True(h.Has("Warning: Graphics reduced"));
            Assert.True(h.Has("Warning from Walnut Desk, 2 minutes ago."));
            Assert.Equal("Drawing took too long.", h.Need("Letter text").Value);
            Assert.True(h.Post.Letters[0].Read);
            Assert.Equal(1, h.Post.Unread);
            Assert.True(h.Has("1 unread of 5 letters."));
            Assert.Equal("Mark unread", h.Need("Mark unread", "button").Name);
        }
    }

    [Fact]
    public void Choosing_with_the_mouse_shows_that_letter_and_walking_down_reads_each_one_it_stops_on()
    {
        var (h, _) = Start(FiveLetters);
        using (h)
        {
            var (x, y) = Row(h, 1);
            h.ClickAt(x, y);
            Assert.True(h.Has("Stand-up in 10 minutes"));
            Assert.True(h.Post.Letters[1].Read);
            Assert.False(h.Post.Letters[0].Read, "the one above was not chosen");
            Assert.Equal(1, h.Post.Unread);

            h.Key(Keys.Up);
            Assert.True(h.Post.Letters[0].Read);
            Assert.Equal(0, h.Post.Unread);
            Assert.True(h.Has("5 letters, all read."));
        }
    }

    [Fact]
    public void The_chosen_letter_is_shown_in_full_with_its_kind_its_source_and_when()
    {
        var (h, _) = Start(FiveLetters);
        using (h)
        {
            h.ClickAt(Row(h, 2).X, Row(h, 2).Y);
            Assert.True(h.Has("Error: The pad could not be saved"));
            Assert.True(h.Has("Error from Walnut Desk, 3 hours ago."));
            Assert.True(h.ShowsText("Arrived Wed 18 Nov 2026, 06:30."));
            Assert.Equal("The disk refused the write.", h.Need("Letter text").Value);

            h.ClickAt(Row(h, 4).X, Row(h, 4).Y);
            Assert.True(h.Has("The desk is ready"));
            Assert.True(h.Has("From Walnut Desk, 2 days ago."));
            Assert.Equal("Walnut Desk is running.\nSecond line.", h.Need("Letter text").Value);
        }
    }

    [Fact]
    public void A_letter_that_is_a_repeat_shows_how_many_times_it_happened_and_the_latest_time()
    {
        var (h, _) = Start(x =>
        {
            Letters(x, (TimeSpan.FromHours(5), "Shortcut taken", "first", LetterKind.Warning, "k"));
            Letters(x, (TimeSpan.FromHours(3), "Shortcut taken", "second", LetterKind.Warning, "k"));
            Letters(x, (TimeSpan.FromMinutes(30), "Shortcut taken", "third", LetterKind.Warning, "k"));
        });
        using (h)
        {
            Assert.Single(h.Post.Letters);
            h.Key(Keys.Down);
            Assert.Contains("3 times", List(h).Value);
            Assert.True(h.ShowsText("This happened 3 times. The latest, Wed 18 Nov 2026, 09:00, is shown."));
            Assert.Equal("third", h.Need("Letter text").Value);
        }
    }

    [Fact]
    public void A_row_read_aloud_says_unread_the_kind_the_title_when_and_how_many_times()
    {
        var (h, _) = Start(x => Letters(x, (TimeSpan.FromMinutes(12), "Shortcut taken", "x", LetterKind.Warning, "k"), (TimeSpan.FromMinutes(11), "Shortcut taken", "y", LetterKind.Warning, "k")));
        using (h)
        {
            h.Key(Keys.Down);
            h.Click("Mark unread", "button");
            Assert.Equal("Unread. Warning. Shortcut taken. 11 minutes ago. 2 times", List(h).Value);
            h.Click("Mark read", "button");
            Assert.Equal("Warning. Shortcut taken. 11 minutes ago. 2 times", List(h).Value);
        }
    }

    [Fact]
    public void How_long_ago_goes_on_being_true_while_the_box_is_open()
    {
        var (h, _) = Start(x => Letters(x, (TimeSpan.Zero, "Fresh", "x", LetterKind.Info, null)));
        using (h)
        {
            h.Key(Keys.Down);
            Assert.True(h.Has("From Walnut Desk, just now."));
            h.Now = h.Now.AddMinutes(5);
            h.Wait(31);
            Assert.True(h.Has("From Walnut Desk, 5 minutes ago."));
            h.Now = h.Now.AddHours(3);
            h.Wait(31);
            Assert.True(h.Has("From Walnut Desk, 3 hours ago."));
        }
    }

    [Fact]
    public void The_time_a_letter_arrived_is_written_in_the_persons_clock_style()
    {
        var (h, _) = Start(x =>
        {
            x.Settings.Update(s => s with { Time = s.Time with { Clock = ClockFormat.TwelveHour } });
            Letters(x, (TimeSpan.FromHours(18) + TimeSpan.FromMinutes(15), "Late", "x", LetterKind.Info, null));
        });
        using (h)
        {
            h.Key(Keys.Down);
            Assert.True(h.ShowsText("Arrived Tue 17 Nov 2026, 3:15 PM."));
            h.Settings.Update(s => s with { Time = s.Time with { Clock = ClockFormat.TwentyFourHour } });
            Assert.True(h.ShowsText("Arrived Tue 17 Nov 2026, 15:15."));
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- what the person does

    [Fact]
    public void Mark_unread_keeps_a_letter_to_come_back_to_and_Mark_read_undoes_it()
    {
        var (h, _) = Start(FiveLetters);
        using (h)
        {
            h.ClickAt(Row(h, 0).X, Row(h, 0).Y);
            Assert.Equal(1, h.Post.Unread);

            h.Click("Mark unread", "button");
            Assert.False(h.Post.Letters[0].Read);
            Assert.Equal(2, h.Post.Unread);
            Assert.Equal("Marked unread.", h.Announcements.Last());
            Assert.True(h.Has("Mark read", "button"));
            Assert.True(h.Has("2 unread of 5 letters."));
            Assert.True(h.Has("Warning: Graphics reduced"), "it stays on the page: marking it did not choose another");

            h.Click("Mark read", "button");
            Assert.True(h.Post.Letters[0].Read);
            Assert.Equal(1, h.Post.Unread);
            Assert.Equal("Marked read.", h.Announcements.Last());
        }
    }

    [Fact]
    public void Dismiss_removes_the_letter_and_shows_the_one_that_took_its_place()
    {
        var (h, _) = Start(FiveLetters);
        using (h)
        {
            h.ClickAt(Row(h, 1).X, Row(h, 1).Y);
            Assert.True(h.Has("Stand-up in 10 minutes"));
            h.Click("Dismiss", "button");
            Assert.Equal(4, h.Post.Letters.Count);
            Assert.DoesNotContain("Stand-up in 10 minutes", h.Post.Letters.Select(l => l.Title));
            Assert.Equal("Letter dismissed.", h.Announcements.Last());
            Assert.True(h.Has("Error: The pad could not be saved"), "the next one up the list is on the page");
            Assert.Contains(DeskSound.Paper, h.Actions.Sounds);
        }
    }

    [Fact]
    public void Dismissing_the_newest_shows_the_next_which_counts_as_read_because_it_is_on_the_page()
    {
        var (h, _) = Start(FiveLetters);
        using (h)
        {
            h.Key(Keys.Down);
            h.Click("Mark unread", "button");
            h.Click("Dismiss", "button");
            Assert.True(h.Has("Stand-up in 10 minutes"));
            Assert.True(h.Post.Letters[0].Read);
            Assert.Equal(0, h.Post.Unread);
        }
    }

    [Fact]
    public void Dismissing_the_last_letter_leaves_the_note_that_the_box_is_empty_and_the_keyboard_on_something_that_is_there()
    {
        var (h, _) = Start(x => Letters(x, (TimeSpan.FromMinutes(1), "Only one", "x", LetterKind.Info, null)));
        using (h)
        {
            h.Key(Keys.Down);
            Assert.True(h.TabTo("Dismiss", "button"));
            h.Key(Keys.Enter);
            Assert.Empty(h.Post.Letters);
            Assert.True(h.Has("The post box is empty"));
            Assert.False(h.Nodes.Any(n => n.Name == "Dismiss" && n.Role == "button"));
            Assert.False(h.Nodes.Any(n => n.Name == "Letters"));
            var focus = h.Focused;
            Assert.NotNull(focus);
            Assert.Equal("Close Post Box", focus!.Name);
        }
    }

    [Fact]
    public void Delete_in_the_list_dismisses_the_chosen_letter_but_Delete_in_the_letters_text_does_not()
    {
        var (h, _) = Start(FiveLetters);
        using (h)
        {
            h.Key(Keys.Down);
            h.Key(Keys.Delete);
            Assert.Equal(4, h.Post.Letters.Count);
            Assert.Equal("Letter dismissed.", h.Announcements.Last());

            Assert.True(h.TabTo("Letter text"));
            h.Key(Keys.Delete);
            Assert.Equal(4, h.Post.Letters.Count);

            Assert.True(h.TabTo("Letters", "list"));
            h.Key(Keys.Delete, KeyModifiers.Control);
            Assert.Equal(4, h.Post.Letters.Count);
        }
    }

    [Fact]
    public void Nothing_to_delete_when_no_letter_is_chosen()
    {
        var (h, _) = Start(FiveLetters);
        using (h)
        {
            Assert.False(h.Key(Keys.Delete));
            Assert.Equal(5, h.Post.Letters.Count);
        }
    }

    [Fact]
    public void Mark_all_read_does_it_says_so_and_goes_out_of_use_when_there_is_nothing_left_to_mark()
    {
        var (h, _) = Start(FiveLetters);
        using (h)
        {
            Assert.True(h.Need("Mark all read", "button").Enabled);
            Assert.True(h.TabTo("Mark all read", "button"));
            h.Key(Keys.Enter);
            Assert.Equal(0, h.Post.Unread);
            Assert.Equal("All letters marked read.", h.Announcements.Last());
            Assert.False(h.Need("Mark all read", "button").Enabled);
            Assert.True(h.Has("5 letters, all read."));
            Assert.NotEqual("Mark all read", h.Focused?.Name);
            Assert.True(h.Focused?.Enabled ?? false, "the keyboard is not left on a button that can no longer be used");
        }
    }

    [Fact]
    public void Dismiss_all_asks_first_and_only_the_confirming_button_empties_the_box()
    {
        var (h, _) = Start(FiveLetters);
        using (h)
        {
            h.Click("Dismiss all", "button");
            Assert.True(h.Has("Dismiss all letters?", "dialog"));
            Assert.True(h.ShowsText("All 5 letters will be removed from the post box. This cannot be undone."));
            Assert.Equal(5, h.Post.Letters.Count);
            Assert.Equal("Cancel", h.Focused?.Name);

            h.Click("Cancel", "button");
            Assert.Equal(5, h.Post.Letters.Count);
            h.Click("Dismiss all", "button");
            h.Key(Keys.Escape);
            Assert.Equal(5, h.Post.Letters.Count);
            Assert.Equal(0, h.CloseRequests);

            h.Click("Dismiss all", "button");
            h.ClickNode(h.Nodes.Last(n => n.Name == "Dismiss all" && n.Role == "button"));
            Assert.Empty(h.Post.Letters);
            Assert.Equal("The post box is empty.", h.Announcements.Last());
            Assert.True(h.Has("The post box is empty"));
        }
    }

    [Fact]
    public void Dismiss_all_with_one_letter_says_letter_not_letters_and_is_out_of_use_when_empty()
    {
        var (h, _) = Start(x => Letters(x, (TimeSpan.FromMinutes(1), "Only one", "x", LetterKind.Info, null)));
        using (h)
        {
            h.Click("Dismiss all", "button");
            Assert.True(h.ShowsText("All 1 letter will be removed from the post box. This cannot be undone."));
            h.Click("Cancel", "button");
        }
        var (e, _) = Start();
        using (e)
        {
            Assert.False(e.Need("Dismiss all", "button").Enabled);
            Assert.False(e.Need("Mark all read", "button").Enabled);
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the box changing under the panel

    [Fact]
    public void A_new_letter_appears_at_the_top_is_announced_and_leaves_the_chosen_letter_chosen()
    {
        var (h, _) = Start(FiveLetters);
        using (h)
        {
            h.ClickAt(Row(h, 2).X, Row(h, 2).Y);
            Assert.True(h.Has("Error: The pad could not be saved"));
            h.Post.Add("Walnut Desk", "A brand new letter", "hello", LetterKind.Info);
            Assert.Equal("New letter: A brand new letter.", h.Announcements.Last());
            Assert.Equal(6, h.Post.Letters.Count);
            Assert.True(h.Has("Error: The pad could not be saved"), "it is the same letter on the page although its row moved down");
            Assert.True(h.Has("3 unread of 6 letters."));
            Assert.Contains("The pad could not be saved", List(h).Value);
        }
    }

    [Fact]
    public void A_letter_brought_up_to_date_while_it_is_on_the_page_is_read_but_one_not_on_the_page_becomes_new()
    {
        var (h, _) = Start(x =>
        {
            Letters(x, (TimeSpan.FromHours(2), "Tap A", "a", LetterKind.Warning, "a"), (TimeSpan.FromHours(1), "Tap B", "b", LetterKind.Warning, "b"));
        });
        using (h)
        {
            h.Key(Keys.Down);                                   // Tap B (the newest) is on the page
            Assert.True(h.Has("Warning: Tap B"));
            h.Post.Add("Walnut Desk", "Tap B", "b again", LetterKind.Warning, "b");
            Assert.True(h.ShowsText("This happened 2 times"));
            Assert.True(h.Post.Letters.First(l => l.Group == "b").Read, "it is in front of the person");
            Assert.Equal("b again", h.Need("Letter text").Value);

            h.Post.Add("Walnut Desk", "Tap A", "a again", LetterKind.Warning, "a");
            Assert.False(h.Post.Letters.First(l => l.Group == "a").Read, "it is not on the page: it is news");
            Assert.Equal(1, h.Post.Unread);
            Assert.True(h.Has("Warning: Tap B"));
        }
    }

    [Fact]
    public void A_letter_dismissed_somewhere_else_goes_from_the_page_and_the_next_one_is_shown()
    {
        var (h, _) = Start(FiveLetters);
        using (h)
        {
            h.ClickAt(Row(h, 0).X, Row(h, 0).Y);
            h.Post.Dismiss(h.Post.Letters[0].Id);
            Assert.True(h.Has("Stand-up in 10 minutes"));
            Assert.True(h.Post.Letters[0].Read);
            h.Post.DismissAll();
            Assert.True(h.Has("The post box is empty"));
            Assert.False(h.Nodes.Any(n => n.Name == "Letters"));
        }
    }

    [Fact]
    public void A_letter_marked_read_somewhere_else_is_shown_as_read()
    {
        var (h, _) = Start(FiveLetters);
        using (h)
        {
            h.Post.MarkAllRead();
            Assert.True(h.Has("5 letters, all read."));
            Assert.False(h.Need("Mark all read", "button").Enabled);
        }
    }

    [Fact]
    public void Closing_stops_listening_and_stops_the_clock()
    {
        var (h, p) = Start(FiveLetters);
        using (h)
        {
            var timers = h.Clock.PendingTimers;
            p.Closed();
            Assert.True(h.Clock.PendingTimers < timers);
            var invalidated = h.Invalidations;
            var said = h.Announcements.Count;
            h.Post.Add("Walnut Desk", "While away", "x");
            h.Wait(120);
            Assert.Equal(invalidated, h.Invalidations);
            Assert.Equal(said, h.Announcements.Count);
        }
    }

    [Fact]
    public void Coming_back_shows_the_box_as_it_is_now_and_again_reads_nothing()
    {
        var (h, p) = Start(FiveLetters);
        using (h)
        {
            h.Key(Keys.Down);
            Assert.Equal(1, h.Post.Unread);
            p.Closed();
            h.Post.Add("Walnut Desk", "While away", "x");
            p.Opening();
            Assert.Equal("6 items", List(h).Value);
            Assert.True(h.Has("2 unread of 6 letters."));
            Assert.True(h.Has("Choose a letter to read it."));
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the empty box, the off switch

    [Fact]
    public void An_empty_box_says_what_goes_in_it_and_what_does_not()
    {
        var (h, _) = Start();
        using (h)
        {
            Assert.True(h.Has("The post box is empty"));
            Assert.True(h.ShowsText("The desk puts its own messages here"));
            Assert.True(h.ShowsText("Windows does not let a desktop program read them"));
            Assert.True(h.Has("No letters."));
            Assert.False(h.Nodes.Any(n => n.Name == "Letters"));
            Assert.Equal("Close Post Box", h.Focused?.Name);
        }
    }

    [Fact]
    public void When_the_post_box_is_switched_off_it_says_so_and_offers_Settings_and_comes_back_when_it_is_switched_on()
    {
        var (h, _) = Start(x => x.Settings.Update(s => s with { Post = s.Post with { Enabled = false } }));
        using (h)
        {
            Assert.True(h.Has("The post box is switched off"));
            Assert.True(h.ShowsText("New letters are not kept"));
            h.Click("Open Settings", "button");
            Assert.Equal(new[] { PanelId.Settings }, h.Actions.Opened.ToArray());

            h.Settings.Update(s => s with { Post = s.Post with { Enabled = true } });
            Assert.False(h.Has("The post box is switched off"));
            Assert.False(h.Has("Open Settings"));
            h.Settings.Update(s => s with { Post = s.Post with { Enabled = false } });
            Assert.True(h.Has("Open Settings", "button"));
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the text of a letter

    [Fact]
    public void Enter_in_the_list_moves_to_the_letters_text_which_can_be_read_and_copied_but_not_changed()
    {
        var (h, _) = Start(FiveLetters);
        using (h)
        {
            h.Key(Keys.Down);
            h.Key(Keys.Enter);
            Assert.True(h.Need("Letter text").Focused);
            h.Type("typed");
            Assert.Equal("Drawing took too long.", h.Need("Letter text").Value);
            Assert.Equal("Drawing took too long.", h.Post.Letters[0].Body);

            Assert.True(h.Key(Keys.A, KeyModifiers.Control));
            Assert.True(h.Key(Keys.C, KeyModifiers.Control));
            Assert.Equal("Drawing took too long.", h.Clipboard.Text);
        }
    }

    [Fact]
    public void A_long_letter_scrolls_in_its_box_and_the_next_letter_starts_at_the_top()
    {
        var longText = string.Join("\n", Enumerable.Range(1, 120).Select(i => "Line " + i + " of a very long letter"));
        var (h, _) = Start(x =>
        {
            Letters(x, (TimeSpan.FromHours(2), "Long", longText.Length > PostBox.BodyLength ? longText[..PostBox.BodyLength] : longText, LetterKind.Info, null),
                       (TimeSpan.FromHours(1), "Short", "short", LetterKind.Info, null));
        });
        using (h)
        {
            h.ClickAt(Row(h, 1).X, Row(h, 1).Y);
            Assert.True(h.Has("Long"));
            Assert.True(h.TabTo("Letter text"));
            h.Key(Keys.End, KeyModifiers.Control);
            var box = h.Need("Letter text").Bounds;
            var atEnd = h.Panel.CaretRect;
            Assert.NotNull(atEnd);
            Assert.True(atEnd!.Value.Y > box.Y + box.Height / 2, "the end of the letter is down the box");

            h.ClickAt(Row(h, 0).X, Row(h, 0).Y);                     // another letter, then back to the long one
            h.ClickAt(Row(h, 1).X, Row(h, 1).Y);
            Assert.True(h.TabTo("Letter text"));
            var top = h.Panel.CaretRect;
            Assert.NotNull(top);
            Assert.True(top!.Value.Y < box.Y + 40, "it starts at the top again");
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- accessibility and layout

    [Fact]
    public void Every_control_has_a_name_and_a_role_and_Tab_goes_through_them_in_order()
    {
        var (h, _) = Start(x => { FiveLetters(x); x.Post.MarkAllRead(); x.Post.MarkUnread(x.Post.Letters[0].Id); });
        using (h)
        {
            h.Key(Keys.Down);                                 // the newest letter, which is then read and Mark all read is out of use
            foreach (var n in h.Nodes)
            {
                Assert.False(string.IsNullOrWhiteSpace(n.Name), "a " + n.Role + " has no name");
                Assert.False(string.IsNullOrWhiteSpace(n.Role));
            }
            var order = new List<string>();
            for (var i = 0; i < 12; i++)
            {
                var f = h.Focused;
                Assert.NotNull(f);
                if (order.Contains(f!.Name)) break;
                order.Add(f.Name);
                h.Key(Keys.Tab);
            }
            Assert.Equal(new[] { "Letters", "Letter text", "Mark unread", "Dismiss", "Dismiss all", "Close Post Box" }, order.ToArray());
        }
    }

    [Fact]
    public void Nothing_overlaps_and_everything_fits_across_sizes_scales_text_sizes_and_contrast()
    {
        var shapes = new (int W, int H, float Scale, double Text, bool Contrast)[]
        {
            (900, 600, 1f, 1.0, false),
            (900, 600, 1f, 1.6, false),
            (900, 600, 1f, 2.0, true),
            (700, 480, 1f, 1.0, false),
            (560, 420, 1f, 1.3, false),
            (420, 360, 1f, 1.0, true),
            (1200, 800, 1.5f, 1.0, false),
            (1400, 1000, 2f, 1.6, true),
            (1184, 624, 2f, 1.0, false),                              // a small laptop screen at 200 percent
            (1184, 624, 2f, 1.6, true),
        };
        var longBody = string.Join("\n", Enumerable.Range(1, 30).Select(i => "A line of a longer letter, number " + i));
        var states = new (string Name, Action<PanelHarness>? Arrange, bool Choose)[]
        {
            ("empty", null, false),
            ("letters, none chosen", FiveLetters, false),
            ("a letter chosen", FiveLetters, true),
            ("long title and text chosen", x => Letters(x, (TimeSpan.FromMinutes(3), "A title that goes on for quite a long time so that it must wrap onto several lines of the page", longBody, LetterKind.Error, "g"), (TimeSpan.FromMinutes(2), "Again", "x", LetterKind.Info, null)), true),
            ("switched off", x => { FiveLetters(x); x.Settings.Update(s => s with { Post = s.Post with { Enabled = false } }); }, true),
            ("many repeats", x => Letters(x, Enumerable.Range(0, 12).Select(i => (TimeSpan.FromMinutes(20 - i), "Repeated", "again", LetterKind.Warning, (string?)"r")).ToArray()), true),
        };
        foreach (var (w, hgt, scale, text, contrast) in shapes)
        {
            foreach (var (name, arrange, choose) in states)
            {
                var label = $"{w}x{hgt} at {scale}, text {text}{(contrast ? ", high contrast" : string.Empty)}, {name}";
                var (h, _) = Start(x => { x.Themes.Update(contrast, text, true); arrange?.Invoke(x); }, w, hgt, scale);
                using (h)
                {
                    if (choose) h.Key(Keys.Down);
                    var nodes = h.Nodes.ToList();
                    foreach (var n in nodes)
                        Assert.True(n.Bounds.X >= -0.5f && n.Bounds.Y >= -0.5f && n.Bounds.Right <= w + 0.5f && n.Bounds.Bottom <= hgt + 0.5f, $"{n.Name} leaves the panel at {label}: {n.Bounds}");
                    foreach (var n in nodes.Where(n => n.Role == "button"))
                        Assert.True(n.Bounds.Width >= 24 * scale - 1 && n.Bounds.Height >= 24 * scale - 1, $"{n.Name} is too small to hit at {label}: {n.Bounds}");
                    for (var a = 0; a < nodes.Count; a++)
                        for (var b = a + 1; b < nodes.Count; b++)
                            Assert.False(Overlap(nodes[a].Bounds, nodes[b].Bounds), $"{nodes[a].Name} and {nodes[b].Name} overlap at {label}: {nodes[a].Bounds} / {nodes[b].Bounds}");
                    if (name != "empty")
                    {
                        // on a panel too short for both, the list and the chosen letter take turns and a button goes back
                        var list = h.Find("Letters", "list");
                        if (list is not null) Assert.True(list.Bounds.Height >= 50 * scale, "the list keeps some height at " + label);
                        else Assert.True(h.Has("Back to the list of letters", "button") && choose, "the list is only out of sight when a letter is on the page, with a way back, at " + label);
                    }
                }
            }
        }
    }

    [Fact]
    public void The_chosen_row_stays_readable_in_high_contrast_where_a_solid_fill_would_swallow_the_text()
    {
        var (h, _) = Start(x => { x.Themes.Update(true, 1.0, true); FiveLetters(x); });
        using (h)
        {
            h.Key(Keys.Down);
            h.Key(Keys.Down);                                   // the second row is the chosen one
            var list = List(h).Bounds;
            var row = new RectF(list.X + 90, list.Y + 62 + 8, 160, 20);          // where the title of the second row is written
            var picture = h.Render();
            var counts = new Dictionary<uint, int>();
            for (var y = (int)row.Y; y < (int)row.Bottom; y++)
                for (var x = (int)row.X; x < (int)row.Right; x++) counts[picture[x, y]] = counts.GetValueOrDefault(picture[x, y]) + 1;
            var background = counts.OrderByDescending(kv => kv.Value).First().Key;
            var back = new Rgba((byte)((background >> 16) & 0xFF), (byte)((background >> 8) & 0xFF), (byte)(background & 0xFF), 1f);
            var readable = counts.Where(kv =>
            {
                var c = new Rgba((byte)((kv.Key >> 16) & 0xFF), (byte)((kv.Key >> 8) & 0xFF), (byte)(kv.Key & 0xFF), 1f);
                return Theme.Contrast(c, back) >= 7.0;
            }).Sum(kv => kv.Value);
            Assert.True(readable >= 25, "the title of the chosen row can be read against its background");
        }
    }

    [Fact]
    public void The_warning_and_error_colours_can_be_seen_against_the_paper_in_both_themes()
    {
        foreach (var contrast in new[] { false, true })
        {
            var t = Theme.Create(TestFonts.Get(), contrast);
            var amber = contrast ? t.Ink : Rgba.FromHex(0x8A5200);
            Assert.True(Theme.Contrast(amber, t.Paper) >= 4.5, "the warning mark");
            Assert.True(Theme.Contrast(amber, t.PaperShade) >= 4.5, "the warning mark lower on the page");
            Assert.True(Theme.Contrast(t.Danger, t.Paper) >= 4.5, "the error mark");
            Assert.True(Theme.Contrast(t.Danger, t.PaperShade) >= 4.5, "the 'switched off' note");
            Assert.True(Theme.Contrast(t.Accent, t.Paper) >= 3.0, "the unread dot (a graphic, so 3:1)");
        }
    }
}
