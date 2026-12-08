using WalnutDesk.Components.Panels;
using WalnutDesk.Components.Ui;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Quality;
using WalnutDesk.Core.Windows;
using WalnutDesk.Settings;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Core.Tests;

/// <summary>What the Settings tests share: the panel opened over fakes, and the ways a person gets about it (the keyboard first, as a screen reader's user would).</summary>
internal static class SettingsRig
{
    public static readonly string[] Pages =
    {
        "Appearance", "Graphics", "Audio", "Behaviour", "Window integration", "Keyboard shortcuts", "Applications",
        "Drawer", "Notifications", "Calendar and notes", "Accessibility", "Startup", "Diagnostics", "About",
    };

    public static (PanelHarness H, SettingsPanel P) Start(Action<PanelHarness>? arrange = null, int width = 940, int height = 660, float scale = 1f)
    {
        var h = new PanelHarness();
        arrange?.Invoke(h);
        var p = new SettingsPanel(h.Services);
        h.Open(p, width, height, scale);
        return (h, p);
    }

    /// <summary>Chooses a page the way a person at the keyboard does: the list of categories has the keyboard, Home, then Down.</summary>
    public static void GoTo(PanelHarness h, string page)
    {
        Assert.True(h.TabTo("Categories", "list"), "The keyboard could not reach the list of categories.");
        h.Key(Keys.Home);
        for (var i = 0; i < Array.IndexOf(Pages, page); i++) h.Key(Keys.Down);
        Assert.Equal(page, h.Need("Categories", "list").Value);
    }

    /// <summary>The control, scrolled into view if it was out of it (the way a person reaches it: Tab until it has the keyboard).</summary>
    public static AccessibleNode Show(PanelHarness h, string name, string role)
    {
        var n = h.Need(name, role);
        if (n.OnScreen) return n;
        h.Reveal(name, role);
        return h.Need(name, role);
    }

    public static void Press(PanelHarness h, string name, string role) => h.ClickNode(Show(h, name, role));

    /// <summary>Picks the option at a position in a group of choices with the keyboard.</summary>
    public static void Choose(PanelHarness h, string group, int index)
    {
        Assert.True(h.TabTo(group, "radio group"), $"The keyboard could not reach \"{group}\".");
        h.Key(Keys.Home);
        for (var i = 0; i < index; i++) h.Key(Keys.Right);
    }
}

public class SettingsPanelTests
{
    private static readonly string[] Pages = SettingsRig.Pages;

    private sealed record ToggleCase(string Page, string Name, Func<DeskSettings, bool> Get);

    private static readonly ToggleCase[] Toggles =
    {
        new("Appearance", "Stain rings", s => s.Room.StainRings),
        new("Graphics", "Keep the room picture", s => s.Performance.CacheRoom),
        new("Graphics", "Show the frame rate", s => s.Performance.ShowFrameRate),
        new("Audio", "Sounds", s => s.Audio.Enabled),
        new("Behaviour", "Animations", s => s.Motion.Enabled),
        new("Behaviour", "Follow the Windows animation setting", s => s.Motion.FollowWindowsSetting),
        new("Behaviour", "Show processor and memory use", s => s.Panel.ShowLoad),
        new("Window integration", "Paper round windows", s => s.Paper.FramesEnabled),
        new("Window integration", "Paper on maximised windows", s => s.Paper.FrameMaximizedWindows),
        new("Window integration", "Lifting corner", s => s.Paper.ShowDogEar),
        new("Window integration", "Folded windows on the desk", s => s.Paper.ShowFoldedCards),
        new("Keyboard shortcuts", "Use shortcuts", s => s.Hotkeys.Enabled),
        new("Applications", "ALL APPS book", s => s.Bookshelf.ShowAllAppsBook),
        new("Applications", "Put the shelf away when a program starts", s => s.Bookshelf.CloseWhenLaunching),
        new("Applications", "Notice new programs by themselves", s => s.Bookshelf.WatchStartMenu),
        new("Drawer", "Open at the edge of the screen", s => s.Drawer.OpenOnScreenEdge),
        new("Drawer", "Put the drawer away when a program starts", s => s.Drawer.CloseWhenLaunching),
        new("Notifications", "Post box", s => s.Post.Enabled),
        new("Notifications", "Slip of paper on the desk", s => s.Post.ShowToast),
        new("Calendar and notes", "Seconds on the clock", s => s.Time.ShowSeconds),
        new("Accessibility", "High contrast", s => s.Accessibility.HighContrast),
        new("Accessibility", "Reduce motion", s => s.Accessibility.ReduceMotion),
        new("Accessibility", "Keyboard focus ring", s => s.Accessibility.KeyboardFocusRings),
        new("Startup", "Icon in the notification area", s => s.Startup.ShowTrayIcon),
        new("Startup", "Start with the desk put away", s => s.Startup.StartHidden),
        new("Startup", "Unfold windows when the desk quits", s => s.Startup.RestoreFoldedWindowsOnExit),
    };

