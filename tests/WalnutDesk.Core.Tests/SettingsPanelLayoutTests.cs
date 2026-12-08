using WalnutDesk.Components.Ui;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.Windows;
using WalnutDesk.Rendering.Text;
using WalnutDesk.Settings;
using WalnutDesk.TestSupport;
using WalnutDesk.Components.Panels;

namespace WalnutDesk.Core.Tests;

/// <summary>
/// Does the Settings notebook hold together on the screens and with the writing sizes real people have: nothing laid over anything else, nothing outside the panel,
/// every button big enough to hit and wide enough for its name, every control reachable (and, once reached, whole and on the page), and the one-at-a-time layout of a
/// small screen working with the keyboard and the pointer. Like every panel test this reads the panel only as a screen reader would (names, roles, rectangles).
/// </summary>
public class SettingsPanelLayoutTests
{
    private static readonly string[] Pages = SettingsRig.Pages;

    /// <summary>What is not on a page: the list of categories, what goes with it, the way back and the way out.</summary>
    private static readonly HashSet<string> Frame = new() { "Categories", "Reset all settings…", "Back to the categories", "Close Settings" };

    private readonly record struct Shape(int W, int H, float Scale, double Text, bool Contrast)
    {
        public override string ToString() => $"{W}x{H} at {Scale}, text {Text}{(Contrast ? ", high contrast" : string.Empty)}";
    }

    private static readonly Shape[] Shapes =
    {
        new(940, 660, 1f, 1.0, false),          // the size it opens at
        new(940, 660, 1f, 1.6, false),
        new(940, 660, 1f, 2.0, true),
        new(760, 560, 1f, 1.0, false),
        new(700, 520, 1f, 1.3, false),
        new(560, 420, 1f, 1.0, true),           // too small for both: the list and the page take turns
        new(420, 360, 1f, 1.0, false),
        new(1200, 800, 1.5f, 1.0, false),
        new(1400, 1000, 2f, 1.6, true),
        new(1184, 624, 2f, 1.0, false),         // a small laptop screen at 200 percent
        new(1184, 624, 2f, 1.6, true),
        new(640, 480, 1f, 2.0, false),          // the smallest realistic panel with the largest writing
        new(900, 560, 1f, 1.0, false),          // wide and short
    };

    private static readonly Shape Wide = new(940, 660, 1f, 1.0, false);
    private static readonly Shape Small = new(560, 420, 1f, 1.0, false);

    private static (PanelHarness H, SettingsPanel P) StartAt(Shape s) =>
        SettingsRig.Start(x => x.Settings.Update(c => c with { Accessibility = c.Accessibility with { TextScale = s.Text, HighContrast = s.Contrast } }), s.W, s.H, s.Scale);

    /// <summary>Opens a page the way a person does: the list has the keyboard, the page is chosen and (where list and page take turns) Enter opens it.</summary>
    private static void OpenPage(PanelHarness h, string page)
    {
        SettingsRig.GoTo(h, page);
        if (!h.Has(page + " settings", "group")) h.Key(Keys.Enter);
        Check(h.Has(page + " settings", "group"), () => $"The page \"{page}\" did not open. What is there: " + string.Join("; ", h.Nodes.Select(n => $"{n.Name} [{n.Role}]")));
    }

    /// <summary>An assertion whose message is only made when it fails (these tests make thousands of them).</summary>
    private static void Check(bool ok, Func<string> message)
    {
        if (!ok) Assert.True(false, message());
    }

    private static bool Overlap(RectF a, RectF b) => a.X < b.Right - 0.5f && b.X < a.Right - 0.5f && a.Y < b.Bottom - 0.5f && b.Y < a.Bottom - 0.5f;

    private static bool Inside(RectF r, int w, int h) => r.X >= -0.5f && r.Y >= -0.5f && r.Right <= w + 0.5f && r.Bottom <= h + 0.5f;

    /// <summary>Whether the notebook has put the list and the page in turns (at the start the list is shown and no page is).</summary>
    private static bool TakesTurns(PanelHarness h) => h.Has("Categories", "list") && !h.Has("Appearance settings", "group");

    // ------------------------------------------------------------------------------------------------------------------------------- nothing overlaps, nothing falls out

