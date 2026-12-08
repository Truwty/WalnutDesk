using WalnutDesk.Components.Panels;
using WalnutDesk.Components.Ui;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Rendering.Text;
using WalnutDesk.Settings;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Core.Tests;

internal static class FirstRunRig
{
    public const string Title = "Close Welcome";
    public const string Begin = "Start using the desk";
    public const string Later = "Not now";
    public const string Startup = "Start with Windows";
    public const string Tray = "Icon in the notification area";
    public const string Sounds = "Small sounds";
    public const string Last = "All of this is also in Settings, under About.";

    public static (PanelHarness H, FirstRunPanel P) Start(Action<PanelHarness>? arrange = null, int width = 620, int height = 720, float scale = 1f)
    {
        var h = new PanelHarness();
        arrange?.Invoke(h);
        var p = new FirstRunPanel(h.Services);
        h.Open(p, width, height, scale);
        return (h, p);
    }

    public static void Seen(PanelHarness h) => h.Settings.Update(s => s with { Startup = s.Startup with { FirstRunCompleted = true } });

    public static string Value(PanelHarness h, string name) => h.Need(name, "switch").Value;

    /// <summary>Points at a control the way a person does: scrolled into view first (Tab), where it is down the page.</summary>
    public static void Press(PanelHarness h, string name, string role)
    {
        if (!h.Need(name, role).OnScreen) h.Reveal(name, role);
        h.ClickNode(h.Need(name, role));
    }
}

/// <summary>The welcome page: what it says, what it leaves for the person to choose, and what pressing each of its buttons does.</summary>
public class FirstRunPanelTests
{
    // ------------------------------------------------------------------------------------------------------------------------------- what is on it

    [Fact]
    public void It_opens_with_a_welcome_a_page_of_text_two_buttons_and_three_choices_none_made_for_the_person()
    {
        var (h, _) = FirstRunRig.Start();
        using (h)
        {
            Assert.True(h.Has(FirstRunRig.Title, "button"), "a way out");
            Assert.True(h.Has("Welcome", "group"), "the page");
            Assert.True(h.Has(FirstRunRig.Begin, "button"));
            Assert.True(h.Has(FirstRunRig.Later, "button"));
            Assert.True(h.ShowsText("A desk for your Windows programs"));
            Assert.Equal("off", FirstRunRig.Value(h, FirstRunRig.Startup));
            Assert.Equal("on", FirstRunRig.Value(h, FirstRunRig.Tray));
            Assert.Equal("off", FirstRunRig.Value(h, FirstRunRig.Sounds));
            Assert.False(h.Settings.Current.Startup.FirstRunCompleted);
            Assert.False(h.Actions.StartWithWindowsEnabled, "starting with Windows is the person's to switch on");
            Assert.False(h.Settings.Current.Audio.Enabled, "so are the sounds");
        }
    }

    [Fact]
    public void The_page_uses_the_name_the_product_has_in_Branding()
    {
        var (h, _) = FirstRunRig.Start();
        using (h)
            Assert.True(h.ShowsText(Branding.ShortName + " lays your programs out"), "the name comes from Branding, not from the page");
    }

    [Fact]
    public void The_page_says_how_to_use_the_desk_and_how_to_leave_it()
    {
        var (h, _) = FirstRunRig.Start();
        using (h)
        {
            Assert.True(h.ShowsText("Drag the paper above a window to move it"));
            Assert.True(h.ShowsText("Fold puts the window away on the desk"));
            Assert.True(h.ShowsText("Discard asks the program to close"), "discard is a request, not a kill");
            Assert.True(h.ShowsText("Choose Quit"));
            Assert.True(h.ShowsText("Win+L and Ctrl+Alt+Delete always work"));
            Assert.True(h.ShowsText("your programs keep running"));
        }
    }

    [Fact]
    public void The_page_says_what_the_desk_cannot_do()
    {
        var (h, _) = FirstRunRig.Start();
        using (h)
        {
            Assert.True(h.ShowsText("cannot show notifications from other programs"), "the limit on notifications");
            Assert.True(h.ShowsText("run as administrator"), "elevated programs are left alone");
            Assert.True(h.ShowsText("full-screen programs"), "so are full-screen ones");
            Assert.True(h.ShowsText("covers your wallpaper and the icons on your desktop"), "the desk hides the desktop while it shows");
            Assert.True(h.ShowsText("not by the graphics card and not with ray-tracing hardware"), "the room is drawn by the processor");
            Assert.True(h.ShowsText("Nothing is sent anywhere"), "nothing leaves the computer");
        }
    }