    private sealed record SliderCase(string Page, string Name, double Min, double Max, string MinText, string MaxText, Func<DeskSettings, double> Get);

    private static readonly SliderCase[] Sliders =
    {
        new("Appearance", "Wood tone", 0, 1, "0%", "100%", s => s.Room.WoodTone),
        new("Appearance", "Planks", 3, 14, "3 planks", "14 planks", s => s.Room.PlankCount),
        new("Appearance", "Grain", 0, 2, "0.0", "2.0", s => s.Room.Grain),
        new("Appearance", "Lamp brightness", 0.3, 1.5, "30%", "150%", s => s.Lighting.LampIntensity),
        new("Appearance", "Lamp warmth", 0, 1, "0%", "100%", s => s.Lighting.LampWarmth),
        new("Appearance", "Ambient light", 0, 1, "0%", "100%", s => s.Lighting.Ambient),
        new("Appearance", "Shadow softness", 0, 1, "0%", "100%", s => s.Lighting.ShadowSoftness),
        new("Audio", "Volume", 0, 1, "0%", "100%", s => s.Audio.Volume),
        new("Behaviour", "Animation speed", 0.25, 3, "0.25×", "3×", s => s.Motion.Speed),
        new("Window integration", "Corner delay", 0, 2000, "0 ms", "2000 ms", s => s.Paper.DogEarHoverMs),
        new("Window integration", "Paper shadow", 0, 1.5, "0%", "150%", s => s.Paper.ShadowStrength),
        new("Window integration", "Paper warmth", 0, 1, "0%", "100%", s => s.Paper.PaperWarmth),
        new("Drawer", "Icon size", 32, 128, "32 px", "128 px", s => s.Drawer.IconSize),
        new("Notifications", "Letters kept", 10, 1000, "10 letters", "1000 letters", s => s.Post.MaxLetters),
        new("Calendar and notes", "Memo saves after", 1, 60, "1 second", "60 seconds", s => s.Time.MemoAutosaveSeconds),
        new("Calendar and notes", "Memo text size", 10, 48, "10", "48", s => s.Time.MemoFontSize),
        new("Accessibility", "Text size", 1, 2, "100%", "200%", s => s.Accessibility.TextScale),
    };

    private sealed record ChoiceCase(string Page, string Group, string[] Labels, Func<DeskSettings, object> Get, object[] Values);

    private static readonly ChoiceCase[] Choices =
    {
        new("Appearance", "Lamp stands at the", new[] { "Lower right", "Lower left" }, s => s.Lighting.LampSide, new object[] { LampSide.LowerRight, LampSide.LowerLeft }),
        new("Graphics", "Quality", new[] { "Auto", "Ultra", "High", "Medium", "Low", "Compatibility" }, s => s.Performance.Quality,
            new object[] { QualityMode.Auto, QualityMode.Ultra, QualityMode.High, QualityMode.Medium, QualityMode.Low, QualityMode.Compatibility }),
        new("Behaviour", "Check the computer", new[] { "Fast", "Normal", "Slow" }, s => s.Panel.Polling, new object[] { PanelPolling.Fast, PanelPolling.Normal, PanelPolling.Slow }),
        new("Calendar and notes", "Clock", new[] { "Automatic", "24-hour", "12-hour" }, s => s.Time.Clock,
            new object[] { ClockFormat.Auto, ClockFormat.TwentyFourHour, ClockFormat.TwelveHour }),
        new("Calendar and notes", "Weeks start on", new[] { "Monday", "Sunday" }, s => s.Time.WeekStartsOn, new object[] { WeekStart.Monday, WeekStart.Sunday }),
        new("Diagnostics", "Log detail", new[] { "Everything", "Normal", "Warnings", "Errors" }, s => s.Performance.LogLevel,
            new object[] { LogLevel.Debug, LogLevel.Info, LogLevel.Warn, LogLevel.Error }),
    };