    [Fact]
    public void Nothing_overlaps_leaves_the_panel_or_is_too_small_to_hit_on_any_page_at_any_size()
    {
        foreach (var s in Shapes)
        {
            foreach (var page in Pages)
            {
                var label = $"{page} at {s}";
                var (h, _) = StartAt(s);
                using (h)
                {
                    OpenPage(h, page);
                    var nodes = h.OnScreenNodes.ToList();
                    foreach (var n in nodes)
                        Check(Inside(n.VisibleBounds, s.W, s.H), () => $"\"{n.Name}\" [{n.Role}] leaves the panel on {label}: {n.VisibleBounds}");
                    foreach (var n in nodes.Where(n => n.Role == "button"))
                        Check(n.Bounds.Width >= 24 * s.Scale - 1 && n.Bounds.Height >= 24 * s.Scale - 1, () => $"\"{n.Name}\" is too small to hit on {label}: {n.Bounds}");
                    var seen = nodes.Where(n => n.Role != "group").ToList();
                    for (var a = 0; a < seen.Count; a++)
                        for (var b = a + 1; b < seen.Count; b++)
                            Check(!Overlap(seen[a].VisibleBounds, seen[b].VisibleBounds),
                                () => $"\"{seen[a].Name}\" [{seen[a].Role}] and \"{seen[b].Name}\" [{seen[b].Role}] overlap on {label}: {seen[a].VisibleBounds} / {seen[b].VisibleBounds}");
                    Check(h.Has("Close Settings", "button"), () => "there is always a way out on " + label);
                    Check(h.Has(page + " settings", "group"), () => "the page is shown on " + label);
                }
            }
        }
    }

    [Fact]
    public void Every_button_is_wide_enough_for_its_name()
    {
        foreach (var s in Shapes)
        {
            foreach (var page in Pages)
            {
                var label = $"{page} at {s}";
                var (h, _) = StartAt(s);
                using (h)
                {
                    OpenPage(h, page);
                    var theme = h.Themes.Current;
                    foreach (var n in h.Nodes.Where(n => n.Role == "button" && !Frame.Contains(n.Name) || n.Name == "Reset all settings…"))
                    {
                        // the buttons of the pages are drawn at 14 dp, the reset button at 13; each has 10 dp of air on both sides (more where it has a picture)
                        var dp = n.Name == "Reset all settings…" ? 13f : 14f;
                        var needed = TextRenderer.Measure(theme.Sans, dp * s.Scale * (float)s.Text, n.Name) + 20f * s.Scale;
                        Check(n.Bounds.Width >= needed - 0.5f, () => $"\"{n.Name}\" is {n.Bounds.Width:0.#} wide but its name needs {needed:0.#} on {label}");
                    }
                }
            }
        }
    }

    [Fact]
    public void The_names_of_the_categories_are_never_cut_off_whatever_the_writing_size_and_width()
    {
        var shapes = Shapes.ToList();
        foreach (var width in new[] { 560, 700, 820, 940, 1100, 1400 })
            foreach (var text in new[] { 1.0, 1.2, 1.4, 1.6, 1.8, 2.0 })
                shapes.Add(new Shape(width, 720, 1f, text, false));
        foreach (var s in shapes)
        {
            var (h, _) = StartAt(s);
            using (h)
            {
                var list = h.Need("Categories", "list");
                var theme = h.Themes.Current;
                // a name has 14 dp before it and 24 dp after it (and 26 dp more where a chevron says that the row opens a page)
                var room = list.Bounds.Width - (14f + 24f + (TakesTurns(h) ? 26f : 0f)) * s.Scale;
                foreach (var page in Pages)
                {
                    var w = TextRenderer.Measure(theme.SansBold, 14f * s.Scale * (float)s.Text, page);
                    Check(w <= room + 0.5f, () => $"\"{page}\" is {w:0.#} wide but the list has {room:0.#} for it at {s}");
                }
            }
        }
    }

    [Fact]
    public void The_page_keeps_a_useful_part_of_the_panel_whatever_the_writing_size()
    {
        foreach (var s in Shapes)
        {
            foreach (var page in new[] { "Notifications", "Window integration", "Applications", "About" })
            {
                var (h, _) = StartAt(s);
                using (h)
                {
                    OpenPage(h, page);
                    var group = h.Need(page + " settings", "group").Bounds;
                    Check(group.Height >= s.H * 0.3f, () => $"only {group.Height:0} of {s.H} pixels are left for the page \"{page}\" at {s}");
                }
            }
        }
    }

