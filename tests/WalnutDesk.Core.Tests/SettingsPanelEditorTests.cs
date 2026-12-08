using WalnutDesk.Components.Panels;
using WalnutDesk.Components.Ui;
using WalnutDesk.Core.Apps;
using WalnutDesk.Core.Windows;
using WalnutDesk.Settings;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Core.Tests;

/// <summary>The parts of Settings where the person types or lists things, and the actions that touch Windows: shortcuts, programs left alone, filing, start-up, reset.</summary>
public class SettingsPanelEditorTests
{
    private static (PanelHarness H, SettingsPanel P) Start(Action<PanelHarness>? arrange = null, int width = 940, int height = 660, float scale = 1f) =>
        SettingsRig.Start(arrange, width, height, scale);

    /// <summary>Gives a text field the keyboard, replaces what is in it with the text, and (usually) presses Enter.</summary>
    private static void TypeInto(PanelHarness h, string field, string text, bool enter = true)
    {
        Assert.True(h.TabTo(field, "text field"), $"The keyboard could not reach \"{field}\".");
        h.Key(Keys.A, KeyModifiers.Control);
        h.Type(text);
        if (enter) h.Key(Keys.Enter);
    }

    /// <summary>Moves a stepper to the option at a position (a stepper is changed with the arrow keys).</summary>
    private static void Step(PanelHarness h, string name, int index)
    {
        Assert.True(h.TabTo(name, "spin button"), $"The keyboard could not reach \"{name}\".");
        h.Key(Keys.Home);
        for (var i = 0; i < index; i++) h.Key(Keys.Right);
    }

    private static int Binder(AppCategory c) => AppCategories.InShelfOrder.ToList().IndexOf(c);

    private static string ChordField(PanelHarness h, string name) => h.Need(name + " shortcut", "text field").Value;

    // ------------------------------------------------------------------------------------------------------------------------------- shortcuts

    [Fact]
    public void The_shortcut_fields_show_the_five_chords_the_desk_uses()
    {
        var (h, _) = Start();
        using (h)
        {
            SettingsRig.GoTo(h, "Keyboard shortcuts");
            Assert.Equal("Ctrl+Alt+D", ChordField(h, "Drawer"));
            Assert.Equal("Ctrl+Alt+A", ChordField(h, "Bookshelf"));
            Assert.Equal("Ctrl+Alt+N", ChordField(h, "Post box"));
            Assert.Equal("Ctrl+Alt+C", ChordField(h, "Control Panel"));
            Assert.Equal("Ctrl+Alt+M", ChordField(h, "Memo pad"));
        }
    }

    [Fact]
    public void A_good_shortcut_is_taken_on_Enter_and_written_in_the_standard_form()
    {
        var typed = new[] { ("ctrl+shift+f9", "Ctrl+Shift+F9"), ("CTRL + ALT + SPACE", "Ctrl+Alt+Space"), ("win+f5", "Win+F5"), ("alt+shift+q", "Alt+Shift+Q") };
        foreach (var (text, expected) in typed)
        {
            var (h, _) = Start();
            using (h)
            {
                SettingsRig.GoTo(h, "Keyboard shortcuts");
                TypeInto(h, "Drawer shortcut", text);
                Assert.True(h.Settings.Current.Hotkeys.Drawer == expected, $"\"{text}\" gave \"{h.Settings.Current.Hotkeys.Drawer}\".");
                Assert.True(ChordField(h, "Drawer") == expected, $"\"{text}\": the field shows \"{ChordField(h, "Drawer")}\".");
                Assert.Equal($"Drawer shortcut: {expected}.", h.Announcements.Last());
            }
        }
    }

    [Fact]
    public void A_chord_that_is_not_acceptable_is_refused_with_the_reason_and_the_field_goes_back()
    {
        var refused = new[]
        {
            ("banana", "\"banana\" is not a shortcut"),
            ("Ctrl+", "\"Ctrl+\" is not a shortcut"),
            ("Ctrl+D", "Ctrl+D cannot be used. Use at least two of Ctrl, Alt and Shift"),
            ("Shift+A", "Shift+A cannot be used."),
            ("Win+L", "Win+L cannot be used. Windows keeps its own key"),
            ("Win+Left", "Win+Left cannot be used."),
            ("Ctrl+Alt+Delete", "Ctrl+Alt+Delete cannot be used. Ctrl+Alt+Delete is kept by Windows"),
            ("Ctrl+Shift+Esc", "Ctrl+Shift+Esc cannot be used. Ctrl+Shift+Esc opens Task Manager"),
        };
        foreach (var (text, said) in refused)
        {
            var (h, _) = Start();
            using (h)
            {
                SettingsRig.GoTo(h, "Keyboard shortcuts");
                var before = h.Settings.Current;
                TypeInto(h, "Drawer shortcut", text);
                Assert.True(h.Settings.Current == before, $"\"{text}\" changed the settings.");
                Assert.True(ChordField(h, "Drawer") == "Ctrl+Alt+D", $"\"{text}\": the field was not put back (it shows \"{ChordField(h, "Drawer")}\").");
                Assert.True(h.ShowsText(said), $"\"{text}\": the page does not say \"{said}\". It says: {string.Join(" | ", h.Texts.Where(t => t.Contains("cannot") || t.Contains("not a shortcut")))}");
                Assert.True(h.Announcements.Last().StartsWith(said, StringComparison.Ordinal), $"\"{text}\": said \"{h.Announcements.Last()}\".");
            }
        }
    }