    // ------------------------------------------------------------------------------------------------------------------------------- opening and moving about

    [Fact]
    public void It_opens_on_Appearance_with_the_list_of_categories_ready_for_the_keyboard()
    {
        var (h, _) = SettingsRig.Start();
        using (h)
        {
            var list = h.Need("Categories", "list");
            Assert.Equal("Appearance", list.Value);
            Assert.True(list.Focused);
            Assert.True(h.Has("Wood tone", "slider"));
            Assert.True(h.Texts.Contains("Appearance"));
            Assert.True(h.Announcements.Any(a => a.StartsWith("Appearance.", StringComparison.Ordinal)), "Opening should say which page is showing.");
            Assert.True(h.Has("Close Settings", "button"));
            Assert.True(h.Has("Reset all settings…", "button"));
        }
    }

    [Fact]
    public void The_pages_are_the_fourteen_the_brief_names_in_that_order_and_Down_stops_at_the_last()
    {
        var (h, _) = SettingsRig.Start();
        using (h)
        {
            var seen = new List<string> { h.Need("Categories", "list").Value };
            for (var i = 0; i < 20; i++)
            {
                h.Key(Keys.Down);
                var now = h.Need("Categories", "list").Value;
                if (now == seen[^1]) break;
                seen.Add(now);
            }
            Assert.Equal(Pages.ToList(), seen);
            Assert.Equal(14, seen.Count);
        }
    }

    [Fact]
    public void Each_page_is_named_and_says_what_it_is_for_and_the_announcement_follows_the_page()
    {
        var (h, _) = SettingsRig.Start();
        using (h)
        {
            foreach (var page in Pages)
            {
                SettingsRig.GoTo(h, page);
                Assert.True(h.Texts.Contains(page), $"{page}: its title is not on the page.");
                Assert.True(h.Has(page + " settings", "group"), $"{page}: the page is not exposed as a group named after it.");
                Assert.True(h.Announcements.Any(a => a.StartsWith(page + ".", StringComparison.Ordinal)), $"{page}: choosing it was not announced.");
                Assert.True(h.Texts.Count(t => t.Length > 30) >= 1, $"{page}: no sentence says what the page is for.");
            }
        }
    }

    [Fact]
    public void Right_moves_from_the_categories_to_the_page_and_Tab_comes_back_round()
    {
        var (h, _) = SettingsRig.Start();
        using (h)
        {
            Assert.True(h.Need("Categories", "list").Focused);
            h.Key(Keys.Right);
            Assert.Equal("Wood tone", h.Focused?.Name);
            Assert.True(h.TabTo("Categories", "list"));
        }
    }

    [Fact]
    public void Enter_on_a_category_hands_the_keyboard_to_the_first_control_of_its_page()
    {
        var (h, _) = SettingsRig.Start();
        using (h)
        {
            SettingsRig.GoTo(h, "Graphics");
            h.Key(Keys.Enter);
            Assert.Equal("Quality", h.Focused?.Name);
        }
    }

    [Fact]
    public void Clicking_a_category_shows_its_page()
    {
        var (h, _) = SettingsRig.Start();
        using (h)
        {
            var list = h.Need("Categories", "list").Bounds;
            var row = 35f;                                          // the height of a row at this size
            h.ClickAt(list.X + 40, list.Y + row * 2.5f);
            Assert.Equal("Audio", h.Need("Categories", "list").Value);
            Assert.True(h.Has("Sounds", "switch"));
        }
    }

