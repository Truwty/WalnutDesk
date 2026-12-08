using WalnutDesk.Components.Panels;
using WalnutDesk.Components.Ui;
using WalnutDesk.Core.Data;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Windows;
using WalnutDesk.Settings;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Core.Tests;

public class MemoPanelTests
{
    private static (PanelHarness H, MemoPanel P) Start(Action<PanelHarness>? arrange = null, int width = 940, int height = 640, float scale = 1f)
    {
        var h = new PanelHarness();
        arrange?.Invoke(h);
        var p = new MemoPanel(h.Services);
        h.Open(p, width, height, scale);
        return (h, p);
    }

    /// <summary>Fills the pad with pages, one text each; the last one is current.</summary>
    private static void Pages(PanelHarness h, params string[] texts)
    {
        for (var i = 0; i < texts.Length; i++)
        {
            if (i > 0) h.Memo.AddPage();
            h.Memo.SetText(texts[i]);
        }
        h.Memo.Flush();
    }

    private static string Written(PanelHarness h)
    {
        var path = h.FilePath("memo.json");
        return File.Exists(path) ? File.ReadAllText(path) : string.Empty;
    }

    private static string Editor(PanelHarness h) => h.Need("Memo text").Value;

    private static bool Overlap(RectF a, RectF b) => a.X < b.Right - 0.5f && b.X < a.Right - 0.5f && a.Y < b.Bottom - 0.5f && b.Y < a.Bottom - 0.5f;

    // ------------------------------------------------------------------------------------------------------------------------------- opening

    [Fact]
    public void It_opens_on_the_current_page_with_the_keyboard_in_the_text_after_what_is_already_written()
    {
        var (h, _) = Start(x => { Pages(x, "One", "Two", "Three"); x.Memo.Select(1); });
        using (h)
        {
            var editor = h.Need("Memo text", "multi-line text");
            Assert.True(editor.Focused);
            Assert.Equal("Two", editor.Value);
            Assert.True(h.Has("Page 2 of 3"));
            h.Type("!");
            Assert.Equal("Two!", h.Memo.Current.Text);
            Assert.Equal("One", h.Memo.Pages[0].Text);
            Assert.Equal("Three", h.Memo.Pages[2].Text);
        }
    }

    [Fact]
    public void A_new_pad_is_one_empty_page_that_is_already_saved()
    {
        var (h, _) = Start();
        using (h)
        {
            Assert.Equal("empty", Editor(h));
            Assert.True(h.Has("Page 1 of 1"));
            Assert.True(h.Has("0 words, 0 characters"));
            Assert.True(h.Has("Pad saved"));
            Assert.False(h.Need("Previous page", "button").Enabled);
            Assert.False(h.Need("Next page", "button").Enabled);
            Assert.True(h.Need("New page", "button").Enabled);
        }
    }

    [Fact]
    public void The_counts_follow_what_is_typed_and_count_what_a_person_sees_as_one_character()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Type("a");
            Assert.True(h.Has("1 word, 1 character"));
            h.Type(" two  three\nfour");
            Assert.True(h.Has("4 words, 17 characters"));

            h.Memo.SetText(string.Empty);
            h.Type("😀 é");                          // an emoji and a letter with its accent as a separate mark: two characters, not four
            Assert.True(h.Has("2 words, 3 characters"));
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- saving

    [Fact]
    public void Typing_goes_into_the_pad_at_once_and_onto_the_disk_after_the_delay()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Type("Remember the milk");
            Assert.Equal("Remember the milk", h.Memo.Current.Text);
            Assert.True(h.Memo.HasUnsavedChanges);
            Assert.DoesNotContain("Remember the milk", Written(h));

            h.Wait(0.6);
            Assert.True(h.Has("Pad saving..."));
            Assert.DoesNotContain("Remember the milk", Written(h));

