using WalnutDesk.Components.Panels;
using WalnutDesk.Components.Ui;
using WalnutDesk.Core.Apps;
using WalnutDesk.Core.Windows;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Core.Tests;

public class BookshelfPanelTests
{
    // names the built-in rules file as: Accessories (Calculator, Notepad), Development (Terminal), Internet (Firefox, Edge), Productivity (Word),
    // Multimedia (Spotify), System Tools (Task Manager), Utilities (7-Zip), Games (Steam) and Other (Zebra Thing, 1Password is a number)
    private static readonly string[] Names = { "Calculator", "Notepad", "Terminal", "Firefox", "Edge", "Word", "Spotify", "Task Manager", "7-Zip", "Steam", "Zebra Thing", "Apple Thing", "Quokka" };

    private static (PanelHarness H, BookshelfPanel P) Start(bool open = true, int width = 920, int height = 660)
    {
        var h = new PanelHarness();
        foreach (var n in Names) h.Source.Add(n);
        h.LoadApps();
        var p = new BookshelfPanel(h.Services);
        if (open) h.Open(p, width, height);
        return (h, p);
    }

    private static string[] Listed(PanelHarness h) => h.Need("All programs", "list").Value.Length == 0 ? Array.Empty<string>() : new[] { h.Need("All programs", "list").Value };

    // ------------------------------------------------------------------------------------------------------------------------------- the shelf

    [Fact]
    public void The_shelf_has_a_binder_for_each_kind_in_the_order_they_stand()
    {
        var (h, _) = Start();
        using (h)
        {
            var binders = h.Nodes.Where(n => n.Role == "button" && AppCategories.InShelfOrder.Any(c => n.Name.StartsWith(AppCategories.Title(c), StringComparison.Ordinal))).ToList();
            Assert.Equal(9, binders.Count);
            Assert.Equal(AppCategories.InShelfOrder.Select(AppCategories.Title), binders.Select(b => b.Name.Split(',')[0]));
            // two shelves: the first five, then the rest, each row left to right
            Assert.True(binders[0].Bounds.Y < binders[8].Bounds.Y);
            Assert.True(binders[0].Bounds.X < binders[1].Bounds.X);
            Assert.True(binders[5].Bounds.Y > binders[4].Bounds.Y);
        }
    }

    [Fact]
    public void Each_binder_says_how_many_programs_it_holds_and_an_empty_one_says_so()
    {
        var (h, _) = Start();
        using (h)
        {
            Assert.True(h.Has("Accessories, 2 programs", "button"));
            Assert.True(h.Has("Internet, 2 programs", "button"));
            Assert.True(h.Has("Games, 1 program", "button"));
            Assert.True(h.Has("Development, 1 program", "button"));
        }

        var empty = new PanelHarness();
        using (empty)
        {
            empty.Source.Add("Notepad");
            empty.LoadApps();
            empty.Open(new BookshelfPanel(empty.Services));
            Assert.True(empty.Has("Games, empty", "button"));
        }
    }

    [Fact]
    public void A_program_no_rule_places_is_filed_in_Other()
    {
        var (h, _) = Start();
        using (h)
        {
            Assert.True(h.Has("Other, 3 programs", "button"));
            h.Click("Other, 3 programs");
            var apps = h.Need("Other", "grid");
            Assert.Equal("Apple Thing", apps.Value);
        }
    }