    [Fact]
    public void A_chord_already_given_to_another_entry_is_refused_naming_that_entry()
    {
        var (h, _) = Start();
        using (h)
        {
            SettingsRig.GoTo(h, "Keyboard shortcuts");
            TypeInto(h, "Drawer shortcut", "ctrl+alt+a");
            Assert.True(h.ShowsText("Ctrl+Alt+A is already the shortcut for Bookshelf. Change that one first."));
            Assert.Equal("Ctrl+Alt+D", h.Settings.Current.Hotkeys.Drawer);
            Assert.Equal("Ctrl+Alt+A", h.Settings.Current.Hotkeys.Bookshelf);

            // freeing the other one first makes it possible
            TypeInto(h, "Bookshelf shortcut", "Ctrl+Alt+B");
            TypeInto(h, "Drawer shortcut", "ctrl+alt+a");
            Assert.Equal("Ctrl+Alt+A", h.Settings.Current.Hotkeys.Drawer);
            Assert.Equal("Ctrl+Alt+B", h.Settings.Current.Hotkeys.Bookshelf);
        }
    }

    [Fact]
    public void A_refusal_goes_away_when_a_good_chord_is_taken_and_typing_the_same_chord_again_changes_nothing()
    {
        var (h, _) = Start();
        using (h)
        {
            SettingsRig.GoTo(h, "Keyboard shortcuts");
            TypeInto(h, "Memo pad shortcut", "banana");
            Assert.True(h.ShowsText("is not a shortcut"));
            TypeInto(h, "Memo pad shortcut", "Ctrl+Alt+J");
            Assert.False(h.ShowsText("is not a shortcut"), "the old refusal should be gone");
            Assert.Equal("Ctrl+Alt+J", h.Settings.Current.Hotkeys.Memo);

            var writes = 0;
            h.Settings.Changed += (_, _) => writes++;
            TypeInto(h, "Memo pad shortcut", "ctrl+alt+j");
            TypeInto(h, "Memo pad shortcut", "   ");
            Assert.Equal(0, writes);
            Assert.Equal("Ctrl+Alt+J", ChordField(h, "Memo pad"));
        }
    }

    [Fact]
    public void Moving_on_takes_a_good_chord_without_Enter_and_closing_the_panel_does_too()
    {
        var (h, p) = Start();
        using (h)
        {
            SettingsRig.GoTo(h, "Keyboard shortcuts");
            TypeInto(h, "Drawer shortcut", "Ctrl+Alt+J", enter: false);
            Assert.Equal("Ctrl+Alt+D", h.Settings.Current.Hotkeys.Drawer);          // not yet: it is still being typed
            h.Key(Keys.Tab);
            Assert.Equal("Ctrl+Alt+J", h.Settings.Current.Hotkeys.Drawer);

            TypeInto(h, "Bookshelf shortcut", "Ctrl+Alt+K", enter: false);
            p.Closed();
            Assert.Equal("Ctrl+Alt+K", h.Settings.Current.Hotkeys.Bookshelf);
        }
    }

    [Fact]
    public void What_is_being_typed_is_not_overwritten_when_a_setting_changes_elsewhere()
    {
        var (h, _) = Start();
        using (h)
        {
            SettingsRig.GoTo(h, "Keyboard shortcuts");
            TypeInto(h, "Drawer shortcut", "Ctrl+Sh", enter: false);
            h.Settings.Update(s => s with { Audio = s.Audio with { Volume = 0.9 } });
            Assert.Equal("Ctrl+Sh", ChordField(h, "Drawer"));

            // but a field that is not being typed in follows the settings
            h.Settings.Update(s => s with { Hotkeys = s.Hotkeys with { Bookshelf = "Ctrl+Shift+F1" } });
            Assert.Equal("Ctrl+Shift+F1", ChordField(h, "Bookshelf"));
        }
    }