    [Fact]
    public void The_close_button_and_Escape_ask_to_close_the_panel()
    {
        var (h, _) = SettingsRig.Start();
        using (h)
        {
            h.Click("Close Settings", "button");
            Assert.Equal(1, h.CloseRequests);
            h.Key(Keys.Escape);
            Assert.Equal(2, h.CloseRequests);
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- switches

    [Fact]
    public void Every_switch_shows_its_setting_changes_it_and_changes_it_back_and_says_so()
    {
        foreach (var t in Toggles)
        {
            var (h, _) = SettingsRig.Start();
            using (h)
            {
                SettingsRig.GoTo(h, t.Page);
                var before = t.Get(h.Settings.Current);
                var node = SettingsRig.Show(h, t.Name, "switch");
                Assert.True(node.Value == (before ? "on" : "off"), $"{t.Name}: the switch says \"{node.Value}\" but the setting is {before}.");

                h.ClickNode(node);
                Assert.True(t.Get(h.Settings.Current) == !before, $"{t.Name}: clicking did not change the setting.");
                Assert.True(h.Need(t.Name, "switch").Value == (!before ? "on" : "off"), $"{t.Name}: the switch did not follow the setting.");
                Assert.True(h.Announcements.Last() == $"{t.Name}: {(!before ? "on" : "off")}.", $"{t.Name}: said \"{h.Announcements.Last()}\".");

                SettingsRig.Press(h, t.Name, "switch");
                Assert.True(t.Get(h.Settings.Current) == before, $"{t.Name}: clicking again did not put the setting back.");
            }
        }
    }

    [Fact]
    public void Space_changes_a_switch_from_the_keyboard()
    {
        var (h, _) = SettingsRig.Start();
        using (h)
        {
            SettingsRig.GoTo(h, "Drawer");
            Assert.True(h.TabTo("Open at the edge of the screen", "switch"));
            Assert.False(h.Settings.Current.Drawer.OpenOnScreenEdge);
            h.Key(Keys.Space);
            Assert.True(h.Settings.Current.Drawer.OpenOnScreenEdge);
            Assert.Equal("on", h.Need("Open at the edge of the screen", "switch").Value);
        }
    }

    [Fact]
    public void Controls_that_depend_on_a_switch_are_dimmed_while_it_is_off()
    {
        var (h, _) = SettingsRig.Start();
        using (h)
        {
            // sounds start off, so the volume and the bell cannot be used yet
            SettingsRig.GoTo(h, "Audio");
            Assert.False(h.Need("Volume", "slider").Enabled);
            Assert.False(h.Need("Ring the bell", "button").Enabled);
            h.Click("Sounds", "switch");
            Assert.True(h.Need("Volume", "slider").Enabled);
            Assert.True(h.Need("Ring the bell", "button").Enabled);

            SettingsRig.GoTo(h, "Behaviour");
            Assert.True(h.Need("Animation speed", "slider").Enabled);
            h.Click("Animations", "switch");
            Assert.False(h.Need("Animation speed", "slider").Enabled);

            SettingsRig.GoTo(h, "Notifications");
            h.Click("Post box", "switch");
            Assert.False(h.Need("Letters kept", "slider").Enabled);
            Assert.False(h.Need("Slip of paper on the desk", "switch").Enabled);

            SettingsRig.GoTo(h, "Keyboard shortcuts");
            h.Click("Use shortcuts", "switch");
            foreach (var chord in new[] { "Drawer", "Bookshelf", "Post box", "Control Panel", "Memo pad" })
                Assert.False(h.Need(chord + " shortcut", "text field").Enabled, chord);
            Assert.False(h.Need("Standard shortcuts", "button").Enabled);          // (below the fold, and out of the keyboard's reach while shortcuts are off)
        }
    }

    [Fact]
    public void The_paper_options_follow_whether_paper_is_drawn_at_all_and_whether_the_corner_lifts()
    {
        var (h, _) = SettingsRig.Start();
        using (h)
        {
            SettingsRig.GoTo(h, "Window integration");
            Assert.True(h.Need("Paper on maximised windows", "switch").Enabled);
            Assert.True(h.Need("Lifting corner", "switch").Enabled);
            Assert.True(h.Need("Corner delay", "slider").Enabled);

            h.Click("Lifting corner", "switch");
            Assert.False(h.Need("Corner delay", "slider").Enabled);
            Assert.True(h.Need("Paper on maximised windows", "switch").Enabled);

            h.Click("Lifting corner", "switch");
            h.Click("Paper round windows", "switch");
            Assert.False(h.Need("Paper on maximised windows", "switch").Enabled);
            Assert.False(h.Need("Lifting corner", "switch").Enabled);
            Assert.False(h.Need("Corner delay", "slider").Enabled);
            // shading and warmth still matter to the folded sheets on the desk, so they stay available
            Assert.True(h.Need("Paper shadow", "slider").Enabled);
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- sliders

    [Fact]
    public void Every_slider_reaches_both_ends_with_the_keyboard_and_writes_the_setting_each_time()
    {
        foreach (var c in Sliders)
        {
            var (h, _) = SettingsRig.Start(x => x.Settings.Update(s => s with { Audio = s.Audio with { Enabled = true } }));
            using (h)
            {
                SettingsRig.GoTo(h, c.Page);
                Assert.True(h.TabTo(c.Name, "slider"), $"{c.Name}: the keyboard never reached it.");

                h.Key(Keys.End);
                Assert.True(Math.Abs(c.Get(h.Settings.Current) - c.Max) < 1e-6, $"{c.Name}: End gave {c.Get(h.Settings.Current)}, not {c.Max}.");
                Assert.True(h.Need(c.Name, "slider").Value == c.MaxText, $"{c.Name}: at the top it says \"{h.Need(c.Name, "slider").Value}\", not \"{c.MaxText}\".");

                h.Key(Keys.Home);
                Assert.True(Math.Abs(c.Get(h.Settings.Current) - c.Min) < 1e-6, $"{c.Name}: Home gave {c.Get(h.Settings.Current)}, not {c.Min}.");
                Assert.True(h.Need(c.Name, "slider").Value == c.MinText, $"{c.Name}: at the bottom it says \"{h.Need(c.Name, "slider").Value}\", not \"{c.MinText}\".");

                h.Key(Keys.Right);
                Assert.True(c.Get(h.Settings.Current) > c.Min, $"{c.Name}: Right did not raise it.");
                Assert.True(h.Announcements.Last().StartsWith(c.Name + ": ", StringComparison.Ordinal), $"{c.Name}: said \"{h.Announcements.Last()}\".");
            }
        }
    }

    [Fact]
    public void Dragging_a_slider_moves_the_number_but_the_setting_is_written_only_when_it_is_let_go()
    {
        var (h, _) = SettingsRig.Start();
        using (h)
        {
            var writes = 0;
            h.Settings.Changed += (_, _) => writes++;
            var b = h.Need("Wood tone", "slider").Bounds;
            var y = b.Y + b.Height / 2f;
            var start = h.Settings.Current.Room.WoodTone;

            h.Pointer(PointerKind.Move, b.X + 12, y, PointerButton.None);
            h.Pointer(PointerKind.Down, b.X + 12, y);
            h.Pointer(PointerKind.Move, b.X + b.Width / 2f, y, PointerButton.None);
            Assert.Equal(0, writes);
            Assert.Equal(start, h.Settings.Current.Room.WoodTone);
            Assert.True(h.Need("Wood tone", "slider").Value is "50%" or "49%" or "51%", "The number beside the slider should follow the thumb: " + h.Need("Wood tone", "slider").Value);

            h.Pointer(PointerKind.Up, b.X + b.Width / 2f, y);
            Assert.Equal(1, writes);
            Assert.Equal(0.5, h.Settings.Current.Room.WoodTone, 0.05);
        }
    }

    [Fact]
    public void A_slider_never_writes_a_value_outside_what_the_setting_allows()
    {
        var (h, _) = SettingsRig.Start();
        using (h)
        {
            SettingsRig.GoTo(h, "Window integration");
            var b = SettingsRig.Show(h, "Corner delay", "slider").Bounds;
            var y = b.Y + b.Height / 2f;
            h.Pointer(PointerKind.Down, b.X + 20, y);
            h.Pointer(PointerKind.Move, b.Right + 900, y, PointerButton.None);
            h.Pointer(PointerKind.Up, b.Right + 900, y);
            Assert.Equal(2000, h.Settings.Current.Paper.DogEarHoverMs);
            h.Pointer(PointerKind.Down, b.X + 20, y);
            h.Pointer(PointerKind.Move, b.X - 900, y, PointerButton.None);
            h.Pointer(PointerKind.Up, b.X - 900, y);
            Assert.Equal(0, h.Settings.Current.Paper.DogEarHoverMs);
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- choices

    [Fact]
    public void Every_choice_shows_its_setting_and_each_option_writes_the_right_value()
    {
        foreach (var c in Choices)
        {
            var (h, _) = SettingsRig.Start();
            using (h)
            {
                SettingsRig.GoTo(h, c.Page);
                Assert.True(h.Need(c.Group, "radio group").Value == c.Labels[Array.FindIndex(c.Values, v => Equals(v, c.Get(h.Settings.Current)))],
                    $"{c.Group}: the group does not show the setting it starts with.");
                for (var i = 0; i < c.Labels.Length; i++)
                {
                    SettingsRig.Choose(h, c.Group, i);
                    Assert.True(Equals(c.Get(h.Settings.Current), c.Values[i]), $"{c.Group} / {c.Labels[i]}: wrote {c.Get(h.Settings.Current)}.");
                    Assert.True(h.Need(c.Group, "radio group").Value == c.Labels[i], $"{c.Group} / {c.Labels[i]}: shows {h.Need(c.Group, "radio group").Value}.");
                }
            }
        }
    }

    [Fact]
    public void What_the_chosen_quality_means_is_written_under_the_choices_and_follows_the_choice()
    {
        var (h, _) = SettingsRig.Start();
        using (h)
        {
            SettingsRig.GoTo(h, "Graphics");
            Assert.True(h.ShowsText("Auto is right for most computers."));
            Assert.True(h.ShowsText("It chooses a level from this computer's processors"));
            SettingsRig.Choose(h, "Quality", 5);
            Assert.True(h.ShowsText("Flat painting with no soft shadows"));
            Assert.False(h.ShowsText("It chooses a level from this computer's processors"));
            SettingsRig.Choose(h, "Quality", 4);
            Assert.True(h.ShowsText("A small, simple room"));
        }
    }

    [Fact]
    public void The_quality_note_is_honest_that_the_desk_is_drawn_by_the_processor_and_uses_no_graphics_card_or_ray_tracing_hardware()
    {
        var (h, _) = SettingsRig.Start();
        using (h)
        {
            SettingsRig.GoTo(h, "Graphics");
            Assert.True(h.ShowsText("drawn in software by your processor"));
            Assert.True(h.ShowsText("does not use the graphics card or any ray-tracing hardware"));
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the settings are the only truth

    [Fact]
    public void A_change_made_elsewhere_shows_at_once_on_the_page_that_is_open()
    {
        var (h, _) = SettingsRig.Start();
        using (h)
        {
            h.Settings.Update(s => s with { Room = s.Room with { WoodTone = 1.0, StainRings = false }, Lighting = s.Lighting with { LampSide = LampSide.LowerLeft } });
            Assert.Equal("100%", h.Need("Wood tone", "slider").Value);
            Assert.Equal("off", h.Need("Stain rings", "switch").Value);
            Assert.Equal("Lower left", h.Need("Lamp stands at the", "radio group").Value);

            SettingsRig.GoTo(h, "Graphics");
            h.Settings.Update(s => s with { Performance = s.Performance with { Quality = QualityMode.Low, ShowFrameRate = true } });
            Assert.Equal("Low", h.Need("Quality", "radio group").Value);
            Assert.Equal("on", h.Need("Show the frame rate", "switch").Value);
            Assert.True(h.ShowsText("A small, simple room"));
        }
    }

    [Fact]
    public void Opening_again_shows_what_was_set_in_the_meantime_and_starts_on_the_first_page()
    {
        var (h, p) = SettingsRig.Start();
        using (h)
        {
            SettingsRig.GoTo(h, "Drawer");
            p.Closed();
            h.Settings.Update(s => s with { Drawer = s.Drawer with { IconSize = 96, OpenOnScreenEdge = true } });
            p.Opening();
            Assert.Equal("Appearance", h.Need("Categories", "list").Value);
            SettingsRig.GoTo(h, "Drawer");
            Assert.Equal("96 px", h.Need("Icon size", "slider").Value);
            Assert.Equal("on", h.Need("Open at the edge of the screen", "switch").Value);
        }
    }

    [Fact]
    public void A_closed_panel_does_not_react_to_settings_and_leaves_no_subscription_behind()
    {
        var (h, p) = SettingsRig.Start();
        using (h)
        {
            var invalidations = h.Invalidations;
            p.Closed();
            h.Settings.Update(s => s with { Room = s.Room with { WoodTone = 0.1 } });
            Assert.Equal(invalidations, h.Invalidations);
            p.Dispose();
            h.Settings.Update(s => s with { Room = s.Room with { WoodTone = 0.9 } });
            Assert.Equal(invalidations, h.Invalidations);
        }
    }

    [Fact]
    public void What_was_changed_is_written_to_the_settings_file_and_read_back_by_another_store()
    {
        var (h, _) = SettingsRig.Start();
        using (h)
        {
            h.Click("Stain rings", "switch");
            SettingsRig.GoTo(h, "Drawer");
            SettingsRig.Show(h, "Icon size", "slider");
            Assert.True(h.TabTo("Icon size", "slider"));
            h.Key(Keys.End);
            h.Wait(1);                                              // the store writes a moment after the last change

            using var other = SettingsStore.ForFile(h.FilePath("settings.json"), h.Clock);
            other.Load();
            Assert.False(other.Current.Room.StainRings);
            Assert.Equal(128, other.Current.Drawer.IconSize);
            Assert.Equal(h.Settings.Current, other.Current);
        }
    }

    [Fact]
    public void Shuffling_the_wood_gives_a_different_seed_each_time_and_the_same_sequence_from_the_same_start()
    {
        var seeds = new List<int>();
        for (var run = 0; run < 2; run++)
        {
            var (h, _) = SettingsRig.Start();
            using (h)
            {
                var seen = new List<int> { h.Settings.Current.Room.Seed };
                for (var i = 0; i < 3; i++)
                {
                    h.Click("Shuffle the wood", "button");
                    seen.Add(h.Settings.Current.Room.Seed);
                }
                Assert.Equal(4, seen.Distinct().Count());
                Assert.Equal("The desk is drawn from a different piece of wood.", h.Announcements.Last());
                seeds.AddRange(seen);
            }
        }
        Assert.Equal(seeds.Take(4).ToList(), seeds.Skip(4).ToList());
    }

    [Fact]
    public void Ringing_the_bell_plays_it_only_when_sounds_are_on()
    {
        var (h, _) = SettingsRig.Start();
        using (h)
        {
            SettingsRig.GoTo(h, "Audio");
            Assert.False(h.Need("Ring the bell", "button").Enabled);
            h.Click("Sounds", "switch");
            h.Click("Ring the bell", "button");
            Assert.Equal(new[] { DeskSound.Bell }, h.Actions.Sounds.ToArray());
            Assert.Equal("Rang the bell.", h.Announcements.Last());
            Assert.True(h.ShowsText("does not change the volume of Windows"));
        }
    }

    [Fact]
    public void The_accessibility_switches_change_the_look_of_every_panel_at_once_through_the_theme()
    {
        var (h, _) = SettingsRig.Start();
        using (h)
        {
            SettingsRig.GoTo(h, "Accessibility");
            Assert.False(h.Themes.Current.HighContrast);
            h.Click("High contrast", "switch");
            Assert.True(h.Themes.Current.HighContrast);
            Assert.True(h.Themes.Current.FocusRings);

            h.Click("High contrast", "switch");
            Assert.False(h.Themes.Current.HighContrast);
            h.Click("Keyboard focus ring", "switch");
            Assert.False(h.Themes.Current.FocusRings);

            Assert.True(h.TabTo("Text size", "slider"));
            h.Key(Keys.End);
            Assert.Equal(2.0, h.Themes.Current.TextScale, 1e-9);
        }
    }
}
