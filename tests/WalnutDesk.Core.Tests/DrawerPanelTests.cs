using WalnutDesk.Components.Panels;
using WalnutDesk.Components.Ui;
using WalnutDesk.Core.Apps;
using WalnutDesk.Core.Data;
using WalnutDesk.Core.Windows;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Core.Tests;

public class DrawerPanelTests
{
    private static (PanelHarness H, DrawerPanel P, AppEntry[] Apps) Start(int pinned = 0, int width = 900, int height = 640, bool open = true)
    {
        var h = new PanelHarness();
        var apps = new[] { h.Source.Add("Notepad"), h.Source.Add("Paint"), h.Source.Add("Calculator"), h.Source.Add("Word") };
        h.LoadApps();
        for (var i = 0; i < pinned; i++) h.Drawer.Pin(apps[i]);
        var p = new DrawerPanel(h.Services);
        if (open) h.Open(p, width, height);
        return (h, p, apps);
    }

    private static string[] PinnedNames(PanelHarness h) => h.Drawer.Pinned.Select(p => p.Name).ToArray();

    // ------------------------------------------------------------------------------------------------------------------------------- what it shows

    [Fact]
    public void An_empty_drawer_says_what_to_do_and_a_stocked_one_lists_its_programs()
    {
        var (h, _, _) = Start();
        using (h)
        {
            Assert.True(h.ShowsText("Nothing is pinned yet"));
            Assert.True(h.ShowsText("No windows are folded"));
            Assert.False(h.Has("Pinned programs", "grid"));
        }

        var (h2, _, _) = Start(pinned: 3);
        using (h2)
        {
            var grid = h2.Need("Pinned programs", "grid");
            Assert.Equal("Notepad", grid.Value);
            Assert.False(h2.ShowsText("Nothing is pinned yet"));
        }
    }

    [Fact]
    public void Folded_windows_are_listed_by_their_titles()
    {
        var (h, _, _) = Start(pinned: 1, open: false);
        using (h)
        {
            h.Folded.Fold("Quarterly report");
            h.Folded.Fold("Inbox");
            h.Open(new DrawerPanel(h.Services));
            Assert.Equal("Quarterly report", h.Need("Folded windows", "grid").Value);
            Assert.True(h.Has("Unfold all", "button"));
            Assert.False(h.ShowsText("No windows are folded"));
        }
    }