    [Fact]
    public void The_persons_own_filing_moves_a_program_to_another_binder()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Settings.Update(s => s with { Bookshelf = s.Bookshelf with { CategoryOverrides = new Dictionary<string, string> { ["Quokka"] = "Games" } } });
            h.Apps.Refile();
            Assert.True(h.Has("Games, 2 programs", "button"));
            Assert.True(h.Has("Other, 2 programs", "button"));
        }
    }

    [Fact]
    public void An_unknown_binder_name_in_the_persons_filing_means_Other()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Settings.Update(s => s with { Bookshelf = s.Bookshelf with { CategoryOverrides = new Dictionary<string, string> { ["Notepad"] = "Gizmos" } } });
            h.Apps.Refile();
            Assert.True(h.Has("Other, 4 programs", "button"));
            Assert.True(h.Has("Accessories, 1 program", "button"));
        }
    }

    [Fact]
    public void An_unreadable_or_empty_start_menu_is_said_on_the_shelf()
    {
        var h = new PanelHarness();
        using (h)
        {
            h.Source.ThrowOnDiscover = true;
            h.LoadApps();
            h.Open(new BookshelfPanel(h.Services));
            Assert.True(h.ShowsText("could not be read"));
        }
        var h2 = new PanelHarness();
        using (h2)
        {
            h2.LoadApps();
            h2.Open(new BookshelfPanel(h2.Services));
            Assert.True(h2.ShowsText("No programs were found"));
        }
        var h3 = new PanelHarness();
        using (h3)
        {
            h3.Source.Add("Notepad");
            h3.Open(new BookshelfPanel(h3.Services));              // before the first look has finished
            Assert.True(h3.ShowsText("Reading the Start Menu"));
            h3.Clock.Drain();
            Assert.False(h3.ShowsText("Reading the Start Menu"));
            Assert.True(h3.Has("Accessories, 1 program", "button"));
        }
    }

    [Fact]
    public void The_arrow_keys_move_along_the_shelves_and_Enter_opens_a_binder()
    {
        var (h, _) = Start();
        using (h)
        {
            Assert.StartsWith("Accessories", h.Focused?.Name);
            h.Key(Keys.Right);
            Assert.StartsWith("Development", h.Focused?.Name);
            h.Key(Keys.Down);                                         // the second shelf, same place along
            Assert.True(h.Focused?.Name.StartsWith("System Tools") == true || h.Focused?.Name.StartsWith("Utilities") == true || h.Focused?.Name.StartsWith("Games") == true, h.Focused?.Name);
            h.Key(Keys.Home);
            Assert.StartsWith("Accessories", h.Focused?.Name);
            h.Key(Keys.End);
            Assert.StartsWith("Other", h.Focused?.Name);
            h.Key(Keys.Left);
            Assert.StartsWith("Games", h.Focused?.Name);
            h.Key(Keys.Enter);
            Assert.True(h.Has("Games", "text"));
            Assert.Equal("Steam", h.Need("Games", "grid").Value);
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- a binder

    [Fact]
    public void Opening_a_binder_shows_its_programs_and_starting_one_goes_through_the_start_menu()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Click("Internet, 2 programs");
            Assert.Equal("Edge", h.Need("Internet", "grid").Value);
            h.Key(Keys.Right);
            h.Key(Keys.Enter);
            Assert.Single(h.Source.Launched);
            Assert.Equal("Firefox", h.Source.Launched[0].Name);
            Assert.Contains("Started Firefox", h.Announcements.Last());
            Assert.Equal(1, h.CloseRequests);
        }
    }

    [Fact]
    public void The_shelf_stays_open_after_a_launch_when_the_person_says_so()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Settings.Update(s => s with { Bookshelf = s.Bookshelf with { CloseWhenLaunching = false } });
            h.Click("Games, 1 program");
            h.Click("Open", "button");
            Assert.Single(h.Source.Launched);
            Assert.Equal(0, h.CloseRequests);
        }
    }

    [Fact]
    public void A_binder_pins_and_unpins_its_programs_to_the_drawer()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Click("Accessories, 2 programs");
            Assert.True(h.Has("Pin to drawer", "button"));
            h.Click("Pin to drawer", "button");
            Assert.Equal(new[] { "Calculator" }, h.Drawer.Pinned.Select(p => p.Name).ToArray());
            Assert.True(h.Has("Unpin from drawer", "button"));
            Assert.Contains("Pinned Calculator", h.Announcements.Last());
            h.Click("Unpin from drawer", "button");
            Assert.Empty(h.Drawer.Pinned);
            Assert.Contains("Removed Calculator", h.Announcements.Last());
        }
    }

    [Fact]
    public void An_empty_binder_explains_itself_and_has_nothing_to_open()
    {
        var h = new PanelHarness();
        using (h)
        {
            h.Source.Add("Notepad");
            h.LoadApps();
            h.Open(new BookshelfPanel(h.Services));
            h.Click("Games, empty");
            Assert.True(h.ShowsText("binder is empty"));
            Assert.False(h.Need("Open", "button").Enabled);
            Assert.False(h.Need("Pin to drawer", "button").Enabled);
            h.Key(Keys.Escape);
            Assert.True(h.Has("Bookshelf", "text"));
            Assert.StartsWith("Games", h.Focused?.Name);
        }
    }

    [Fact]
    public void Escape_goes_from_a_binder_to_the_shelf_and_from_the_shelf_closes_it()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Click("Accessories, 2 programs");
            h.Key(Keys.Escape);
            Assert.Equal(0, h.CloseRequests);
            Assert.True(h.Has("Bookshelf", "text"));
            h.Key(Keys.Escape);
            Assert.Equal(1, h.CloseRequests);
        }
    }

    [Fact]
    public void A_program_that_will_not_start_is_reported_and_the_shelf_stays()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Source.OnLaunch = _ => new LaunchResult(LaunchOutcome.Failed, "No such file");
            h.Click("Games, 1 program");
            h.Key(Keys.Enter);
            Assert.Contains("did not start: No such file", h.Announcements.Last());
            Assert.Equal(0, h.CloseRequests);
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the index book

    [Fact]
    public void ALL_APPS_lists_every_program_from_A_to_Z_and_the_numbered_ones_last()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Click("All apps", "button");
            Assert.True(h.Has("ALL APPS", "text"));
            Assert.Equal("Search all programs", h.Focused?.Name);
            Assert.Equal("Apple Thing", h.Need("All programs", "list").Value);
            var letters = h.Need("Letters", "tab list");
            Assert.NotNull(letters);

            // every program is reachable in order by pressing Down
            var seen = new List<string>();
            h.Key(Keys.Down);
            for (var i = 0; i < Names.Length; i++)
            {
                seen.Add(h.Need("All programs", "list").Value);
                h.Key(Keys.Down);
            }
            var expected = Names.Where(n => char.IsLetter(n[0])).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).Concat(Names.Where(n => !char.IsLetter(n[0]))).ToList();
            Assert.Equal(expected, seen);
        }
    }

    [Fact]
    public void Thumb_tabs_turn_to_a_letter_and_follow_the_list()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Click("All apps", "button");
            Assert.Equal("A", h.Need("Letters", "tab list").Value);
            // the tabs are a strip of letters; pointing at the one for "S" turns to Spotify
            var strip = h.Need("Letters", "tab list");
            var letters = new[] { 'A', 'C', 'E', 'F', 'N', 'Q', 'S', 'T', 'W', 'Z', '#' };
            var tabH = Math.Min(strip.Bounds.Height / letters.Length, 30f);
            h.ClickAt(strip.Bounds.X + 16f, strip.Bounds.Y + Array.IndexOf(letters, 'S') * tabH + tabH / 2f);
            Assert.Equal("S", h.Need("Letters", "tab list").Value);
            Assert.Equal("Spotify", h.Need("All programs", "list").Value);

            Assert.True(h.TabTo("All programs", "list"));       // the click left the keyboard on the tabs
            h.Key(Keys.Down);                                  // on from Spotify to Steam, still the letter S
            Assert.Equal("Steam", h.Need("All programs", "list").Value);
            Assert.Equal("S", h.Need("Letters", "tab list").Value);
            h.Key(Keys.Down);
            Assert.Equal("T", h.Need("Letters", "tab list").Value);
        }
    }

    [Fact]
    public void The_tabs_can_be_used_from_the_keyboard()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Click("All apps", "button");
            h.Key(Keys.Down);                                  // into the list
            Assert.Equal("All programs", h.Focused?.Name);
            h.Key(Keys.Right);                                 // across to the tabs
            Assert.Equal("Letters", h.Focused?.Name);
            h.Key(Keys.End);
            Assert.Equal("#", h.Need("Letters", "tab list").Value);
            Assert.Equal("7-Zip", h.Need("All programs", "list").Value);
            h.Key(Keys.Home);
            Assert.Equal("A", h.Need("Letters", "tab list").Value);
            Assert.Equal("Apple Thing", h.Need("All programs", "list").Value);
        }
    }

    [Fact]
    public void Search_finds_programs_and_ranks_the_best_match_first()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Click("All apps", "button");
            h.Type("ed");
            Assert.Equal("Edge", h.Need("All programs", "list").Value);                  // starts with "ed" before any that merely contain it
            Assert.False(h.Has("Letters", "tab list") && h.Need("Letters", "tab list").Bounds.Width > 0, "the tabs go away while searching");
            h.Key(Keys.Enter);
            Assert.Equal("Edge", h.Source.Launched.Single().Name);
        }
    }

    [Fact]
    public void Search_with_no_match_says_so_and_Escape_clears_it_before_going_back()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Click("All apps", "button");
            h.Type("qqqq");
            Assert.True(h.ShowsText("No program matches"));
            Assert.False(h.Need("Open", "button").Enabled);
            h.Key(Keys.Escape);
            Assert.False(h.ShowsText("No program matches"));
            Assert.True(h.Has("ALL APPS", "text"));
            h.Key(Keys.Escape);
            Assert.True(h.Has("Bookshelf", "text"));
        }
    }

    [Fact]
    public void Typing_on_the_shelf_or_in_a_binder_starts_a_search_of_every_program()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Type("s");
            Assert.True(h.Has("ALL APPS", "text"));
            Assert.Equal("Search all programs", h.Focused?.Name);
            Assert.Equal("s", h.Need("Search all programs", "text field").Value);
        }
        var (h2, _) = Start();
        using (h2)
        {
            h2.Click("Accessories, 2 programs");
            h2.Type("fire");
            Assert.True(h2.Has("ALL APPS", "text"));
            Assert.Equal("Firefox", h2.Need("All programs", "list").Value);
        }
        var (h3, _) = Start();
        using (h3)
        {
            h3.Type(" ");                                             // a space is not a search
            Assert.True(h3.Has("Bookshelf", "text"));
        }
    }

    [Fact]
    public void Typing_while_the_list_has_the_keyboard_goes_to_the_search_box()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Click("All apps", "button");
            h.Key(Keys.Down);
            Assert.Equal("All programs", h.Focused?.Name);
            h.Type("w");
            Assert.Equal("Search all programs", h.Focused?.Name);
            Assert.Equal("Word", h.Need("All programs", "list").Value);
        }
    }

    [Fact]
    public void Control_F_opens_the_index_book_from_anywhere_on_the_panel()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Click("Accessories, 2 programs");
            h.Key(Keys.F, KeyModifiers.Control);
            Assert.True(h.Has("ALL APPS", "text"));
        }
    }

    [Fact]
    public void The_index_book_can_be_turned_off()
    {
        var (h, _) = Start();
        using (h)
        {
            Assert.True(h.Has("All apps", "button"));
            h.Settings.Update(s => s with { Bookshelf = s.Bookshelf with { ShowAllAppsBook = false } });
            Assert.False(h.Has("All apps", "button"));
            h.Type("s");
            Assert.True(h.Has("Bookshelf", "text"));
            h.Key(Keys.F, KeyModifiers.Control);
            Assert.True(h.Has("Bookshelf", "text"));
        }
    }

    [Fact]
    public void The_list_follows_the_start_menu_while_the_book_is_open()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Click("All apps", "button");
            h.Source.Add("Aardvark");
            h.Apps.Refresh();
            h.Clock.Drain();
            Assert.Equal("Aardvark", h.Need("All programs", "list").Value);
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- looks and access

    [Fact]
    public void It_fits_a_small_screen_with_large_text_and_in_high_contrast()
    {
        var (h, _) = Start(width: 640, height: 480);
        using (h)
        {
            foreach (var (contrast, text) in new[] { (false, 1.0), (true, 1.0), (true, 1.75), (false, 2.0) })
            {
                h.Themes.Update(contrast, text, true);
                foreach (var step in new Action[] { () => { }, () => h.Click("Accessories, 2 programs"), () => h.Key(Keys.Escape), () => h.Click("All apps", "button"), () => h.Key(Keys.Escape) })
                {
                    step();
                    h.Render();
                    foreach (var n in h.Nodes)
                    {
                        Assert.True(n.Bounds.X >= -1 && n.Bounds.Right <= 641, $"{n.Name} sticks out sideways (contrast={contrast}, text={text}): {n.Bounds}");
                        Assert.True(n.Bounds.Y >= -1 && n.Bounds.Bottom <= 481, $"{n.Name} sticks out vertically (contrast={contrast}, text={text}): {n.Bounds}");
                    }
                }
            }
        }
    }

    [Fact]
    public void Every_control_has_a_name_and_can_be_reached_from_the_keyboard()
    {
        var (h, _) = Start();
        using (h)
        {
            Assert.All(h.Nodes.Where(n => n.Role is "button" or "grid" or "list" or "text field"), n => Assert.False(string.IsNullOrWhiteSpace(n.Name)));
            Assert.True(h.TabTo("All apps", "button"));
            h.Key(Keys.Enter);
            Assert.True(h.TabTo("Back to shelf", "button"));
            h.Key(Keys.Enter);
            Assert.True(h.Has("Bookshelf", "text"));
            Assert.True(h.TabTo("Close Bookshelf", "button"));
            h.Key(Keys.Enter);
            Assert.Equal(1, h.CloseRequests);
        }
    }

    [Fact]
    public void It_is_sized_for_the_screen_and_paints_wood_with_rounded_corners()
    {
        var (h, p) = Start();
        using (h)
        {
            Assert.Equal(920, p.PreferredSize(1f, new(1920, 1040)).Width);
            Assert.True(p.PreferredSize(1f, new(800, 600)).Width <= 800 - 48);
            var b = h.Render();
            Assert.Equal(0u, b[0, 0] >> 24);
            Assert.Equal(255u, b[b.Width / 2, 5] >> 24);
            Assert.True(UiRig.HasInk(b, new(b.Width / 2 - 100, b.Height / 2, 200, 40)));
        }
    }

    [Fact]
    public void Closing_stops_listening_to_the_start_menu_and_the_drawer()
    {
        var (h, p) = Start();
        using (h)
        {
            p.Closed();
            var before = h.Invalidations;
            h.Source.Add("Late Arrival");
            h.Apps.Refresh();
            h.Clock.Drain();
            h.Drawer.Pin(h.Source.Apps[0]);
            Assert.Equal(before, h.Invalidations);
            p.Opening();
            Assert.True(h.Has("Other, 4 programs", "button") || h.Has("Other, 3 programs", "button") || h.ShowsText("Other"));
        }
    }
}