    [Fact]
    public void The_notebook_draws_at_every_size_without_trouble()
    {
        foreach (var s in Shapes)
        {
            foreach (var page in Pages)
            {
                var (h, _) = StartAt(s);
                using (h)
                {
                    OpenPage(h, page);
                    var picture = h.Render();
                    Assert.Equal(s.W, picture.Width);
                    Assert.Equal(s.H, picture.Height);
                }
            }
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- reaching everything

    private static readonly Shape[] Walks =
    {
        new(940, 660, 1f, 1.0, false),
        new(700, 520, 1f, 1.3, false),
        new(560, 420, 1f, 1.0, true),
        new(1184, 624, 2f, 1.6, true),
        new(640, 480, 1f, 2.0, false),
    };

    [Fact]
    public void Every_control_on_every_page_is_reached_with_Tab_and_scrolled_whole_into_view_with_room_for_its_ring()
    {
        foreach (var s in Walks)
        {
            foreach (var page in Pages)
            {
                var label = $"{page} at {s}";
                var (h, _) = StartAt(s);
                using (h)
                {
                    OpenPage(h, page);
                    if (h.Focused?.Name == "Categories") h.Key(Keys.Right);                 // side by side: from the list into the page
                    var group = h.Need(page + " settings", "group").Bounds;
                    var wanted = h.Nodes.Where(n => n.Enabled && n.Role is not ("text" or "group") && !Frame.Contains(n.Name)).Select(n => (n.Name, n.Role)).ToList();
                    var reached = new List<(string Name, string Role)>();
                    for (var i = 0; i < 300; i++)
                    {
                        var f = h.Focused;
                        if (f is null) break;
                        if (reached.Contains((f.Name, f.Role))) break;                       // came all the way round
                        reached.Add((f.Name, f.Role));
                        if (!Frame.Contains(f.Name))
                        {
                            Check(f.OnScreen, () => $"\"{f.Name}\" has the keyboard but is scrolled out of sight on {label}");
                            var tall = Math.Min(f.Bounds.Height, group.Height);
                            Check(f.VisibleBounds.Height >= tall - 1f && f.VisibleBounds.Width >= f.Bounds.Width - 1f, () => $"\"{f.Name}\" has the keyboard but only part of it is in view on {label}: {f.VisibleBounds} of {f.Bounds}");
                            Check(f.Bounds.X - 2f * s.Scale >= group.X - 0.5f && f.Bounds.Right + 2f * s.Scale <= group.Right + 0.5f, () => $"the ring round \"{f.Name}\" would be cut off at the side of the page on {label}: {f.Bounds} in {group}");
                        }
                        h.Key(Keys.Tab);
                    }
                    foreach (var w in wanted)
                        Check(reached.Contains(w), () => $"\"{w.Name}\" [{w.Role}] was never reached with Tab on {label}");
                }
            }
        }
    }

    [Fact]
    public void Every_control_has_a_name_and_a_role_and_no_two_on_one_page_share_both()
    {
        var roles = new HashSet<string>();
        foreach (var s in new[] { Wide, Small })
        {
            foreach (var page in Pages)
            {
                var label = $"{page} at {s}";
                var (h, _) = StartAt(s);
                using (h)
                {
                    OpenPage(h, page);
                    var controls = h.Nodes.Where(n => n.Role is not ("text" or "group")).ToList();
                    foreach (var n in controls)
                    {
                        roles.Add(n.Role);
                        Check(n.Name.Length > 0, () => $"a [{n.Role}] without a name on {label}: {n.Bounds}");
                        Check(n.Role.Length > 0, () => $"\"{n.Name}\" has no role on {label}");
                    }
                    var twins = controls.GroupBy(n => (n.Name, n.Role)).Where(g => g.Count() > 1).Select(g => $"\"{g.Key.Name}\" [{g.Key.Role}]").ToList();
                    Check(twins.Count == 0, () => "two controls with the same name and role on " + label + ": " + string.Join(", ", twins));
                    Assert.Contains(page, h.Texts.ToList());                                // the page says what it is
                }
            }
        }
        var known = new[] { "button", "switch", "slider", "radio group", "spin button", "text field", "list" };
        foreach (var r in roles) Assert.Contains(r, known);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the small screen: list and page take turns

    [Fact]
    public void On_a_small_screen_the_list_and_the_page_take_turns_with_the_keyboard()
    {
        var (h, _) = StartAt(Small);
        using (h)
        {
            Assert.True(h.Has("Categories", "list"), "a small notebook opens on the list");
            Assert.True(h.Has("Reset all settings…", "button"));
            Assert.False(h.Has("Appearance settings", "group"), "no page is shown until one is chosen");
            Assert.False(h.Has("Back to the categories", "button"));

            SettingsRig.GoTo(h, "Drawer");
            Assert.False(h.Has("Drawer settings", "group"), "moving about the list only picks a category out");
            h.Key(Keys.Enter);
            Assert.True(h.Has("Drawer settings", "group"));
            Assert.True(h.Has("Back to the categories", "button"));
            Assert.False(h.Has("Categories", "list"), "the list is out of the way while a page is open");
            Assert.False(h.Has("Reset all settings…", "button"), "the reset button belongs with the list");
            Assert.True(h.Has("Close Settings", "button"));
            Assert.True(h.Announcements.Any(a => a.StartsWith("Drawer.", StringComparison.Ordinal)), "the page is announced");
            Assert.NotNull(h.Focused);
            Assert.False(Frame.Contains(h.Focused!.Name), "the keyboard is in the page, not on the frame");

            h.Key(Keys.Escape);
            Assert.True(h.Has("Categories", "list"), "Escape goes back to the list");
            Assert.False(h.Has("Drawer settings", "group"));
            Assert.False(h.Has("Back to the categories", "button"));
            Assert.Equal("Drawer", h.Need("Categories", "list").Value);
            Assert.Equal("Categories", h.Focused?.Name);
            Assert.True(h.Announcements.Contains("Categories"), "going back is announced");
            Assert.Equal(0, h.CloseRequests);                                       // the first Escape only went back

            h.Key(Keys.Escape);
            Assert.Equal(1, h.CloseRequests);                                       // and on the list Escape closes the notebook
        }
    }

    [Fact]
    public void On_a_small_screen_a_click_on_a_category_opens_its_page_and_Back_returns_to_the_list()
    {
        var (h, _) = StartAt(Small);
        using (h)
        {
            var list = h.Need("Categories", "list").Bounds;
            var row = 35f;
            h.ClickAt(list.X + 60f, list.Y + row * 2.5f);                           // the third row
            Assert.True(h.Has("Audio settings", "group"), "the third category is Audio");
            Assert.True(h.Has("Back to the categories", "button"));
            h.Click("Back to the categories", "button");
            Assert.True(h.Has("Categories", "list"));
            Assert.False(h.Has("Audio settings", "group"));
            Assert.Equal("Audio", h.Need("Categories", "list").Value);

            h.Key(Keys.Right);                                                      // the right arrow opens the chosen page too
            Assert.True(h.Has("Audio settings", "group"));
            h.Key(Keys.Escape);
            Assert.True(h.Has("Categories", "list"));
        }
    }

    [Fact]
    public void Resizing_between_side_by_side_and_one_at_a_time_keeps_the_page_the_person_was_on()
    {
        var (h, _) = StartAt(Wide);
        using (h)
        {
            SettingsRig.GoTo(h, "Startup");
            Assert.True(h.Has("Startup settings", "group"));
            Assert.False(h.Has("Back to the categories", "button"));

            h.Resize(560, 420);                                                     // too small for both: the list alone (the page only followed the choice)
            Assert.True(h.Has("Categories", "list"));
            Assert.False(h.Has("Startup settings", "group"));
            h.Resize(940, 660);
            Assert.True(h.Has("Startup settings", "group"), "the page is back beside the list");
            Assert.Equal("Startup", h.Need("Categories", "list").Value);

            h.Resize(560, 420);
            h.Key(Keys.Enter);                                                      // the page opens on its own
            Assert.True(h.Has("Startup settings", "group"));
            Assert.True(h.Has("Back to the categories", "button"));
            h.Resize(940, 660);
            Assert.True(h.Has("Startup settings", "group"));
            Assert.True(h.Has("Categories", "list"));
            Assert.False(h.Has("Back to the categories", "button"), "beside the list there is nothing to go back to");
            h.Resize(560, 420);
            Assert.True(h.Has("Startup settings", "group"), "still on the page it was on");
            Assert.True(h.Has("Back to the categories", "button"));
        }
    }

    [Fact]
    public void A_category_picked_out_on_a_small_screen_is_shown_when_the_notebook_grows_wide()
    {
        var (h, _) = StartAt(Small);
        using (h)
        {
            SettingsRig.GoTo(h, "Behaviour");
            Assert.False(h.Has("Behaviour settings", "group"));
            h.Resize(940, 660);
            Assert.True(h.Has("Behaviour settings", "group"), "the page of the picked category appears");
            Assert.Equal("Behaviour", h.Need("Categories", "list").Value);
            Assert.True(h.Has("Animations", "switch"));
        }
    }

    [Fact]
    public void The_right_arrow_goes_from_the_list_into_the_page_in_both_layouts()
    {
        foreach (var s in new[] { Wide, Small })
        {
            var (h, _) = StartAt(s);
            using (h)
            {
                SettingsRig.GoTo(h, "Audio");
                h.Key(Keys.Right);
                Assert.True(h.Has("Audio settings", "group"), "the page is open at " + s);
                Assert.NotNull(h.Focused);
                Assert.False(Frame.Contains(h.Focused!.Name), "the keyboard is in the page at " + s);
            }
        }
    }

    [Fact]
    public void Growing_the_writing_while_a_page_is_open_keeps_the_page_and_the_place_in_it()
    {
        var (h, _) = StartAt(Wide);
        using (h)
        {
            SettingsRig.GoTo(h, "Window integration");
            h.Key(Keys.Right);
            Assert.True(h.TabTo("Paper shadow", "slider"));
            h.Settings.Update(c => c with { Accessibility = c.Accessibility with { TextScale = 2.0 } });
            h.Resize(940, 660);                                                     // the desk asks for the notebook's size again at the new writing size
            Assert.True(h.Has("Window integration settings", "group"), "still on the page");
            Assert.True(h.Has("Paper shadow", "slider"));
            var theme = h.Themes.Current;
            Assert.Equal(2.0, theme.TextScale);
            var list = h.Need("Categories", "list");
            Assert.Equal("Window integration", list.Value);
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- high contrast and absurd sizes

    [Fact]
    public void In_high_contrast_the_binding_between_the_list_and_the_page_is_a_plain_ink_line()
    {
        var (h, _) = StartAt(new Shape(940, 660, 1f, 1.0, true));
        using (h)
        {
            var theme = h.Themes.Current;
            Assert.True(theme.HighContrast);
            var list = h.Need("Categories", "list").Bounds;
            var picture = h.Render();
            Rgba At(int x, int y)
            {
                var p = picture[x, y];
                return new Rgba((byte)((p >> 16) & 0xFF), (byte)((p >> 8) & 0xFF), (byte)(p & 0xFF), 1f);
            }
            var middle = (int)Math.Round(list.Right + 23f);                          // half way across the gap of 46 dp
            foreach (var y in new[] { (int)list.Y + 60, (int)(list.Y + list.Height / 2f), (int)list.Bottom - 60 })
            {
                Assert.True(Theme.Contrast(At(middle, y), theme.Paper) >= 7.0, $"the line is plain ink at y={y}");
                Assert.True(Theme.Contrast(At(middle - 14, y), theme.Ink) >= 7.0, $"beside the line it is paper at y={y}");
                Assert.True(Theme.Contrast(At(middle + 14, y), theme.Ink) >= 7.0, $"on the other side too at y={y}");
            }
        }
    }

    [Fact]
    public void The_notebook_survives_absurd_sizes_and_scales()
    {
        var sizes = new[] { (1, 1), (40, 40), (120, 90), (300, 200), (560, 420), (940, 660), (2400, 1600) };
        foreach (var scale in new[] { 1f, 2f, 3f })
        {
            foreach (var text in new[] { 1.0, 2.0 })
            {
                var (h, _) = SettingsRig.Start(x => x.Settings.Update(c => c with { Accessibility = c.Accessibility with { TextScale = text } }), 940, 660, scale);
                using (h)
                {
                    foreach (var (w, hgt) in sizes)
                    {
                        h.Resize(w, hgt, scale);
                        _ = h.Nodes;
                        if (w >= 100 && hgt >= 80 && w * hgt <= 1_000_000) _ = h.Render();
                        h.Key(Keys.Tab);
                        h.Key(Keys.Down);
                        h.Key(Keys.Enter);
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
                    var h = new PanelHarness();
                    using (h)
                    {
                        h.Settings.Update(c => c with { Accessibility = c.Accessibility with { TextScale = text } });
                        var panel = new SettingsPanel(h.Services);
                        var size = panel.PreferredSize(scale, screen);
                        Assert.True(size.Width >= 1 && size.Height >= 1, "a size to draw");
                        Assert.True(size.Width <= screen.Width && size.Height <= screen.Height, $"{size.Width}x{size.Height} fits the {screen.Width}x{screen.Height} screen at {scale} with text {text}");
                        Assert.True(size.Width >= before.Width && size.Height >= before.Height, $"larger writing never gives a smaller notebook ({before.Width}x{before.Height} then {size.Width}x{size.Height}) at {scale} on {screen.Width}x{screen.Height}");
                        before = size;
                        panel.Dispose();
                    }
                }
            }
        }
    }
}