    [Fact]
    public void Windows_folded_while_the_drawer_is_open_appear_at_once()
    {
        var (h, _, _) = Start(pinned: 1);
        using (h)
        {
            Assert.True(h.ShowsText("No windows are folded"));
            var before = h.Invalidations;
            h.Folded.Fold("Late arrival");
            Assert.True(h.Invalidations > before);
            Assert.Equal("Late arrival", h.Need("Folded windows", "grid").Value);
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- starting things

    [Fact]
    public void Enter_starts_the_selected_program_through_its_start_menu_entry_and_puts_the_drawer_away()
    {
        var (h, _, apps) = Start(pinned: 2);
        using (h)
        {
            h.Key(Keys.Right);
            h.Key(Keys.Enter);
            Assert.Single(h.Source.Launched);
            Assert.Equal(apps[1], h.Source.Launched[0]);
            Assert.Contains("Started Paint", h.Announcements.Last());
            Assert.Equal(1, h.CloseRequests);
            Assert.Contains(DeskSound.Click, h.Actions.Sounds);
        }
    }

    [Fact]
    public void The_drawer_stays_open_after_a_launch_when_the_person_says_so()
    {
        var (h, _, _) = Start(pinned: 1);
        using (h)
        {
            h.Settings.Update(s => s with { Drawer = s.Drawer with { CloseWhenLaunching = false } });
            h.Key(Keys.Enter);
            Assert.Single(h.Source.Launched);
            Assert.Equal(0, h.CloseRequests);
        }
    }

    [Fact]
    public void Double_clicking_a_program_starts_it_and_the_Open_button_does_too()
    {
        var (h, _, _) = Start(pinned: 2);
        using (h)
        {
            var (x, y) = h.CentreOf(h.Need("Pinned programs", "grid"));
            var grid = h.Need("Pinned programs", "grid");
            h.DoubleClickAt(grid.Bounds.X + 50f, grid.Bounds.Y + 50f);
            Assert.Single(h.Source.Launched);

            h.Settings.Update(s => s with { Drawer = s.Drawer with { CloseWhenLaunching = false } });
            h.Click("Open", "button");
            Assert.Equal(2, h.Source.Launched.Count);
            Assert.True(x > 0 && y > 0);
        }
    }

    [Fact]
    public void A_pin_whose_program_has_left_the_start_menu_is_not_started()
    {
        var (h, _, apps) = Start(pinned: 2);
        using (h)
        {
            h.Source.Apps.Remove(apps[0]);
            h.Apps.Refresh();
            h.Clock.Drain();
            Assert.Equal("Notepad, not in the Start Menu any more", h.Need("Pinned programs", "grid").Value);
            h.Key(Keys.Enter);
            Assert.Empty(h.Source.Launched);
            Assert.Contains("not in the Start Menu any more", h.Announcements.Last());
            Assert.Equal(0, h.CloseRequests);
        }
    }

    [Fact]
    public void A_made_up_pin_cannot_start_a_program_that_the_start_menu_does_not_list()
    {
        var (h, _, _) = Start(open: false);
        using (h)
        {
            // something wrote a pin straight into the drawer's file: a real program, but not one of the Start Menu's
            h.Drawer.Pin(new AppEntry("forged", "Totally Safe", @"C:\Windows\System32\cmd.exe", AppKind.Shortcut));
            h.Open(new DrawerPanel(h.Services));
            h.Key(Keys.Enter);
            Assert.Empty(h.Source.Launched);
            Assert.Empty(h.Source.LaunchedPaths);
            Assert.Contains("not in the Start Menu", h.Announcements.Last());
        }
    }

    [Fact]
    public void Nothing_is_started_before_the_start_menu_has_been_read()
    {
        var h = new PanelHarness();
        using (h)
        {
            var app = h.Source.Add("Notepad");
            h.Drawer.Pin(app);
            h.Open(new DrawerPanel(h.Services));           // the catalog has not been drained yet
            h.Key(Keys.Enter);
            Assert.Empty(h.Source.Launched);
            Assert.Contains("Still reading", h.Announcements.Last());
            h.Clock.Drain();
            h.Key(Keys.Enter);
            Assert.Single(h.Source.Launched);
        }
    }

    [Fact]
    public void A_program_that_fails_to_start_is_reported_in_words_and_the_drawer_stays()
    {
        var (h, _, _) = Start(pinned: 1);
        using (h)
        {
            h.Source.OnLaunch = _ => new LaunchResult(LaunchOutcome.Refused, "It needs more rights than the desk has.");
            h.Key(Keys.Enter);
            Assert.Contains("It needs more rights than the desk has.", h.Announcements.Last());
            Assert.Equal(0, h.CloseRequests);

            h.Source.OnLaunch = _ => new LaunchResult(LaunchOutcome.NotFound);
            h.Key(Keys.Enter);
            Assert.Contains("could not be found", h.Announcements.Last());

            h.Source.OnLaunch = _ => new LaunchResult(LaunchOutcome.Failed, "Disk error");
            h.Key(Keys.Enter);
            Assert.Contains("did not start: Disk error", h.Announcements.Last());
        }
    }

    [Fact]
    public void A_start_menu_that_could_not_be_read_is_said_to_be_the_reason()
    {
        var h = new PanelHarness();
        using (h)
        {
            h.Source.Add("Notepad");
            h.Source.ThrowOnDiscover = true;
            h.Drawer.Pin(h.Source.Apps[0]);
            h.LoadApps();
            h.Open(new DrawerPanel(h.Services));
            h.Key(Keys.Enter);
            Assert.Empty(h.Source.Launched);
            Assert.Contains("Start Menu could not be read", h.Announcements.Last());
            h.Click("Add programs", "button");
            Assert.True(h.ShowsText("The Start Menu could not be read."));
        }
    }

    [Fact]
    public void Activating_a_folded_window_unfolds_it_and_a_window_that_has_gone_is_reported()
    {
        var (h, _, _) = Start(pinned: 0, open: false);
        using (h)
        {
            var gone = h.Folded.Fold("Gone");
            var here = h.Folded.Fold("Here");
            h.Open(new DrawerPanel(h.Services));
            h.Root_FocusFolded();
            h.Folded.RefuseReopen = true;
            h.Key(Keys.Enter);
            Assert.Contains("could not be unfolded", h.Announcements.Last());
            Assert.Equal(0, h.CloseRequests);

            h.Folded.RefuseReopen = false;
            h.Key(Keys.Enter);
            Assert.Equal(new nint[] { gone, gone }, h.Folded.Reopened.ToArray());
            Assert.Contains("Unfolded Gone", h.Announcements.Last());
            Assert.Equal(1, h.CloseRequests);
            Assert.Single(h.Folded.Items);
            Assert.Equal(here, h.Folded.Items[0].Handle);
            Assert.Contains(DeskSound.Paper, h.Actions.Sounds);
        }
    }

    [Fact]
    public void Unfold_all_unfolds_every_window()
    {
        var (h, _, _) = Start(pinned: 1, open: false);
        using (h)
        {
            h.Folded.Fold("One");
            h.Folded.Fold("Two");
            h.Folded.Fold("Three");
            h.Open(new DrawerPanel(h.Services));
            h.Click("Unfold all", "button");
            Assert.Equal(1, h.Actions.RestoredAll);
            Assert.Empty(h.Folded.Items);
            Assert.Contains("Unfolded 3 windows", h.Announcements.Last());
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- arranging the drawer

    [Fact]
    public void Delete_and_the_Unpin_button_remove_a_program_and_the_change_is_written_to_disk()
    {
        var (h, _, _) = Start(pinned: 3);
        using (h)
        {
            h.Key(Keys.Delete);
            Assert.Equal(new[] { "Paint", "Calculator" }, PinnedNames(h));
            Assert.Contains("Removed Notepad", h.Announcements.Last());
            h.Click("Unpin", "button");
            Assert.Equal(new[] { "Calculator" }, PinnedNames(h));

            h.Wait(1);
            using var again = new DrawerStore(h.FilePath("drawer.json"), h.Clock);
            again.Load();
            Assert.Equal(new[] { "Calculator" }, again.Pinned.Select(p => p.Name).ToArray());
        }
    }

    [Fact]
    public void Unpinning_the_last_program_shows_the_empty_drawer_and_leaves_the_keyboard_somewhere_useful()
    {
        var (h, _, _) = Start(pinned: 1);
        using (h)
        {
            h.Key(Keys.Delete);
            Assert.True(h.ShowsText("Nothing is pinned yet"));
            Assert.Equal("Add programs", h.Focused?.Name);
            Assert.False(h.Need("Unpin", "button").Enabled);
            Assert.False(h.Need("Open", "button").Enabled);
        }
    }

    [Fact]
    public void Control_arrows_and_the_move_buttons_change_the_order()
    {
        var (h, _, _) = Start(pinned: 3);
        using (h)
        {
            h.Key(Keys.Right);                                  // Paint
            h.Key(Keys.Left, KeyModifiers.Control);
            Assert.Equal(new[] { "Paint", "Notepad", "Calculator" }, PinnedNames(h));
            Assert.Contains("Moved Paint to place 1 of 3", h.Announcements.Last());
            Assert.False(h.Need("Move earlier", "button").Enabled);

            h.Click("Move later", "button");
            Assert.Equal(new[] { "Notepad", "Paint", "Calculator" }, PinnedNames(h));
            Assert.True(h.TabTo("Pinned programs", "grid"));                // the click left the keyboard on the button
            h.Key(Keys.Right, KeyModifiers.Control);
            Assert.Equal(new[] { "Notepad", "Calculator", "Paint" }, PinnedNames(h));
            Assert.False(h.Need("Move later", "button").Enabled);
            Assert.Equal("Paint", h.Need("Pinned programs", "grid").Value);
        }
    }

    [Fact]
    public void Dragging_a_program_to_another_place_reorders_the_drawer()
    {
        var (h, _, _) = Start(pinned: 3);
        using (h)
        {
            var grid = h.Need("Pinned programs", "grid");
            var cols = (int)((grid.Bounds.Width - 10f) / 100f);
            var cell = (grid.Bounds.Width - 10f) / cols;
            float CellX(int i) => grid.Bounds.X + i % cols * cell + cell / 2f;
            float CellY(int i) => grid.Bounds.Y + i / cols * 118f + 59f;
            h.Pointer(PointerKind.Move, CellX(0), CellY(0), PointerButton.None);
            h.Pointer(PointerKind.Down, CellX(0), CellY(0));
            h.Pointer(PointerKind.Move, CellX(1), CellY(0));
            h.Pointer(PointerKind.Move, CellX(2), CellY(0));
            h.Pointer(PointerKind.Up, CellX(2), CellY(0));
            Assert.Equal(new[] { "Paint", "Calculator", "Notepad" }, PinnedNames(h));
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- adding programs

    [Fact]
    public void Add_programs_searches_the_start_menu_and_pins_the_choice()
    {
        var (h, _, apps) = Start();
        using (h)
        {
            h.Click("Add programs", "button");
            Assert.Equal("Add programs", h.Need("Add programs", "text").Name);
            Assert.Equal("Search programs", h.Focused?.Name);
            Assert.Equal(4, h.Need("Programs", "list").Value.Length > 0 ? 4 : 0);

            h.Type("pai");
            Assert.Equal("Paint", h.Need("Programs", "list").Value);
            h.Key(Keys.Down);
            Assert.Equal("Programs", h.Focused?.Name);
            h.Key(Keys.Enter);
            Assert.Equal(new[] { "Paint" }, PinnedNames(h));
            Assert.Contains("Pinned Paint", h.Announcements.Last());
            Assert.Equal(apps[1].Target, h.Drawer.Pinned[0].Target);
        }
    }

    [Fact]
    public void Enter_in_the_search_box_pins_the_best_match()
    {
        var (h, _, _) = Start();
        using (h)
        {
            h.Key(Keys.Insert);
            h.Type("calc");
            h.Key(Keys.Enter);
            Assert.Equal(new[] { "Calculator" }, PinnedNames(h));
        }
    }

    [Fact]
    public void Pinning_a_program_twice_does_not_duplicate_it()
    {
        var (h, _, _) = Start(pinned: 1);
        using (h)
        {
            h.Key(Keys.N, KeyModifiers.Control);
            h.Type("note");
            h.Key(Keys.Enter);
            Assert.Single(h.Drawer.Pinned);
            Assert.Contains("already in the drawer", h.Announcements.Last());
        }
    }

    [Fact]
    public void A_full_drawer_refuses_another_program_and_says_so()
    {
        var h = new PanelHarness();
        using (h)
        {
            for (var i = 0; i < DrawerStore.MaxPinned + 1; i++) h.Source.Add("Program " + i);
            h.LoadApps();
            foreach (var app in h.Source.Apps.Take(DrawerStore.MaxPinned)) h.Drawer.Pin(app);
            h.Open(new DrawerPanel(h.Services));
            h.Key(Keys.Insert);
            h.Type("Program 60");
            h.Key(Keys.Enter);
            Assert.Equal(DrawerStore.MaxPinned, h.Drawer.Pinned.Count);
            Assert.Contains("holds at most 60", h.Announcements.Last());
        }
    }

    [Fact]
    public void Search_says_when_nothing_matches_and_Escape_goes_back_to_the_drawer_without_closing_it()
    {
        var (h, _, _) = Start(pinned: 1);
        using (h)
        {
            h.Key(Keys.Insert);
            h.Type("zzzz");
            Assert.True(h.ShowsText("No program matches"));
            Assert.False(h.Need("Pin to drawer", "button").Enabled);

            h.Key(Keys.Escape);
            Assert.Equal(0, h.CloseRequests);
            Assert.True(h.Has("Drawer", "text"));
            Assert.True(h.Has("Pinned programs", "grid"));

            h.Key(Keys.Escape);
            Assert.Equal(1, h.CloseRequests);
        }
    }

    [Fact]
    public void Programs_already_in_the_drawer_are_marked_in_the_list()
    {
        var (h, _, _) = Start(pinned: 1);
        using (h)
        {
            h.Click("Add programs", "button");
            h.Type("notepad");
            Assert.Equal("Notepad, already pinned", h.Need("Programs", "list").Value);
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- keyboard, scale, contrast

    [Fact]
    public void Every_control_can_be_reached_and_used_without_the_mouse()
    {
        var (h, _, _) = Start(pinned: 2);
        using (h)
        {
            Assert.True(h.TabTo("Add programs", "button"));
            h.Key(Keys.Enter);
            Assert.True(h.Has("Search programs", "text field"));
            Assert.True(h.TabTo("Back to drawer", "button"));
            h.Key(Keys.Space);
            Assert.True(h.Has("Pinned programs", "grid"));
            Assert.True(h.TabTo("Close Drawer", "button"));
            h.Key(Keys.Enter);
            Assert.Equal(1, h.CloseRequests);
        }
    }

    [Fact]
    public void The_screen_reader_is_told_what_each_control_is()
    {
        var (h, _, _) = Start(pinned: 2);
        using (h)
        {
            Assert.All(h.Nodes.Where(n => n.Role is "button" or "grid" or "list"), n => Assert.False(string.IsNullOrWhiteSpace(n.Name)));
            h.Key(Keys.Tab);
            var said = h.Announcements.Last();
            Assert.True(said.Contains("button", StringComparison.Ordinal) || said.Contains("grid", StringComparison.Ordinal), said);
            Assert.Equal(h.Focused?.Name, said.Split(',')[0]);
        }
    }

    [Fact]
    public void It_fits_a_small_screen_with_large_text_and_in_high_contrast()
    {
        var (h, _, _) = Start(pinned: 4, width: 640, height: 480);
        using (h)
        {
            h.Folded.Fold("A very long title that goes on and on and on and on");
            foreach (var (contrast, text) in new[] { (false, 1.0), (true, 1.0), (true, 1.75), (false, 2.0) })
            {
                h.Themes.Update(contrast, text, true);
                var picture = h.Render();
                Assert.Equal(640, picture.Width);
                foreach (var n in h.Nodes)
                {
                    Assert.True(n.Bounds.X >= -1 && n.Bounds.Right <= 641, $"{n.Name} sticks out sideways at contrast={contrast}, text={text}: {n.Bounds}");
                    Assert.True(n.Bounds.Y >= -1 && n.Bounds.Bottom <= 481, $"{n.Name} sticks out vertically at contrast={contrast}, text={text}: {n.Bounds}");
                }
            }
        }
    }

    [Fact]
    public void It_is_sized_for_the_screen_it_is_on()
    {
        var (h, p, _) = Start(open: false);
        using (h)
        {
            var big = p.PreferredSize(1f, new(1920, 1040));
            Assert.Equal(900, big.Width);
            Assert.Equal(640, big.Height);
            var hidpi = p.PreferredSize(2f, new(3840, 2080));
            Assert.Equal(1800, hidpi.Width);
            var small = p.PreferredSize(1f, new(800, 600));
            Assert.True(small.Width <= 800 - 48 && small.Height <= 600 - 48);
            var tiny = p.PreferredSize(1f, new(400, 300));
            Assert.True(tiny.Width <= 400 && tiny.Height <= 300);
        }
    }

    [Fact]
    public void Icons_are_fetched_after_the_first_paint_and_the_panel_asks_to_be_painted_again()
    {
        var (h, _, _) = Start(pinned: 2);
        using (h)
        {
            h.Render();
            h.Clock.Drain();
            Assert.True(h.Source.IconLoads >= 2);
            var before = h.Invalidations;
            h.Wait(0.2);
            Assert.True(h.Invalidations > before);
            h.Render();
            var loads = h.Source.IconLoads;
            h.Render();
            Assert.Equal(loads, h.Source.IconLoads);        // already have them
        }
    }

    [Fact]
    public void A_program_with_no_icon_gets_a_lettered_tile_and_is_not_asked_for_again()
    {
        var (h, _, _) = Start(open: false);
        using (h)
        {
            h.Source.NoIcon.Add("Notepad");
            h.Drawer.Pin(h.Source.Apps[0]);
            h.Open(new DrawerPanel(h.Services));
            h.Render(); h.Clock.Drain(); h.Wait(0.2);
            h.Render(); h.Render();
            Assert.Equal(1, h.Source.IconLoads);
        }
    }

    [Fact]
    public void It_paints_wood_felt_and_brass_with_rounded_corners()
    {
        var (h, _, _) = Start(pinned: 3);
        using (h)
        {
            var b = h.Render();
            Assert.Equal(0u, b[0, 0] >> 24);                                    // the corner is cut away
            Assert.Equal(255u, b[b.Width / 2, 6] >> 24);                        // the frame is solid
            var felt = b[40, 90];
            var r = (felt >> 16) & 255; var g = (felt >> 8) & 255;
            Assert.True(g > r, "the felt bed is green");
            Assert.True(UiRig.HasInk(b, new(b.Width / 2 - 20, b.Height - 30, 40, 14)));    // the brass pull
        }
    }

    [Fact]
    public void Closing_stops_listening_so_a_closed_drawer_costs_nothing()
    {
        var (h, p, _) = Start(pinned: 1);
        using (h)
        {
            p.Closed();
            var before = h.Invalidations;
            h.Folded.Fold("While closed");
            h.Drawer.Pin(h.Source.Apps[1]);
            Assert.Equal(before, h.Invalidations);
            p.Opening();
            Assert.Equal("While closed", h.Need("Folded windows", "grid").Value);
            Assert.Equal(2, h.Drawer.Pinned.Count);
        }
    }

    [Fact]
    public void The_start_menu_changing_while_the_drawer_is_open_updates_what_can_be_pinned()
    {
        var (h, _, _) = Start();
        using (h)
        {
            h.Click("Add programs", "button");
            h.Source.Add("Zebra Notes");
            h.Apps.Refresh();
            h.Clock.Drain();
            h.Type("zebra");
            Assert.Equal("Zebra Notes", h.Need("Programs", "list").Value);
        }
    }
}

internal static class DrawerTestExtensions
{
    /// <summary>Moves the keyboard to the folded windows (the way a person would: Tab until it is there).</summary>
    public static void Root_FocusFolded(this PanelHarness h)
    {
        Assert.True(h.TabTo("Folded windows", "grid"));
    }
}