    [Fact]
    public void The_page_reads_in_the_order_it_is_drawn()
    {
        var (h, _) = FirstRunRig.Start();
        using (h)
        {
            // the status line (empty here) is read before the page, as on every panel, though it is drawn at the foot
            var page = h.Nodes.Where(n => n.Role is "text" or "switch" && n.Name != "Welcome" && n.Name != "Status").ToList();
            Assert.True(page.Count > 15, "the page has plenty to read");
            for (var i = 1; i < page.Count; i++)
                Assert.True(page[i].Bounds.Y >= page[i - 1].Bounds.Y - 0.5f, $"\"{page[i].Name}\" comes after \"{page[i - 1].Name}\" for a screen reader but is drawn above it");
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the shortcut keys

    [Fact]
    public void It_lists_the_five_shortcut_keys_the_person_has_each_with_what_it_opens()
    {
        var (h, _) = FirstRunRig.Start();
        using (h)
        {
            Assert.True(h.Has("Ctrl+Alt+D, The drawer"));
            Assert.True(h.Has("Ctrl+Alt+A, The bookshelf"));
            Assert.True(h.Has("Ctrl+Alt+N, The post box"));
            Assert.True(h.Has("Ctrl+Alt+C, The Control Panel"));
            Assert.True(h.Has("Ctrl+Alt+M, The memo pad"));
        }
    }

    [Fact]
    public void The_keys_listed_are_the_ones_in_the_settings_not_the_defaults()
    {
        var (h, _) = FirstRunRig.Start(x => x.Settings.Update(s => s with { Hotkeys = s.Hotkeys with { Drawer = "Ctrl+Shift+F9", Memo = "Ctrl+Alt+Y" } }));
        using (h)
        {
            Assert.True(h.Has("Ctrl+Shift+F9, The drawer"));
            Assert.True(h.Has("Ctrl+Alt+Y, The memo pad"));
            Assert.False(h.Has("Ctrl+Alt+D, "), "the old key is not shown");
            Assert.False(h.Has("Ctrl+Alt+M, "));
        }
    }

    [Fact]
    public void A_key_changed_while_the_page_is_open_changes_on_the_page()
    {
        var (h, _) = FirstRunRig.Start();
        using (h)
        {
            h.Settings.Update(s => s with { Hotkeys = s.Hotkeys with { Bookshelf = "Ctrl+Alt+Y" } });
            Assert.True(h.Has("Ctrl+Alt+Y, The bookshelf"));
            Assert.False(h.Has("Ctrl+Alt+A, "));
        }
    }

    [Fact]
    public void With_the_keys_switched_off_the_page_says_so_instead_of_listing_them()
    {
        var (h, _) = FirstRunRig.Start(x => x.Settings.Update(s => s with { Hotkeys = s.Hotkeys with { Enabled = false } }));
        using (h)
        {
            Assert.True(h.ShowsText("The shortcut keys are switched off"));
            Assert.False(h.Nodes.Any(n => n.Name.StartsWith("Ctrl+", StringComparison.Ordinal)), "no key is promised that does not work");
            h.Settings.Update(s => s with { Hotkeys = s.Hotkeys with { Enabled = true } });
            Assert.True(h.Has("Ctrl+Alt+D, The drawer"), "and they come back when they are switched on");
            Assert.False(h.ShowsText("The shortcut keys are switched off"));
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the three choices

    [Fact]
    public void Starting_with_Windows_is_asked_of_Windows_and_the_wish_is_remembered_and_can_be_taken_back()
    {
        var (h, _) = FirstRunRig.Start();
        using (h)
        {
            FirstRunRig.Press(h, FirstRunRig.Startup, "switch");
            Assert.True(h.Actions.StartWithWindowsEnabled, "Windows has been asked");
            Assert.True(h.Settings.Current.Startup.StartWithWindows, "the wish is remembered");
            Assert.Equal("on", FirstRunRig.Value(h, FirstRunRig.Startup));
            Assert.True(h.ShowsText("The desk will start when you sign in to Windows."));

            FirstRunRig.Press(h, FirstRunRig.Startup, "switch");
            Assert.False(h.Actions.StartWithWindowsEnabled);
            Assert.False(h.Settings.Current.Startup.StartWithWindows);
            Assert.Equal("off", FirstRunRig.Value(h, FirstRunRig.Startup));
            Assert.True(h.ShowsText("The desk will not start when you sign in to Windows."));
        }
    }

    [Fact]
    public void If_Windows_refuses_to_add_the_desk_the_switch_stays_off_and_the_person_is_told()
    {
        var (h, p) = FirstRunRig.Start(x => x.Actions.RefuseStartup = true);
        using (h)
        {
            FirstRunRig.Press(h, FirstRunRig.Startup, "switch");
            Assert.Equal("off", FirstRunRig.Value(h, FirstRunRig.Startup));
            Assert.False(h.Settings.Current.Startup.StartWithWindows, "a wish Windows did not grant is not remembered as if it had been");
            Assert.True(h.ShowsText("Windows would not add the desk to your start-up programs."));
            Assert.Equal(Tone.Danger, p.StatusTone);
        }
    }

    [Fact]
    public void If_Windows_refuses_to_remove_the_desk_the_switch_stays_on_and_says_where_to_turn_it_off()
    {
        var (h, _) = FirstRunRig.Start();
        using (h)
        {
            FirstRunRig.Press(h, FirstRunRig.Startup, "switch");
            h.Actions.RefuseStartup = true;
            FirstRunRig.Press(h, FirstRunRig.Startup, "switch");
            Assert.Equal("on", FirstRunRig.Value(h, FirstRunRig.Startup));
            Assert.True(h.Settings.Current.Startup.StartWithWindows);
            Assert.True(h.ShowsText("Windows Settings, under Apps, then Startup"));
        }
    }

    [Fact]
    public void The_start_up_switch_shows_what_Windows_says_not_what_was_remembered()
    {
        // Windows has the entry although the settings do not say so (put there by an earlier run, say)
        var (h, _) = FirstRunRig.Start(x => x.Actions.SetStartWithWindows(true));
        using (h)
            Assert.Equal("on", FirstRunRig.Value(h, FirstRunRig.Startup));

        // the settings say so but the person has since taken the entry out in Windows
        var (g, _) = FirstRunRig.Start(x => x.Settings.Update(s => s with { Startup = s.Startup with { StartWithWindows = true } }));
        using (g)
            Assert.Equal("off", FirstRunRig.Value(g, FirstRunRig.Startup));
    }

    [Fact]
    public void The_notification_area_switch_changes_the_setting_and_says_so()
    {
        var (h, _) = FirstRunRig.Start();
        using (h)
        {
            FirstRunRig.Press(h, FirstRunRig.Tray, "switch");
            Assert.False(h.Settings.Current.Startup.ShowTrayIcon);
            Assert.Equal("off", FirstRunRig.Value(h, FirstRunRig.Tray));
            Assert.True(h.ShowsText("Icon in the notification area: off."));
            FirstRunRig.Press(h, FirstRunRig.Tray, "switch");
            Assert.True(h.Settings.Current.Startup.ShowTrayIcon);
            Assert.True(h.ShowsText("Icon in the notification area: on."));
        }
    }

    [Fact]
    public void The_sounds_switch_changes_the_setting_and_plays_a_sample_only_when_it_is_turned_on()
    {
        var (h, _) = FirstRunRig.Start();
        using (h)
        {
            FirstRunRig.Press(h, FirstRunRig.Sounds, "switch");
            Assert.True(h.Settings.Current.Audio.Enabled);
            Assert.Equal(new[] { DeskSound.Paper }, h.Actions.Sounds.ToArray());
            FirstRunRig.Press(h, FirstRunRig.Sounds, "switch");
            Assert.False(h.Settings.Current.Audio.Enabled);
            Assert.Equal(1, h.Actions.Sounds.Count);
        }
    }

    [Fact]
    public void Choices_made_elsewhere_show_on_the_page_while_it_is_open()
    {
        var (h, _) = FirstRunRig.Start();
        using (h)
        {
            h.Settings.Update(s => s with { Startup = s.Startup with { ShowTrayIcon = false }, Audio = s.Audio with { Enabled = true } });
            Assert.Equal("off", FirstRunRig.Value(h, FirstRunRig.Tray));
            Assert.Equal("on", FirstRunRig.Value(h, FirstRunRig.Sounds));
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the buttons

    [Fact]
    public void Start_using_the_desk_marks_the_page_seen_and_asks_to_close()
    {
        var (h, _) = FirstRunRig.Start();
        using (h)
        {
            h.Click(FirstRunRig.Begin, "button");
            Assert.True(h.Settings.Current.Startup.FirstRunCompleted);
            Assert.Equal(1, h.CloseRequests);
            Assert.Contains(DeskSound.Click, h.Actions.Sounds);
        }
    }

    [Fact]
    public void What_the_person_chose_is_written_to_the_settings_file_where_the_next_run_finds_it()
    {
        var (h, _) = FirstRunRig.Start();
        using (h)
        {
            FirstRunRig.Press(h, FirstRunRig.Startup, "switch");
            FirstRunRig.Press(h, FirstRunRig.Sounds, "switch");
            h.Click(FirstRunRig.Begin, "button");
            h.Wait(1.0);
            using var again = SettingsStore.ForFile(h.FilePath("settings.json"), new FakeScheduler());
            again.Load();
            Assert.True(again.Current.Startup.FirstRunCompleted, "the page does not come back by itself");
            Assert.True(again.Current.Startup.StartWithWindows);
            Assert.True(again.Current.Audio.Enabled);
            Assert.True(again.Current.Startup.ShowTrayIcon);
        }
    }

    [Fact]
    public void Not_now_puts_the_page_away_and_leaves_it_to_come_back()
    {
        var (h, _) = FirstRunRig.Start();
        using (h)
        {
            h.Click(FirstRunRig.Later, "button");
            Assert.False(h.Settings.Current.Startup.FirstRunCompleted);
            Assert.Equal(1, h.CloseRequests);
        }
    }

    [Fact]
    public void The_close_button_and_Escape_do_the_same_as_Not_now()
    {
        var (h, _) = FirstRunRig.Start();
        using (h)
        {
            h.Click(FirstRunRig.Title, "button");
            Assert.Equal(1, h.CloseRequests);
            h.Key(Keys.Escape);
            Assert.Equal(2, h.CloseRequests);
            Assert.False(h.Settings.Current.Startup.FirstRunCompleted);
        }
    }

    [Fact]
    public void Opened_again_after_it_was_seen_it_offers_only_Done_and_changes_nothing()
    {
        var (h, _) = FirstRunRig.Start(FirstRunRig.Seen);
        using (h)
        {
            Assert.False(h.Has(FirstRunRig.Later, "button"), "there is nothing to put off");
            Assert.False(h.Has(FirstRunRig.Begin, "button"));
            Assert.Equal("Done", h.Focused?.Name);
            var before = h.Settings.Current;
            h.Click("Done", "button");
            Assert.Equal(1, h.CloseRequests);
            Assert.True(before == h.Settings.Current, "closing it changes no setting");
        }
    }

    [Fact]
    public void Opening_and_closing_without_touching_anything_changes_nothing()
    {
        var (h, p) = FirstRunRig.Start();
        using (h)
        {
            var before = h.Settings.Current;
            p.Closed();
            Assert.True(before == h.Settings.Current);
            Assert.False(h.Actions.StartWithWindowsEnabled);
            Assert.Equal(0, h.Actions.Sounds.Count);
            Assert.Equal(0, h.CloseRequests);
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the keyboard

    [Fact]
    public void The_keyboard_starts_on_the_main_button_and_announces_the_page()
    {
        var (h, _) = FirstRunRig.Start();
        using (h)
        {
            Assert.Equal(FirstRunRig.Begin, h.Focused?.Name);
            Assert.True(h.Announcements.Any(a => a.StartsWith("Welcome.", StringComparison.Ordinal) && a.Contains(FirstRunRig.Begin)), "what to do is said when it opens: " + string.Join(" | ", h.Announcements));
            h.Key(Keys.Enter);
            Assert.True(h.Settings.Current.Startup.FirstRunCompleted, "Enter on the first thing has the person start");
        }
    }

    [Fact]
    public void Tab_goes_round_the_way_out_the_three_switches_and_the_two_buttons_and_each_is_in_view()
    {
        var (h, _) = FirstRunRig.Start();
        using (h)
        {
            var seen = new List<string>();
            for (var i = 0; i < 12; i++)
            {
                var f = h.Focused;
                Assert.True(f is not null, "something has the keyboard");
                if (seen.Contains(f!.Name)) break;
                Assert.True(f.OnScreen, $"\"{f.Name}\" has the keyboard but is scrolled out of sight");
                seen.Add(f.Name);
                h.Key(Keys.Tab);
            }
            Assert.Equal(new[] { FirstRunRig.Begin, FirstRunRig.Later, FirstRunRig.Title, FirstRunRig.Startup, FirstRunRig.Tray, FirstRunRig.Sounds }, seen.ToArray());
        }
    }

    [Fact]
    public void Space_turns_a_switch_and_the_arrow_keys_read_down_the_page_from_wherever_the_keyboard_is()
    {
        var (h, _) = FirstRunRig.Start();
        using (h)
        {
            Assert.True(h.Need("A desk for your Windows programs").OnScreen);
            // from the main button
            var top = h.Need("A desk for your Windows programs").Bounds.Y;
            Assert.True(h.Key(Keys.Down), "a key the button does not use scrolls the page");
            Assert.True(h.Need("A desk for your Windows programs").Bounds.Y < top - 30f, "the page has moved up by about a line");
            h.Key(Keys.End);
            Assert.True(h.Need(FirstRunRig.Last).OnScreen, "End reads to the end");
            Assert.False(h.Need("A desk for your Windows programs").OnScreen);
            h.Key(Keys.Home);
            Assert.True(h.Need("A desk for your Windows programs").OnScreen, "Home reads from the start");

            // from a switch
            Assert.True(h.TabTo(FirstRunRig.Sounds, "switch"));
            h.Key(Keys.Space);
            Assert.True(h.Settings.Current.Audio.Enabled);
            h.Key(Keys.PageDown);
            Assert.Equal(FirstRunRig.Sounds, h.Focused?.Name);
        }
    }

    [Fact]
    public void Reopened_it_starts_again_at_the_top_with_the_keyboard_on_the_main_button()
    {
        var (h, p) = FirstRunRig.Start();
        using (h)
        {
            h.Key(Keys.End);
            Assert.False(h.Need("A desk for your Windows programs").OnScreen);
            h.Open(p);
            Assert.True(h.Need("A desk for your Windows programs").OnScreen);
            Assert.Equal(FirstRunRig.Begin, h.Focused?.Name);
        }
    }

    [Fact]
    public void Every_control_has_a_name_and_a_role_and_no_two_share_both()
    {
        var (h, _) = FirstRunRig.Start();
        using (h)
        {
            var controls = h.Nodes.Where(n => n.Role is not ("text" or "group")).ToList();
            Assert.True(controls.Count >= 6);
            foreach (var n in controls)
            {
                Assert.True(n.Name.Length > 0, "a control without a name: " + n.Bounds);
                Assert.True(n.Role.Length > 0);
            }
            Assert.Equal(0, controls.GroupBy(n => (n.Name, n.Role)).Count(g => g.Count() > 1));
            Assert.Equal(new[] { "button", "switch" }, controls.Select(n => n.Role).Distinct().OrderBy(r => r).ToArray());
        }
    }
}

/// <summary>Does the welcome page hold together on the screens and with the writing sizes real people have (the same checks, and the same shapes, as the Settings notebook).</summary>
public class FirstRunPanelLayoutTests
{
    private readonly record struct Shape(int W, int H, float Scale, double Text, bool Contrast)
    {
        public override string ToString() => $"{W}x{H} at {Scale}, text {Text}{(Contrast ? ", high contrast" : string.Empty)}";
    }

    private static readonly Shape[] Shapes =
    {
        new(620, 720, 1f, 1.0, false),          // the size it opens at
        new(620, 720, 1f, 1.6, false),
        new(620, 720, 1f, 2.0, true),
        new(480, 560, 1f, 1.0, false),
        new(420, 420, 1f, 1.0, false),
        new(372, 312, 1f, 1.0, false),          // the panel of the smallest screen
        new(700, 520, 1f, 1.3, false),
        new(900, 700, 1.5f, 1.0, false),
        new(1184, 624, 2f, 1.0, false),         // a small laptop screen at 200 percent
        new(1184, 624, 2f, 1.6, true),
        new(640, 480, 1f, 2.0, false),          // the smallest realistic panel with the largest writing
        new(360, 500, 1f, 1.0, false),          // narrow
        new(900, 480, 1f, 1.0, false),          // wide and short
    };

    private static (PanelHarness H, FirstRunPanel P) StartAt(Shape s) =>
        FirstRunRig.Start(x => x.Settings.Update(c => c with { Accessibility = c.Accessibility with { TextScale = s.Text, HighContrast = s.Contrast } }), s.W, s.H, s.Scale);

    private static void Check(bool ok, Func<string> message)
    {
        if (!ok) Assert.True(false, message());
    }

    private static bool Overlap(RectF a, RectF b) => a.X < b.Right - 0.5f && b.X < a.Right - 0.5f && a.Y < b.Bottom - 0.5f && b.Y < a.Bottom - 0.5f;

    private static bool Inside(RectF r, int w, int h) => r.X >= -0.5f && r.Y >= -0.5f && r.Right <= w + 0.5f && r.Bottom <= h + 0.5f;

    /// <summary>Reads down the page a screenful at a time, as a person does with Page Down, calling <paramref name="look"/> at each stop (and once more at the end).</summary>
    private static void ReadDown(PanelHarness h, Action<int> look)
    {
        for (var step = 0; step < 60; step++)
        {
            look(step);
            if (h.Need(FirstRunRig.Last).OnScreen) return;
            h.Key(Keys.PageDown);
        }
        Assert.True(false, "Page Down never reached the end of the page");
    }

    [Fact]
    public void Nothing_overlaps_leaves_the_panel_or_is_too_small_to_hit_at_any_size_or_place_on_the_page()
    {
        foreach (var s in Shapes)
        {
            var (h, _) = StartAt(s);
            using (h)
            {
                ReadDown(h, step =>
                {
                    var label = $"at {s}, after {step} screenfuls";
                    var nodes = h.OnScreenNodes.ToList();
                    foreach (var n in nodes)
                        Check(Inside(n.VisibleBounds, s.W, s.H), () => $"\"{n.Name}\" [{n.Role}] leaves the panel {label}: {n.VisibleBounds}");
                    foreach (var n in nodes.Where(n => n.Role is "button" or "switch"))
                        Check(n.Bounds.Width >= 24 * s.Scale - 1 && n.Bounds.Height >= 24 * s.Scale - 1, () => $"\"{n.Name}\" is too small to hit {label}: {n.Bounds}");
                    var seen = nodes.Where(n => n.Role != "group").ToList();
                    for (var a = 0; a < seen.Count; a++)
                        for (var b = a + 1; b < seen.Count; b++)
                            Check(!Overlap(seen[a].VisibleBounds, seen[b].VisibleBounds),
                                () => $"\"{seen[a].Name}\" [{seen[a].Role}] and \"{seen[b].Name}\" [{seen[b].Role}] overlap {label}: {seen[a].VisibleBounds} / {seen[b].VisibleBounds}");
                    Check(h.Has(FirstRunRig.Title, "button"), () => "there is always a way out " + label);
                    Check(h.Has(FirstRunRig.Begin, "button"), () => "the main button is always there " + label);
                });
            }
        }
    }

    [Fact]
    public void Every_button_is_wide_enough_for_its_name()
    {
        foreach (var s in Shapes)
        {
            var (h, _) = StartAt(s);
            using (h)
            {
                var theme = h.Themes.Current;
                foreach (var n in h.Nodes.Where(n => n.Role == "button" && n.Name is FirstRunRig.Begin or FirstRunRig.Later))
                {
                    // drawn at 14 dp with 10 dp of air on both sides (more where the button has a picture)
                    var needed = TextRenderer.Measure(theme.Sans, 14f * s.Scale * (float)s.Text, n.Name) + 20f * s.Scale;
                    Check(n.Bounds.Width >= needed - 0.5f, () => $"\"{n.Name}\" is {n.Bounds.Width:0.#} wide but its name needs {needed:0.#} at {s}");
                }
            }
        }
    }

    [Fact]
    public void The_page_keeps_a_useful_part_of_the_panel_whatever_the_writing_size()
    {
        foreach (var s in Shapes)
        {
            var (h, _) = StartAt(s);
            using (h)
            {
                var page = h.Need("Welcome", "group").Bounds;
                Check(page.Height >= s.H * 0.3f, () => $"only {page.Height:0} of {s.H} pixels are left for the page at {s}");
            }
        }
    }

    [Fact]
    public void The_two_buttons_sit_together_when_they_fit_and_one_under_the_other_when_they_do_not()
    {
        foreach (var s in Shapes)
        {
            var (h, _) = StartAt(s);
            using (h)
            {
                var start = h.Need(FirstRunRig.Begin, "button").Bounds;
                var later = h.Find(FirstRunRig.Later, "button")?.Bounds;
                if (later is null) continue;                         // gave way to leave room for the page: the close button and Escape do the same
                var l = later.Value;
                var together = Math.Abs(start.Y - l.Y) < 1f;
                if (together) Check(start.Right <= l.X + 0.5f, () => $"the main button is not before \"Not now\" at {s}: {start} / {l}");
                else Check(start.Bottom <= l.Y + 0.5f, () => $"the main button is not above \"Not now\" at {s}: {start} / {l}");
                Check(Math.Abs(l.Right - start.Right) < 1f || together, () => $"stacked buttons are different widths at {s}");
            }
        }
    }

    [Fact]
    public void The_welcome_draws_at_every_size_without_trouble()
    {
        foreach (var s in Shapes)
        {
            var (h, _) = StartAt(s);
            using (h)
            {
                var picture = h.Render();
                Assert.Equal(s.W, picture.Width);
                Assert.Equal(s.H, picture.Height);
                h.Key(Keys.End);
                _ = h.Render();
            }
        }
    }

    [Fact]
    public void Every_control_is_reached_with_Tab_and_scrolled_whole_into_view_with_room_for_its_ring()
    {
        foreach (var s in Shapes)
        {
            var (h, _) = StartAt(s);
            using (h)
            {
                var label = $"at {s}";
                var page = h.Need("Welcome", "group").Bounds;
                var wanted = h.Nodes.Where(n => n.Enabled && n.Role is "button" or "switch").Select(n => n.Name).ToList();
                var reached = new List<string>();
                for (var i = 0; i < 20; i++)
                {
                    var f = h.Focused;
                    if (f is null || reached.Contains(f.Name)) break;
                    reached.Add(f.Name);
                    Check(f.OnScreen, () => $"\"{f.Name}\" has the keyboard but is scrolled out of sight {label}");
                    Check(f.VisibleBounds.Height >= f.Bounds.Height - 1f && f.VisibleBounds.Width >= f.Bounds.Width - 1f, () => $"\"{f.Name}\" has the keyboard but only part of it is in view {label}: {f.VisibleBounds} of {f.Bounds}");
                    if (f.Role == "switch")
                        Check(f.Bounds.X - 2f * s.Scale >= page.X - 0.5f && f.Bounds.Right + 2f * s.Scale <= page.Right + 0.5f, () => $"the ring round \"{f.Name}\" would be cut off at the side of the page {label}: {f.Bounds} in {page}");
                    h.Key(Keys.Tab);
                }
                foreach (var w in wanted)
                    Check(reached.Contains(w), () => $"\"{w}\" was never reached with Tab {label}");
            }
        }
    }

    [Fact]
    public void The_rows_of_keys_stay_in_their_own_lines_whatever_the_width_and_writing_size()
    {
        foreach (var width in new[] { 330, 380, 440, 520, 620, 760 })
        {
            foreach (var text in new[] { 1.0, 1.5, 2.0 })
            {
                var s = new Shape(width, 700, 1f, text, false);
                var (h, _) = StartAt(s);
                using (h)
                {
                    var rows = h.Nodes.Where(n => n.Role == "text" && n.Name.StartsWith("Ctrl+Alt+", StringComparison.Ordinal)).ToList();
                    Assert.Equal(5, rows.Count);
                    for (var i = 1; i < rows.Count; i++)
                        Check(rows[i].Bounds.Y >= rows[i - 1].Bounds.Bottom - 0.5f, () => $"the row for \"{rows[i].Name}\" starts inside the one above at {s}: {rows[i - 1].Bounds} / {rows[i].Bounds}");
                    foreach (var r in rows)
                        Check(r.Bounds.Width > 0 && r.Bounds.Height >= 24f * text * 0.9f, () => $"a row is too small for its keys at {s}: {r.Bounds}");
                }
            }
        }
    }

    [Fact]
    public void The_welcome_survives_absurd_sizes_and_scales()
    {
        var sizes = new[] { (1, 1), (40, 40), (120, 90), (300, 200), (372, 312), (620, 720), (2400, 1600) };
        foreach (var scale in new[] { 1f, 2f, 3f })
        {
            foreach (var text in new[] { 1.0, 2.0 })
            {
                var (h, _) = FirstRunRig.Start(x => x.Settings.Update(c => c with { Accessibility = c.Accessibility with { TextScale = text } }), 620, 720, scale);
                using (h)
                {
                    foreach (var (w, hgt) in sizes)
                    {
                        h.Resize(w, hgt, scale);
                        _ = h.Nodes;
                        if (w >= 100 && hgt >= 80 && w * hgt <= 1_000_000) _ = h.Render();
                        h.Key(Keys.Tab);
                        h.Key(Keys.PageDown);
                        h.Key(Keys.Space);
                        h.Key(Keys.Escape);
                    }
                }
            }
        }
    }

    [Fact]
    public void The_preferred_size_grows_with_the_writing_and_never_asks_for_more_than_the_screen_has()
    {
        foreach (var scale in new[] { 1f, 1.5f, 2f })
        {
            foreach (var screen in new[] { new SizeI(800, 600), new SizeI(1366, 768), new SizeI(1920, 1080), new SizeI(3840, 2160) })
            {
                var before = new SizeI(0, 0);
                foreach (var text in new[] { 1.0, 1.4, 2.0 })
                {
                    using var h = new PanelHarness();
                    h.Settings.Update(c => c with { Accessibility = c.Accessibility with { TextScale = text } });
                    var panel = new FirstRunPanel(h.Services);
                    var size = panel.PreferredSize(scale, screen);
                    Assert.True(size.Width >= 1 && size.Height >= 1, "a size to draw");
                    Assert.True(size.Width <= screen.Width && size.Height <= screen.Height, $"{size.Width}x{size.Height} fits the {screen.Width}x{screen.Height} screen at {scale} with text {text}");
                    Assert.True(size.Width >= before.Width && size.Height >= before.Height, $"larger writing never gives a smaller page ({before.Width}x{before.Height} then {size.Width}x{size.Height}) at {scale} on {screen.Width}x{screen.Height}");
                    before = size;
                    panel.Dispose();
                }
            }
        }
    }

    [Fact]
    public void In_high_contrast_the_keys_are_drawn_as_plain_ink_outlines_and_the_page_is_not_blank()
    {
        var (h, _) = StartAt(new Shape(620, 720, 1f, 1.0, true));
        using (h)
        {
            var theme = h.Themes.Current;
            Assert.True(theme.HighContrast);
            var picture = h.Render();
            var ink = 0;
            var paper = 0;
            for (var y = 0; y < picture.Height; y += 2)
                for (var x = 0; x < picture.Width; x += 2)
                {
                    var p = picture[x, y];
                    var c = new Rgba((byte)((p >> 16) & 0xFF), (byte)((p >> 8) & 0xFF), (byte)(p & 0xFF), 1f);
                    if (Theme.Contrast(c, theme.Paper) >= 7.0) ink++;               // as unlike the paper as ink is
                    else if (Theme.Contrast(c, theme.Ink) >= 7.0) paper++;          // as unlike ink as paper is
                }
            Assert.True(ink > 300, "there is writing in ink");
            Assert.True(paper > 20000, "on plain paper");
        }
    }
}