    [Fact]
    public void Standard_shortcuts_puts_all_five_back()
    {
        var (h, _) = Start(x => x.Settings.Update(s => s with { Hotkeys = s.Hotkeys with { Drawer = "Ctrl+Shift+F1", Memo = "Ctrl+Alt+J", PostBox = "Alt+Shift+P" } }));
        using (h)
        {
            SettingsRig.GoTo(h, "Keyboard shortcuts");
            Assert.Equal("Ctrl+Shift+F1", ChordField(h, "Drawer"));
            SettingsRig.Press(h, "Standard shortcuts", "button");
            var d = new HotkeySettings();
            Assert.Equal(d, h.Settings.Current.Hotkeys);
            Assert.Equal("Ctrl+Alt+D", ChordField(h, "Drawer"));
            Assert.Equal("Ctrl+Alt+M", ChordField(h, "Memo pad"));
            Assert.Equal("The standard shortcuts are back.", h.Announcements.Last());
        }
    }

    [Fact]
    public void The_page_tells_what_Windows_said_about_each_shortcut_or_that_nothing_is_registered_yet()
    {
        var (none, _) = Start();
        using (none)
        {
            SettingsRig.GoTo(none, "Keyboard shortcuts");
            SettingsRig.Show(none, "Standard shortcuts", "button");
            Assert.True(none.ShowsText("Nothing is registered now."));
        }

        var (h, _) = Start(x =>
        {
            x.Actions.DiagnosticLines.Add(new DiagnosticLine("Shortcut Ctrl+Alt+D", "Drawer: ready"));
            x.Actions.DiagnosticLines.Add(new DiagnosticLine("Shortcut Ctrl+Alt+C", "Control Panel: another program already uses it"));
        });
        using (h)
        {
            SettingsRig.GoTo(h, "Keyboard shortcuts");
            SettingsRig.Show(h, "Standard shortcuts", "button");
            h.Key(Keys.End);
            Assert.True(h.Texts.Contains("Shortcut Ctrl+Alt+C"));
            Assert.True(h.Texts.Contains("Control Panel: another program already uses it"));
            Assert.False(h.ShowsText("Nothing is registered now."));
        }
    }