            h.Wait(1.6);
            Assert.False(h.Memo.HasUnsavedChanges);
            Assert.Contains("Remember the milk", Written(h));
            h.Wait(0.6);                                    // the label looks again twice a second
            Assert.True(h.Has("Pad saved"));
        }
    }

    [Fact]
    public void Another_keystroke_pushes_the_write_back_so_the_disk_is_not_written_for_every_letter()
    {
        var (h, _) = Start();
        using (h)
        {
            for (var i = 0; i < 6; i++)
            {
                h.Type("x");
                h.Wait(1.5);                                // always less than the two seconds
            }
            Assert.True(h.Memo.HasUnsavedChanges);
            Assert.DoesNotContain("xxxxxx", Written(h));
            h.Wait(1);
            Assert.Contains("xxxxxx", Written(h));
        }
    }

    [Fact]
    public void The_delay_follows_the_setting_and_the_setting_can_change_while_the_pad_is_open()
    {
        var (h, _) = Start(x => x.Settings.Update(s => s with { Time = s.Time with { MemoAutosaveSeconds = 10 } }));
        using (h)
        {
            Assert.Equal(TimeSpan.FromSeconds(10), h.Memo.SaveDelay);
            h.Type("slow");
            h.Wait(9);
            Assert.True(h.Memo.HasUnsavedChanges);
            h.Wait(1.5);
            Assert.False(h.Memo.HasUnsavedChanges);

            h.Settings.Update(s => s with { Time = s.Time with { MemoAutosaveSeconds = 1 } });
            Assert.Equal(TimeSpan.FromSeconds(1), h.Memo.SaveDelay);
            h.Type("fast");
            h.Wait(1.2);
            Assert.False(h.Memo.HasUnsavedChanges);
            Assert.Contains("slowfast", Written(h));
        }
    }

    [Fact]
    public void Putting_the_pad_away_writes_it_at_once_however_recently_it_was_typed_on()
    {
        var (h, p) = Start();
        using (h)
        {
            h.Type("last words");
            Assert.True(h.Memo.HasUnsavedChanges);
            p.Closed();
            Assert.False(h.Memo.HasUnsavedChanges);
            Assert.Contains("last words", Written(h));
        }
    }

    [Fact]
    public void Throwing_the_panel_away_also_writes_the_pad()
    {
        var (h, p) = Start();
        using (h)
        {
            h.Type("kept");
            p.Dispose();
            Assert.Contains("kept", Written(h));
        }
    }

    [Fact]
    public void A_write_the_disk_refuses_is_said_aloud_kept_in_memory_and_tried_again()
    {
        var (h, p) = Start(x => Directory.CreateDirectory(x.FilePath("memo.json")));       // a folder where the file should be: nothing can be written there
        using (h)
        {
            h.Type("precious");
            h.Wait(2.5);
            Assert.True(h.Memo.HasUnsavedChanges);
            Assert.True(h.Has("Pad saving..."), "not alarming before it is clear that the write is failing");

            h.Wait(5);
            Assert.True(h.Has("Pad not saved yet - trying again"));
            Assert.Equal(Tone.Danger, p.StatusTone);
            Assert.Equal("The pad could not be written to disk. It is kept and tried again.", h.Announcements.Last());
            Assert.Equal("precious", h.Memo.Current.Text);
            Assert.Equal("precious", Editor(h));

            Directory.Delete(h.FilePath("memo.json"));
            h.Wait(8);
            Assert.False(h.Memo.HasUnsavedChanges);
            Assert.True(h.Has("Pad saved"));
            Assert.Equal("The memo pad is saved again.", h.Announcements.Last());
            Assert.Contains("precious", Written(h));
        }
    }

    [Fact]
    public void Typing_without_a_pause_is_not_mistaken_for_a_failing_disk()
    {
        var (h, _) = Start();
        using (h)
        {
            for (var i = 0; i < 30; i++)
            {
                h.Type("z");
                h.Wait(1);
            }
            Assert.True(h.Has("Pad saving..."));
            Assert.False(h.Has("Pad not saved yet - trying again"));
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the pages

    [Fact]
    public void The_arrows_turn_the_pages_and_the_text_and_the_counts_follow()
    {
        var (h, _) = Start(x => { Pages(x, "One", "Two words", "Three"); x.Memo.Select(0); });
        using (h)
        {
            Assert.False(h.Need("Previous page", "button").Enabled);
            Assert.True(h.Need("Next page", "button").Enabled);

            h.Click("Next page", "button");
            Assert.Equal("Two words", Editor(h));
            Assert.True(h.Has("Page 2 of 3"));
            Assert.True(h.Has("2 words, 9 characters"));
            Assert.True(h.Need("Memo text").Focused, "the keyboard goes back to the writing");

            h.Click("Next page", "button");
            Assert.Equal("Three", Editor(h));
            Assert.False(h.Need("Next page", "button").Enabled);

            h.Click("Previous page", "button");
            h.Click("Previous page", "button");
            Assert.Equal("One", Editor(h));
            Assert.True(h.Has("Page 1 of 3"));
            Assert.False(h.Need("Previous page", "button").Enabled);
            Assert.Equal(0, h.Memo.CurrentIndex);
        }
    }

    [Fact]
    public void Ctrl_PageUp_and_Ctrl_PageDown_turn_the_page_even_in_the_middle_of_typing()
    {
        var (h, _) = Start(x => { Pages(x, "first", "second", "third"); x.Memo.Select(1); });
        using (h)
        {
            h.Type(" and more");
            Assert.True(h.Key(Keys.PageDown, KeyModifiers.Control));
            Assert.Equal(2, h.Memo.CurrentIndex);
            Assert.Equal("third", Editor(h));

            Assert.True(h.Key(Keys.PageUp, KeyModifiers.Control));
            Assert.True(h.Key(Keys.PageUp, KeyModifiers.Control));
            Assert.Equal(0, h.Memo.CurrentIndex);
            Assert.Equal("first", Editor(h));
            Assert.True(h.Key(Keys.PageUp, KeyModifiers.Control), "at the first page it is used up, not passed on to the text");
            Assert.Equal(0, h.Memo.CurrentIndex);

            Assert.Equal("second and more", h.Memo.Pages[1].Text);
            h.Type("!");
            Assert.Equal("first!", h.Memo.Pages[0].Text);
            Assert.Equal("third", h.Memo.Pages[2].Text);
        }
    }

    [Fact]
    public void A_new_page_goes_after_the_current_one_and_takes_the_keyboard()
    {
        var (h, _) = Start(x => { Pages(x, "A", "B", "C"); x.Memo.Select(0); });
        using (h)
        {
            h.Click("New page", "button");
            Assert.True(h.Has("Page 2 of 4"));
            Assert.Equal("empty", Editor(h));
            Assert.True(h.Need("Memo text").Focused);
            Assert.Equal("New page: page 2 of 4.", h.Announcements.Last());
            h.Type("inserted");
            Assert.Equal(new[] { "A", "inserted", "B", "C" }, h.Memo.Pages.Select(p => p.Text).ToArray());
        }
    }

    [Fact]
    public void Ctrl_N_adds_a_page_from_inside_the_text_and_leaves_what_was_typed_alone()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Type("first page");
            Assert.True(h.Key(Keys.N, KeyModifiers.Control));
            Assert.Equal(2, h.Memo.Pages.Count);
            Assert.Equal("first page", h.Memo.Pages[0].Text);
            Assert.Equal(string.Empty, h.Memo.Pages[1].Text);
            h.Type("second page");
            Assert.Equal("second page", h.Memo.Pages[1].Text);
        }
    }

    [Fact]
    public void A_full_pad_says_so_and_does_not_add_a_page()
    {
        var (h, p) = Start(x => { while (x.Memo.AddPage()) { } });
        using (h)
        {
            Assert.Equal(MemoStore.MaxPages, h.Memo.Pages.Count);
            h.Click("New page", "button");
            Assert.Equal(MemoStore.MaxPages, h.Memo.Pages.Count);
            Assert.Equal($"The pad is full ({MemoStore.MaxPages} pages). Delete a page first.", h.Announcements.Last());
            Assert.Equal(Tone.Danger, p.StatusTone);
        }
    }

    [Fact]
    public void The_list_names_each_page_by_its_first_line_and_choosing_one_turns_to_it()
    {
        var (h, _) = Start(x => { Pages(x, "Alpha\nsecond line", "\n\n  Beta  ", string.Empty); x.Memo.Select(0); });
        using (h)
        {
            var list = h.Need("Memo pages", "list");
            Assert.Equal("Alpha", list.Value);

            var row = 48f;                                          // the height of a row at this scale
            h.ClickAt(list.Bounds.X + 40, list.Bounds.Y + row * 1.5f);
            Assert.Equal(1, h.Memo.CurrentIndex);
            Assert.Equal("Beta", h.Need("Memo pages", "list").Value);
            Assert.Contains("Beta", Editor(h));

            h.ClickAt(list.Bounds.X + 40, list.Bounds.Y + row * 2.5f);
            Assert.Equal(2, h.Memo.CurrentIndex);
            Assert.Equal("Empty page", h.Need("Memo pages", "list").Value);
            Assert.Equal("empty", Editor(h));
        }
    }

    [Fact]
    public void The_list_works_from_the_keyboard_and_Enter_goes_back_into_the_writing()
    {
        var (h, _) = Start(x => { Pages(x, "one", "two", "three"); x.Memo.Select(0); });
        using (h)
        {
            Assert.True(h.TabTo("Memo pages", "list"));
            h.Key(Keys.Down);
            Assert.Equal(1, h.Memo.CurrentIndex);
            Assert.Equal("two", Editor(h));
            h.Key(Keys.Down);
            Assert.Equal("three", Editor(h));
            h.Key(Keys.Up);
            Assert.Equal(1, h.Memo.CurrentIndex);
            h.Key(Keys.Enter);
            Assert.True(h.Need("Memo text").Focused);
            h.Type("!");
            Assert.Equal("two!", h.Memo.Pages[1].Text);
        }
    }

    [Fact]
    public void A_narrow_panel_leaves_out_the_list_of_pages_but_keeps_every_other_way_of_turning_them()
    {
        var (h, _) = Start(x => { Pages(x, "one", "two"); x.Memo.Select(0); }, 520, 460);
        using (h)
        {
            Assert.False(h.Has("Memo pages"));
            h.Click("Next page", "button");
            Assert.Equal("two", Editor(h));
            h.Resize(940, 640);
            Assert.True(h.Has("Memo pages", "list"));
            Assert.Equal("two", h.Need("Memo pages", "list").Value);
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- deleting and copying

    [Fact]
    public void An_empty_page_is_deleted_without_asking()
    {
        var (h, _) = Start(x => { Pages(x, "keep", string.Empty); });
        using (h)
        {
            h.Click("Delete page", "button");
            Assert.False(h.Has("Delete this page?", "dialog"));
            Assert.Single(h.Memo.Pages);
            Assert.Equal("keep", Editor(h));
            Assert.Equal("Page deleted.", h.Announcements.Last());
        }
    }

    [Fact]
    public void A_page_with_writing_is_deleted_only_after_the_question_is_answered_yes()
    {
        var (h, _) = Start(x => { Pages(x, "A", "B", "C"); x.Memo.Select(1); });
        using (h)
        {
            h.Click("Delete page", "button");
            Assert.True(h.Has("Delete this page?", "dialog"));
            Assert.True(h.ShowsText("cannot be undone"));
            Assert.Equal(3, h.Memo.Pages.Count);
            Assert.Equal("Cancel", h.Focused?.Name);

            h.Click("Cancel", "button");
            Assert.False(h.Has("Delete this page?", "dialog"));
            Assert.Equal(3, h.Memo.Pages.Count);
            Assert.Equal("B", Editor(h));

            h.Key(Keys.Escape);                                      // nothing is asked, so Escape puts the panel away
            Assert.Equal(1, h.CloseRequests);

            h.Click("Delete page", "button");
            h.Key(Keys.Escape);
            Assert.Equal(3, h.Memo.Pages.Count);
            Assert.Equal(1, h.CloseRequests);

            h.Click("Delete page", "button");
            h.ClickNode(h.Nodes.Last(n => n.Name == "Delete page" && n.Role == "button"));
            Assert.Equal(new[] { "A", "C" }, h.Memo.Pages.Select(p => p.Text).ToArray());
            Assert.Equal("C", Editor(h));
            Assert.True(h.Has("Page 2 of 2"));
            Assert.Equal("Page deleted.", h.Announcements.Last());
            Assert.True(h.Need("Memo text").Focused);
        }
    }

    [Fact]
    public void Deleting_the_last_page_of_the_pad_turns_back_to_the_one_before()
    {
        var (h, _) = Start(x => Pages(x, "A", "B"));
        using (h)
        {
            h.Click("Delete page", "button");
            h.ClickNode(h.Nodes.Last(n => n.Name == "Delete page" && n.Role == "button"));
            Assert.Equal("A", Editor(h));
            Assert.True(h.Has("Page 1 of 1"));
        }
    }

    [Fact]
    public void The_only_page_is_cleared_not_removed()
    {
        var (h, _) = Start(x => Pages(x, "the only page"));
        using (h)
        {
            h.Click("Delete page", "button");
            h.ClickNode(h.Nodes.Last(n => n.Name == "Delete page" && n.Role == "button"));
            Assert.Single(h.Memo.Pages);
            Assert.Equal("empty", Editor(h));
            Assert.Equal("The page was cleared (the pad always keeps one page).", h.Announcements.Last());
        }
    }

    [Fact]
    public void Copy_all_puts_the_whole_page_on_the_clipboard_and_changes_nothing_else()
    {
        var (h, _) = Start(x => Pages(x, "line one\nline two"));
        using (h)
        {
            h.Click("Copy all", "button");
            Assert.Equal("line one\nline two", h.Clipboard.Text);
            Assert.Equal("Copied the whole page.", h.Announcements.Last());
            Assert.Equal("line one\nline two", h.Memo.Current.Text);
            Assert.Single(h.Memo.Pages);
        }
    }

    [Fact]
    public void Copying_an_empty_page_says_so_and_a_clipboard_that_refuses_is_reported()
    {
        var (h, p) = Start();
        using (h)
        {
            h.Click("Copy all", "button");
            Assert.Equal("The page is empty.", h.Announcements.Last());
            Assert.Equal(0, h.Clipboard.Writes);

            h.Type("something");
            h.Clipboard.Refuse = true;
            h.Click("Copy all", "button");
            Assert.Equal("Windows would not let the text be copied.", h.Announcements.Last());
            Assert.Equal(Tone.Danger, p.StatusTone);
            Assert.Equal("something", h.Memo.Current.Text);
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- text

    [Fact]
    public void Writing_in_many_scripts_survives_typing_and_a_round_trip_through_the_disk()
    {
        var text = "Grüße, 日本語, Ελληνικά, العربية, עברית, 😀 é";
        var (h, _) = Start();
        using (h)
        {
            h.Type(text);
            Assert.Equal(text, h.Memo.Current.Text);
            h.Wait(3);

            using var again = new MemoStore(h.FilePath("memo.json"), h.Clock);
            again.Load();
            Assert.Equal(text, again.Current.Text);
        }
    }

    [Fact]
    public void An_input_method_composition_is_shown_but_is_part_of_the_page_only_once_it_is_committed()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Type("a ");
            Assert.True(h.Panel.Composition(new CompositionEvent("にほ", 2, null, false)));
            Assert.Equal("a ", h.Memo.Current.Text);
            Assert.True(h.Panel.Composition(new CompositionEvent("日本", 2, null, false)));
            Assert.Equal("a ", h.Memo.Current.Text);
            Assert.True(h.Panel.Composition(new CompositionEvent(string.Empty, 0, "日本", true)));
            Assert.Equal("a 日本", h.Memo.Current.Text);

            h.Panel.Composition(new CompositionEvent("x", 1, null, false));
            h.Panel.Composition(new CompositionEvent(string.Empty, 0, null, true));       // cancelled
            Assert.Equal("a 日本", h.Memo.Current.Text);
            h.Type("!");
            Assert.Equal("a 日本!", h.Memo.Current.Text);
        }
    }

    [Fact]
    public void Select_all_copy_and_paste_work_in_the_text_and_belong_to_the_text()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Type("abc def");
            Assert.True(h.Key(Keys.A, KeyModifiers.Control));
            Assert.True(h.Key(Keys.C, KeyModifiers.Control));
            Assert.Equal("abc def", h.Clipboard.Text);
            h.Key(Keys.End);
            Assert.True(h.Key(Keys.V, KeyModifiers.Control));
            Assert.Equal("abc defabc def", h.Memo.Current.Text);
            Assert.Single(h.Memo.Pages);
            Assert.Equal(0, h.CloseRequests);
        }
    }

    [Fact]
    public void Undo_and_redo_work_in_the_text()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Type("hello");
            Assert.True(h.Key(Keys.Z, KeyModifiers.Control));
            Assert.Equal(string.Empty, h.Memo.Current.Text);
            Assert.True(h.Key(Keys.Y, KeyModifiers.Control));
            Assert.Equal("hello", h.Memo.Current.Text);
        }
    }

    [Fact]
    public void A_paste_far_bigger_than_a_pad_can_hold_is_cut_to_the_limit_without_trouble()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Clipboard.Text = new string('x', 300_000);
            h.Key(Keys.V, KeyModifiers.Control);
            Assert.Equal(MemoStore.MaxLength, h.Memo.Current.Text.Length);
            Assert.True(h.Has($"1 word, {MemoStore.MaxLength} characters"));
            h.Type("more");
            Assert.Equal(MemoStore.MaxLength, h.Memo.Current.Text.Length);
            h.Wait(3);
            Assert.False(h.Memo.HasUnsavedChanges);
        }
    }

    [Fact]
    public void The_size_of_the_writing_follows_the_setting_and_the_limits_of_the_setting()
    {
        var (h, p) = Start(x => x.Settings.Update(s => s with { Time = s.Time with { MemoFontSize = 26 } }));
        using (h)
        {
            Assert.Equal(26f, p.EditorSizeDp);
            h.Settings.Update(s => s with { Time = s.Time with { MemoFontSize = 12 } });
            Assert.Equal(12f, p.EditorSizeDp);
            h.Settings.Update(s => s with { Time = s.Time with { MemoFontSize = 900 } });          // the settings keep it within what the pad can show
            Assert.InRange(p.EditorSizeDp, 10f, 48f);
        }
    }

    [Fact]
    public void The_pad_lists_the_time_a_page_was_last_written_in_the_persons_clock_style()
    {
        var (h, _) = Start(x => x.Settings.Update(s => s with { Time = s.Time with { Clock = ClockFormat.TwelveHour } }));
        using (h)
        {
            h.Now = new DateTime(2026, 11, 18, 15, 45, 0);
            h.Type("written in the afternoon");
            var before = h.Render();
            h.Settings.Update(s => s with { Time = s.Time with { Clock = ClockFormat.TwentyFourHour } });
            var after = h.Render();
            var list = h.Need("Memo pages", "list").Bounds;
            var differing = 0;
            for (var y = (int)list.Y; y < (int)list.Bottom; y++)
                for (var x = (int)list.X; x < (int)list.Right; x++)
                    if (before[x, y] != after[x, y]) differing++;
            Assert.True(differing > 20, "the time under the page's name is written the other way when the clock style changes");
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the pad changing under the panel

    [Fact]
    public void A_change_made_somewhere_else_shows_at_once_and_does_not_loop_back()
    {
        var (h, _) = Start(x => Pages(x, "one", "two"));
        using (h)
        {
            h.Memo.SetText("two, changed elsewhere");
            Assert.Equal("two, changed elsewhere", Editor(h));
            Assert.True(h.Has("3 words, 22 characters"));

            h.Memo.Select(0);
            Assert.Equal("one", Editor(h));
            Assert.True(h.Has("Page 1 of 2"));
            Assert.Equal("one", h.Need("Memo pages", "list").Value);

            var pages = h.Memo.Pages.Select(p => p.Text).ToArray();
            h.Wait(5);
            Assert.Equal(pages, h.Memo.Pages.Select(p => p.Text).ToArray());
        }
    }

    [Fact]
    public void A_pad_changed_while_the_panel_was_away_is_read_afresh_when_it_comes_back()
    {
        var (h, p) = Start(x => Pages(x, "old"));
        using (h)
        {
            p.Closed();
            h.Memo.SetText("new");
            h.Memo.AddPage();
            h.Memo.SetText("page two");
            p.Opening();
            Assert.Equal("page two", Editor(h));
            Assert.True(h.Has("Page 2 of 2"));
            Assert.True(h.Need("Memo text").Focused);
        }
    }

    [Fact]
    public void Closing_stops_listening_and_stops_the_clock_that_updates_the_saved_label()
    {
        var (h, p) = Start();
        using (h)
        {
            var timers = h.Clock.PendingTimers;
            p.Closed();
            Assert.True(h.Clock.PendingTimers < timers);
            var invalidated = h.Invalidations;
            h.Memo.SetText("typed elsewhere");
            h.Wait(5);
            Assert.Equal(invalidated, h.Invalidations);
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- accessibility and layout

    [Fact]
    public void Every_control_has_a_name_and_a_role_and_the_Tab_key_goes_through_them_in_a_sensible_order()
    {
        var (h, _) = Start(x => { Pages(x, "one", "two", "three"); x.Memo.Select(1); });
        using (h)
        {
            foreach (var n in h.Nodes)
            {
                Assert.False(string.IsNullOrWhiteSpace(n.Name), "a " + n.Role + " has no name");
                Assert.False(string.IsNullOrWhiteSpace(n.Role));
            }
            Assert.Equal("multi-line text", h.Need("Memo text").Role);
            Assert.Equal("list", h.Need("Memo pages").Role);

            var order = new List<string>();
            for (var i = 0; i < 10; i++)
            {
                var f = h.Focused;
                Assert.NotNull(f);
                if (order.Contains(f!.Name)) break;
                order.Add(f.Name);
                h.Key(Keys.Tab);
            }
            Assert.Equal(new[] { "Memo text", "Close Memo Pad", "Previous page", "Next page", "New page", "Delete page", "Copy all", "Memo pages" }, order.ToArray());
        }
    }

    [Fact]
    public void Shift_Tab_goes_back_and_a_disabled_arrow_is_skipped()
    {
        var (h, _) = Start(x => { Pages(x, "one", "two"); x.Memo.Select(0); });
        using (h)
        {
            h.Key(Keys.Tab);                                          // Close
            h.Key(Keys.Tab);                                          // Previous page is out of use on the first page
            Assert.Equal("Next page", h.Focused?.Name);
            h.Key(Keys.Tab, KeyModifiers.Shift);
            Assert.Equal("Close Memo Pad", h.Focused?.Name);
        }
    }

    [Fact]
    public void The_keyboard_can_turn_pages_with_Space_on_the_arrows_and_add_one_with_the_button()
    {
        var (h, _) = Start(x => { Pages(x, "one", "two"); x.Memo.Select(0); });
        using (h)
        {
            Assert.True(h.TabTo("Next page", "button"));
            h.Key(Keys.Space);
            Assert.Equal(1, h.Memo.CurrentIndex);
            Assert.True(h.TabTo("New page", "button"));
            h.Key(Keys.Enter);
            Assert.Equal(3, h.Memo.Pages.Count);
        }
    }

    [Fact]
    public void Nothing_overlaps_and_everything_fits_across_sizes_scales_text_sizes_and_contrast()
    {
        var shapes = new (int W, int H, float Scale, double Text, bool Contrast)[]
        {
            (940, 640, 1f, 1.0, false),
            (940, 640, 1f, 1.6, false),
            (940, 640, 1f, 2.0, true),
            (700, 520, 1f, 1.0, false),
            (520, 460, 1f, 1.3, false),
            (420, 360, 1f, 1.0, true),
            (1200, 820, 1.5f, 1.0, false),
            (1400, 1000, 2f, 1.6, true),
        };
        var states = new Action<PanelHarness>?[]
        {
            null,
            x => Pages(x, "a first line that is long enough to need cutting short somewhere along the way", "two", "three"),
            x => Directory.CreateDirectory(x.FilePath("memo.json")),
        };
        foreach (var (w, hgt, scale, text, contrast) in shapes)
        {
            for (var i = 0; i < states.Length; i++)
            {
                var label = $"{w}x{hgt} at {scale}, text {text}{(contrast ? ", high contrast" : string.Empty)}, state {i}";
                var (h, _) = Start(x => { x.Themes.Update(contrast, text, true); states[i]?.Invoke(x); }, w, hgt, scale);
                using (h)
                {
                    if (i == 2)
                    {
                        h.Type("this cannot be written");
                        h.Wait(8);
                        Assert.True(h.Has("Pad not saved yet - trying again"), label);
                    }
                    var nodes = h.Nodes.ToList();
                    foreach (var n in nodes)
                        Assert.True(n.Bounds.X >= -0.5f && n.Bounds.Y >= -0.5f && n.Bounds.Right <= w + 0.5f && n.Bounds.Bottom <= hgt + 0.5f, $"{n.Name} leaves the panel at {label}: {n.Bounds}");
                    foreach (var n in nodes.Where(n => n.Role == "button"))
                        Assert.True(n.Bounds.Width >= 24 * scale - 1 && n.Bounds.Height >= 24 * scale - 1, $"{n.Name} is too small to hit at {label}: {n.Bounds}");
                    Assert.True(h.Need("Memo text").Bounds.Height >= 40 * scale, "the writing area keeps a usable height at " + label);
                    for (var a = 0; a < nodes.Count; a++)
                        for (var b = a + 1; b < nodes.Count; b++)
                            Assert.False(Overlap(nodes[a].Bounds, nodes[b].Bounds), $"{nodes[a].Name} and {nodes[b].Name} overlap at {label}: {nodes[a].Bounds} / {nodes[b].Bounds}");
                }
            }
        }
    }

    [Fact]
    public void The_pad_is_painted_pale_yellow_in_the_ordinary_theme_and_in_the_themes_own_colours_in_high_contrast()
    {
        var (h, _) = Start();
        using (h)
        {
            var b = h.Need("Memo text").Bounds;
            var pad = h.Render()[(int)(b.X + b.Width / 2), (int)(b.Bottom - 20)];
            Assert.Equal(0xFFFBF3C4u, pad);

            h.Themes.Update(true, 1.0, true);
            var hc = h.Render()[(int)(b.X + b.Width / 2), (int)(b.Bottom - 20)];
            Assert.NotEqual(0xFFFBF3C4u, hc);
        }
    }

    [Fact]
    public void The_text_on_the_pad_can_be_read_in_both_themes()
    {
        var pad = WalnutDesk.Core.Imaging.Rgba.FromHex(0xFBF3C4);
        var t = Theme.Create(TestFonts.Get(), false);
        Assert.True(Theme.Contrast(t.Ink, pad) >= 7.0, "writing on the pad");
        Assert.True(Theme.Contrast(t.InkSoft, t.PaperShade) >= 4.5, "the counts under the pad");
        Assert.True(Theme.Contrast(t.Danger, t.PaperShade) >= 4.5, "the warning that the pad could not be saved");
        var hc = Theme.Create(TestFonts.Get(), true);
        Assert.True(Theme.Contrast(hc.Danger, hc.Paper) >= 4.5, "the same warning in high contrast");
    }
}