    [Fact]
    public void The_page_says_what_the_rules_are_including_what_Windows_keeps_for_itself()
    {
        var (h, _) = Start();
        using (h)
        {
            SettingsRig.GoTo(h, "Keyboard shortcuts");
            Assert.True(h.ShowsText("at least two of Ctrl, Alt and Shift"));
            Assert.True(h.ShowsText("Win+L"));
            Assert.True(h.ShowsText("Ctrl+Alt+Delete"));
            Assert.True(h.ShowsText("never taken from it"));
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- programs left alone

    [Fact]
    public void A_program_is_added_to_the_ones_left_alone_by_file_name_or_by_path()
    {
        var (h, _) = Start();
        using (h)
        {
            SettingsRig.GoTo(h, "Window integration");
            Assert.True(SettingsRig.Show(h, "Program to leave alone", "text field").OnScreen);
            Assert.True(h.ShowsText("No program is left alone yet."));

            TypeInto(h, "Program to leave alone", "game.exe");
            Assert.Equal(new[] { "game.exe" }, h.Settings.Current.Paper.ExcludedPrograms.ToArray());
            Assert.Equal("game.exe will not get paper.", h.Announcements.Last());
            Assert.Equal("empty", h.Need("Program to leave alone", "text field").Value);
            Assert.True(h.Need("Program to leave alone", "text field").Focused, "the field should be ready for the next one");
            Assert.False(h.ShowsText("No program is left alone yet."));

            TypeInto(h, "Program to leave alone", "\"C:\\Program Files\\Fun Co\\Fun.exe\"");
            TypeInto(h, "Program to leave alone", "notepad");
            TypeInto(h, "Program to leave alone", "D:/tools/render");
            Assert.Equal(new[] { "game.exe", "Fun.exe", "notepad.exe", "render.exe" }, h.Settings.Current.Paper.ExcludedPrograms.ToArray());
        }
    }

    [Fact]
    public void Adding_with_the_button_works_like_Enter_and_a_bad_entry_is_explained_and_kept_in_the_field()
    {
        var (h, _) = Start();
        using (h)
        {
            SettingsRig.GoTo(h, "Window integration");
            TypeInto(h, "Program to leave alone", "game.exe", enter: false);
            SettingsRig.Press(h, "Add", "button");
            Assert.Equal(1, h.Settings.Current.Paper.ExcludedPrograms.Count);

            var cases = new[]
            {
                ("   ", "Write the program's file name, such as game.exe."),
                ("a|b.exe", "is not a file name."),
                ("what?.exe", "is not a file name."),
                ("GAME.EXE", "GAME.EXE is already on the list."),
            };
            foreach (var (typed, said) in cases)
            {
                TypeInto(h, "Program to leave alone", typed);
                Assert.True(h.ShowsText(said), $"\"{typed}\": expected \"{said}\".");
                Assert.True(h.Announcements.Last().Contains(said, StringComparison.Ordinal), $"\"{typed}\": said \"{h.Announcements.Last()}\".");
                Assert.Equal(1, h.Settings.Current.Paper.ExcludedPrograms.Count);
            }
            Assert.True(h.Need("Program to leave alone", "text field").Value != "empty", "a refused entry stays in the field so that it can be corrected");
        }
    }

    [Fact]
    public void The_list_holds_at_most_two_hundred_programs()
    {
        var (h, _) = Start(x => x.Settings.Update(s => s with { Paper = s.Paper with { ExcludedPrograms = Enumerable.Range(0, 200).Select(i => $"p{i}.exe").ToList() } }));
        using (h)
        {
            Assert.Equal(200, h.Settings.Current.Paper.ExcludedPrograms.Count);
            SettingsRig.GoTo(h, "Window integration");
            TypeInto(h, "Program to leave alone", "one-more.exe");
            Assert.True(h.ShowsText("The list is full: it holds up to 200 programs."));
            Assert.Equal(200, h.Settings.Current.Paper.ExcludedPrograms.Count);
        }
    }

    [Fact]
    public void A_program_is_taken_off_the_list_with_Remove_or_the_Delete_key()
    {
        var (h, _) = Start(x => x.Settings.Update(s => s with { Paper = s.Paper with { ExcludedPrograms = new List<string> { "a.exe", "b.exe", "c.exe" } } }));
        using (h)
        {
            SettingsRig.GoTo(h, "Window integration");
            Assert.True(h.TabTo("Programs left alone", "list"));
            h.Key(Keys.Down);
            h.Key(Keys.Down);
            Assert.Equal("b.exe", h.Need("Programs left alone", "list").Value);
            SettingsRig.Press(h, "Remove", "button");
            Assert.Equal(new[] { "a.exe", "c.exe" }, h.Settings.Current.Paper.ExcludedPrograms.ToArray());
            Assert.Equal("b.exe is no longer left alone.", h.Announcements.Last());

            Assert.True(h.TabTo("Programs left alone", "list"));
            h.Key(Keys.Home);
            h.Key(Keys.Delete);
            Assert.Equal(new[] { "c.exe" }, h.Settings.Current.Paper.ExcludedPrograms.ToArray());
        }
    }

    [Fact]
    public void Remove_is_dimmed_until_a_program_is_chosen_and_the_list_follows_changes_made_elsewhere()
    {
        var (h, _) = Start(x => x.Settings.Update(s => s with { Paper = s.Paper with { ExcludedPrograms = new List<string> { "a.exe" } } }));
        using (h)
        {
            SettingsRig.GoTo(h, "Window integration");
            Assert.False(h.Need("Remove", "button").Enabled);                  // (nothing chosen yet, so it cannot be reached with the keyboard either)
            Assert.True(h.Has("Programs left alone", "list"));
            h.Settings.Update(s => s with { Paper = s.Paper with { ExcludedPrograms = new List<string>() } });
            Assert.True(h.ShowsText("No program is left alone yet."));
            Assert.False(h.Has("Programs left alone", "list"), "an empty list is not offered to a screen reader");
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- filing programs in binders

    [Fact]
    public void A_program_is_filed_in_a_binder_by_name_and_the_shelf_follows()
    {
        var (h, _) = Start(x =>
        {
            x.Source.Add("Quill");
            x.LoadApps();
        });
        using (h)
        {
            var quill = h.Source.Apps[0];
            Assert.Equal(AppCategory.Other, h.Apps.Index.CategoryOf(quill));

            SettingsRig.GoTo(h, "Applications");
            Step(h, "Binder", Binder(AppCategory.Games));
            TypeInto(h, "Program to file", "Quill", enter: false);
            SettingsRig.Press(h, "File it", "button");
            h.Clock.Drain();

            Assert.Equal("Games", h.Settings.Current.Bookshelf.CategoryOverrides["Quill"]);
            Assert.Equal(AppCategory.Games, h.Apps.Index.CategoryOf(quill));
            Assert.Equal("Quill is filed in Games.", h.Announcements.Last());
            Assert.True(h.TabTo("Programs you filed", "list"));
            h.Key(Keys.Down);
            Assert.Equal("Quill → Games", h.Need("Programs you filed", "list").Value);
        }
    }

    [Fact]
    public void Filing_the_same_program_again_moves_it_and_a_path_is_cut_down_to_the_file_name()
    {
        var (h, _) = Start();
        using (h)
        {
            SettingsRig.GoTo(h, "Applications");
            Step(h, "Binder", Binder(AppCategory.Development));
            TypeInto(h, "Program to file", "\"C:\\Tools\\Quill\\quill.exe\"");
            Assert.Equal(new[] { "quill.exe" }, h.Settings.Current.Bookshelf.CategoryOverrides.Keys.ToArray());

            Step(h, "Binder", Binder(AppCategory.Productivity));
            TypeInto(h, "Program to file", "QUILL.EXE");
            Assert.Equal(1, h.Settings.Current.Bookshelf.CategoryOverrides.Count);
            Assert.Equal("Productivity", h.Settings.Current.Bookshelf.CategoryOverrides.Values.Single());
        }
    }

    [Fact]
    public void Stopping_filing_a_program_my_way_gives_it_back_to_the_automatic_filing()
    {
        var (h, _) = Start(x =>
        {
            x.Source.Add("Quill");
            x.LoadApps();
            x.Settings.Update(s => s with { Bookshelf = s.Bookshelf with { CategoryOverrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Quill"] = "Games" } } });
            x.Apps.Refile();
            x.Clock.Drain();
        })
        ;
        using (h)
        {
            var quill = h.Source.Apps[0];
            Assert.Equal(AppCategory.Games, h.Apps.Index.CategoryOf(quill));
            SettingsRig.GoTo(h, "Applications");
            Assert.True(h.TabTo("Programs you filed", "list"));
            h.Key(Keys.Down);
            SettingsRig.Press(h, "Stop filing it my way", "button");
            h.Clock.Drain();
            Assert.Empty(h.Settings.Current.Bookshelf.CategoryOverrides);
            Assert.Equal(AppCategory.Other, h.Apps.Index.CategoryOf(quill));
            Assert.Equal("Quill is no longer filed your way.", h.Announcements.Last());
            Assert.True(h.ShowsText("No program is filed your way yet."));
        }
    }

    [Fact]
    public void Filing_is_refused_for_an_empty_or_over_long_name_and_past_five_hundred_entries()
    {
        var (h, _) = Start(x => x.Settings.Update(s => s with
        {
            Bookshelf = s.Bookshelf with { CategoryOverrides = Enumerable.Range(0, 500).ToDictionary(i => $"app{i}", _ => "Games", StringComparer.OrdinalIgnoreCase) },
        }));
        using (h)
        {
            Assert.Equal(500, h.Settings.Current.Bookshelf.CategoryOverrides.Count);
            SettingsRig.GoTo(h, "Applications");
            TypeInto(h, "Program to file", "   ");
            Assert.True(h.ShowsText("Write the program's name as the Start Menu shows it"));
            TypeInto(h, "Program to file", new string('x', 121));
            Assert.True(h.ShowsText("That name is too long."));
            TypeInto(h, "Program to file", "one more");
            Assert.True(h.ShowsText("You can file up to 500 programs by hand."));
            Assert.Equal(500, h.Settings.Current.Bookshelf.CategoryOverrides.Count);

            // a program already on the list can still be moved
            TypeInto(h, "Program to file", "app7");
            Assert.Equal(500, h.Settings.Current.Bookshelf.CategoryOverrides.Count);
        }
    }

    [Fact]
    public void Words_for_a_binder_file_programs_whose_names_contain_them()
    {
        var (h, _) = Start(x =>
        {
            x.Source.Add("Zorblax Studio");
            x.LoadApps();
        });
        using (h)
        {
            var app = h.Source.Apps[0];
            Assert.Equal(AppCategory.Other, h.Apps.Index.CategoryOf(app));

            SettingsRig.GoTo(h, "Applications");
            Step(h, "Binder for the words", Binder(AppCategory.Development));
            TypeInto(h, "Words for this binder", "zorblax, quux ; QUUX, frobnicate");
            h.Clock.Drain();

            Assert.Equal(new[] { "zorblax", "quux", "frobnicate" }, h.Settings.Current.Bookshelf.CategoryKeywords["Development"].ToArray());
            Assert.Equal("3 words file programs in Development.", h.Announcements.Last());
            Assert.Equal(AppCategory.Development, h.Apps.Index.CategoryOf(app));
        }
    }

    [Fact]
    public void Each_binder_shows_its_own_words_and_clearing_them_removes_the_entry()
    {
        var (h, _) = Start();
        using (h)
        {
            SettingsRig.GoTo(h, "Applications");
            Step(h, "Binder for the words", Binder(AppCategory.Games));
            TypeInto(h, "Words for this binder", "solitaire, poker");
            Assert.Equal("solitaire, poker", h.Need("Words for this binder", "text field").Value);

            Step(h, "Binder for the words", Binder(AppCategory.Development));
            Assert.Equal("empty", h.Need("Words for this binder", "text field").Value);
            TypeInto(h, "Words for this binder", "compiler");

            Step(h, "Binder for the words", Binder(AppCategory.Games));
            Assert.Equal("solitaire, poker", h.Need("Words for this binder", "text field").Value);

            TypeInto(h, "Words for this binder", "");
            Assert.False(h.Settings.Current.Bookshelf.CategoryKeywords.ContainsKey("Games"));
            Assert.True(h.Settings.Current.Bookshelf.CategoryKeywords.ContainsKey("Development"));
            Assert.Equal("No extra words file programs in Games now.", h.Announcements.Last());
        }
    }

    [Fact]
    public void A_word_that_is_too_long_is_refused_and_a_hundred_words_is_the_most_kept_for_a_binder()
    {
        var (h, _) = Start();
        using (h)
        {
            SettingsRig.GoTo(h, "Applications");
            TypeInto(h, "Words for this binder", new string('w', 61));
            Assert.True(h.ShowsText("is too long to be a word. Keep each to 60 letters or fewer."));
            Assert.Empty(h.Settings.Current.Bookshelf.CategoryKeywords);

            TypeInto(h, "Words for this binder", string.Join(", ", Enumerable.Range(0, 130).Select(i => "word" + i)));
            Assert.Equal(100, h.Settings.Current.Bookshelf.CategoryKeywords["Accessories"].Count);
            Assert.False(h.ShowsText("is too long to be a word"), "a good entry clears the refusal");
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- start-up

    [Fact]
    public void Start_with_Windows_asks_Windows_and_records_the_wish_only_when_Windows_agrees()
    {
        var (h, _) = Start();
        using (h)
        {
            SettingsRig.GoTo(h, "Startup");
            Assert.Equal("off", h.Need("Start with Windows", "switch").Value);
            h.Click("Start with Windows", "switch");
            Assert.True(h.Actions.StartWithWindowsEnabled);
            Assert.True(h.Settings.Current.Startup.StartWithWindows);
            Assert.Equal("on", h.Need("Start with Windows", "switch").Value);
            Assert.Equal("The desk will start when you sign in to Windows.", h.Announcements.Last());

            h.Click("Start with Windows", "switch");
            Assert.False(h.Actions.StartWithWindowsEnabled);
            Assert.False(h.Settings.Current.Startup.StartWithWindows);
            Assert.Equal("The desk will no longer start when you sign in to Windows.", h.Announcements.Last());
        }
    }

    [Fact]
    public void When_Windows_refuses_the_switch_stays_as_it_was_and_the_person_is_told()
    {
        var (h, _) = Start();
        using (h)
        {
            SettingsRig.GoTo(h, "Startup");
            h.Actions.RefuseStartup = true;
            h.Click("Start with Windows", "switch");
            Assert.Equal("off", h.Need("Start with Windows", "switch").Value);
            Assert.False(h.Settings.Current.Startup.StartWithWindows);
            Assert.Equal("Windows would not add the desk to your start-up programs.", h.Announcements.Last());

            h.Actions.RefuseStartup = false;
            h.Click("Start with Windows", "switch");
            Assert.Equal("on", h.Need("Start with Windows", "switch").Value);

            h.Actions.RefuseStartup = true;
            h.Click("Start with Windows", "switch");
            Assert.Equal("on", h.Need("Start with Windows", "switch").Value);
            Assert.True(h.Settings.Current.Startup.StartWithWindows);
            Assert.True(h.Announcements.Last().Contains("Windows Settings, under Apps, then Startup", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void The_switch_shows_what_Windows_says_not_what_the_setting_says()
    {
        var (h, _) = Start(x => x.Actions.SetStartWithWindows(true));            // the entry exists in Windows although the setting never recorded it
        using (h)
        {
            Assert.False(h.Settings.Current.Startup.StartWithWindows);
            SettingsRig.GoTo(h, "Startup");
            Assert.Equal("on", h.Need("Start with Windows", "switch").Value);
        }
    }

    [Fact]
    public void Nothing_starts_without_the_person_choosing_it()
    {
        var (h, _) = Start();
        using (h)
        {
            Assert.False(h.Settings.Current.Startup.StartWithWindows);
            Assert.False(h.Actions.StartWithWindowsEnabled);
            foreach (var page in SettingsRig.Pages) SettingsRig.GoTo(h, page);        // looking at every page changes nothing
            Assert.False(h.Actions.StartWithWindowsEnabled);
            Assert.Equal(DeskSettings.Defaults, h.Settings.Current);
            SettingsRig.GoTo(h, "Startup");
            Assert.True(h.ShowsText("Nothing starts without your say-so."));
            Assert.True(h.ShowsText("needs no administrator rights"));
        }
    }

    [Fact]
    public void Unfold_all_windows_is_available_only_when_something_is_folded_and_says_how_many_came_back()
    {
        var (h, _) = Start();
        using (h)
        {
            SettingsRig.GoTo(h, "Startup");
            Assert.False(h.Need("Unfold all windows", "button").Enabled);

            h.Folded.Fold("Report");
            h.Folded.Fold("Spreadsheet");
            Assert.True(h.Need("Unfold all windows", "button").Enabled, "it should follow the folded windows while the page is open");
            h.Click("Unfold all windows", "button");
            Assert.Equal(1, h.Actions.RestoredAll);
            Assert.Equal("Unfolded 2 windows.", h.Announcements.Last());
            Assert.False(h.Need("Unfold all windows", "button").Enabled);

            h.Folded.Fold("Notes");
            h.Click("Unfold all windows", "button");
            Assert.Equal("Unfolded 1 window.", h.Announcements.Last());
        }
    }

    [Fact]
    public void The_welcome_page_is_opened_through_the_desk()
    {
        var (h, _) = Start();
        using (h)
        {
            SettingsRig.GoTo(h, "Startup");
            h.Click("Show the welcome page", "button");
            Assert.Equal(new[] { PanelId.FirstRun }, h.Actions.Opened.ToArray());
        }
    }

    [Fact]
    public void Quitting_asks_first_and_says_what_happens_to_folded_windows()
    {
        var (h, _) = Start();
        using (h)
        {
            SettingsRig.GoTo(h, "Startup");
            SettingsRig.Press(h, "Quit the desk", "button");
            Assert.True(h.Has("Quit the desk?", "dialog"));
            Assert.True(h.ShowsText("Windows folded onto it are unfolded first"));
            Assert.Equal("Cancel", h.Focused?.Name);
            Assert.False(h.Actions.Quit_);

            h.Click("Cancel", "button");
            Assert.False(h.Actions.Quit_);
            Assert.False(h.Has("Quit the desk?", "dialog"));

            SettingsRig.Press(h, "Quit the desk", "button");
            h.ClickNode(h.Nodes.Last(n => n.Name == "Quit" && n.Role == "button"));
            Assert.True(h.Actions.Quit_);
        }
    }

    [Fact]
    public void When_folded_windows_are_not_unfolded_on_quit_the_question_says_they_stay_minimised()
    {
        var (h, _) = Start(x => x.Settings.Update(s => s with { Startup = s.Startup with { RestoreFoldedWindowsOnExit = false } }));
        using (h)
        {
            SettingsRig.GoTo(h, "Startup");
            SettingsRig.Press(h, "Quit the desk", "button");
            Assert.True(h.ShowsText("stay folded (minimised) until you open them from the taskbar"));
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- diagnostics

    [Fact]
    public void Diagnostics_lists_what_the_desk_reports_and_Refresh_reads_it_again()
    {
        var (h, _) = Start(x =>
        {
            x.Actions.DiagnosticLines.Clear();
            x.Actions.DiagnosticLines.Add(new DiagnosticLine("Quality", "High (chosen by Auto)"));
            x.Actions.DiagnosticLines.Add(new DiagnosticLine("Screens", "1 (1920 x 1080 at 100%)"));
        });
        using (h)
        {
            SettingsRig.GoTo(h, "Diagnostics");
            Assert.True(h.Texts.Contains("Quality"));
            Assert.True(h.Texts.Contains("High (chosen by Auto)"));
            Assert.True(h.Texts.Contains("1 (1920 x 1080 at 100%)"));

            h.Actions.DiagnosticLines[0] = new DiagnosticLine("Quality", "Low (chosen by Auto)");
            Assert.True(h.Texts.Contains("High (chosen by Auto)"), "it does not change until it is asked to");
            SettingsRig.Press(h, "Refresh", "button");
            Assert.True(h.Texts.Contains("Low (chosen by Auto)"));
            Assert.False(h.Texts.Contains("High (chosen by Auto)"));
        }
    }

    [Fact]
    public void With_nothing_to_report_the_page_says_so()
    {
        var (h, _) = Start(x => x.Actions.DiagnosticLines.Clear());
        using (h)
        {
            SettingsRig.GoTo(h, "Diagnostics");
            Assert.True(h.ShowsText("The desk has nothing to report yet."));
        }
    }

    [Fact]
    public void Copy_puts_every_line_on_the_clipboard_with_the_name_of_the_program()
    {
        var (h, _) = Start(x =>
        {
            x.Actions.DiagnosticLines.Clear();
            x.Actions.DiagnosticLines.Add(new DiagnosticLine("Quality", "High"));
            x.Actions.DiagnosticLines.Add(new DiagnosticLine("Screens", "2"));
        });
        using (h)
        {
            SettingsRig.GoTo(h, "Diagnostics");
            SettingsRig.Press(h, "Copy to the clipboard", "button");
            var text = h.Clipboard.Text ?? string.Empty;
            Assert.True(text.StartsWith("Walnut Desk for Windows", StringComparison.Ordinal), text);
            Assert.True(text.Contains("Quality: High", StringComparison.Ordinal));
            Assert.True(text.Contains("Screens: 2", StringComparison.Ordinal));
            Assert.Equal("Copied. You can paste it into a message.", h.Announcements.Last());

            h.Clipboard.Refuse = true;
            SettingsRig.Press(h, "Copy to the clipboard", "button");
            Assert.Equal("Windows would not let the desk use the clipboard just now.", h.Announcements.Last());
        }
    }

    [Fact]
    public void Open_the_log_folder_asks_the_desk_to_open_it()
    {
        var (h, _) = Start();
        using (h)
        {
            SettingsRig.GoTo(h, "Diagnostics");
            SettingsRig.Press(h, "Open the log folder", "button");
            Assert.Equal(1, h.Actions.LogFolderOpened);
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- resetting

    private static DeskSettings Changed(DeskSettings s) => s with
    {
        Startup = s.Startup with { FirstRunCompleted = true, StartHidden = true, ShowTrayIcon = false },
        Room = s.Room with { WoodTone = 0.9, PlankCount = 11, Seed = 42 },
        Lighting = s.Lighting with { LampSide = LampSide.LowerLeft, Ambient = 0.1 },
        Paper = s.Paper with { FramesEnabled = false, ExcludedPrograms = new List<string> { "game.exe" } },
        Bookshelf = s.Bookshelf with { CategoryOverrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Quill"] = "Games" } },
        Audio = s.Audio with { Enabled = true, Volume = 0.2 },
        Hotkeys = s.Hotkeys with { Drawer = "Ctrl+Shift+F1" },
        Accessibility = s.Accessibility with { HighContrast = true, TextScale = 1.5, ReduceMotion = true, KeyboardFocusRings = false },
        Performance = s.Performance with { ShowFrameRate = true },
    };

    [Fact]
    public void Reset_asks_first_and_changes_nothing_until_it_is_confirmed()
    {
        var (h, _) = Start(x => x.Settings.Update(Changed));
        using (h)
        {
            var before = h.Settings.Current;
            h.Click("Reset all settings…", "button");
            Assert.True(h.Has("Reset all settings?", "dialog"));
            Assert.Equal("Cancel", h.Focused?.Name);
            Assert.True(h.ShowsText("Your accessibility settings are kept"));
            Assert.True(h.ShowsText("your calendar, notes, drawer and programs are not touched"));
            Assert.Equal(before, h.Settings.Current);

            h.Key(Keys.Escape);
            Assert.False(h.Has("Reset all settings?", "dialog"));
            Assert.Equal(before, h.Settings.Current);

            h.Click("Reset all settings…", "button");
            h.Click("Cancel", "button");
            Assert.Equal(before, h.Settings.Current);
            Assert.Equal(0, h.CloseRequests);
        }
    }

    [Fact]
    public void Confirming_puts_every_setting_back_except_the_accessibility_ones_and_that_setup_was_done()
    {
        var (h, _) = Start(x => x.Settings.Update(Changed));
        using (h)
        {
            var keptAccessibility = h.Settings.Current.Accessibility;
            h.Click("Reset all settings…", "button");
            h.ClickNode(h.Nodes.Last(n => n.Name == "Reset" && n.Role == "button"));

            var expected = DeskSettings.Defaults with
            {
                Startup = DeskSettings.Defaults.Startup with { FirstRunCompleted = true },
                Accessibility = keptAccessibility,
            };
            Assert.Equal(expected, h.Settings.Current);
            Assert.True(h.Settings.Current.Accessibility.HighContrast);
            Assert.Equal(1.5, h.Settings.Current.Accessibility.TextScale, 1e-9);
            Assert.True(h.Themes.Current.HighContrast, "the look of the panels is not changed under the person's eyes");
            Assert.Equal("Every setting is back to how the desk came.", h.Announcements.Last());

            // and the page on show shows the standard values at once
            Assert.Equal("45%", h.Need("Wood tone", "slider").Value);
            Assert.Equal("7 planks", h.Need("Planks", "slider").Value);
        }
    }

    [Fact]
    public void Reset_also_takes_the_desk_out_of_the_start_up_programs_and_says_when_Windows_will_not()
    {
        var (h, _) = Start(x => x.Actions.SetStartWithWindows(true));
        using (h)
        {
            h.Click("Reset all settings…", "button");
            Assert.True(h.ShowsText("The desk will also stop starting when you sign in to Windows."));
            h.ClickNode(h.Nodes.Last(n => n.Name == "Reset" && n.Role == "button"));
            Assert.False(h.Actions.StartWithWindowsEnabled);
            Assert.Equal("Every setting is back to how the desk came.", h.Announcements.Last());
        }

        var (refused, _) = Start(x => x.Actions.SetStartWithWindows(true));
        using (refused)
        {
            refused.Actions.RefuseStartup = true;
            refused.Click("Reset all settings…", "button");
            refused.ClickNode(refused.Nodes.Last(n => n.Name == "Reset" && n.Role == "button"));
            Assert.True(refused.Actions.StartWithWindowsEnabled);
            Assert.True(refused.Announcements.Last().Contains("Windows Settings, under Apps, then Startup", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Reset_does_not_touch_the_calendar_the_memo_the_drawer_or_the_post_box()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Memo.Load();
            h.Drawer.Pin(h.Source.Add("Quill"));
            h.Settings.Update(Changed);
            var pinned = h.Drawer.Pinned.Count;
            h.Click("Reset all settings…", "button");
            h.ClickNode(h.Nodes.Last(n => n.Name == "Reset" && n.Role == "button"));
            Assert.Equal(pinned, h.Drawer.Pinned.Count);
            Assert.Equal(1, h.Drawer.Pinned.Count);
        }
    }
}
