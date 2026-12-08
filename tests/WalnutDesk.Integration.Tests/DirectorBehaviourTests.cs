using WalnutDesk.Components.Panels;
using WalnutDesk.Core.Apps;
using WalnutDesk.Core.Data;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Input;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Quality;
using WalnutDesk.Core.Windows;
using WalnutDesk.Desktop.Desk;
using WalnutDesk.Desktop.Recovery;
using WalnutDesk.Desktop.Startup;
using WalnutDesk.Settings;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Integration.Tests;

/// <summary>The key chords: registered with Windows at start, never taken from another program, and always given back.</summary>
public class DeskDirectorShortcutTests
{
    [Fact]
    public void The_five_chords_are_registered_at_start_one_for_each_piece_of_furniture()
    {
        using var rig = new DirectorRig();
        Assert.Equal(5, rig.Platform.Hotkeys.Registered.Count);
        Assert.All(rig.Director.Shortcuts, s => Assert.True(s.IsReady, s.Value));
        Assert.Equal("Ctrl+Alt+D", rig.Shortcut(ShortcutSlot.Drawer).Chord);
        Assert.Equal("Ctrl+Alt+M", rig.Shortcut(ShortcutSlot.Memo).Chord);
    }

    [Fact]
    public void Each_chord_opens_its_own_panel_and_the_same_chord_puts_it_away()
    {
        using var rig = new DirectorRig();
        var pairs = new[]
        {
            ("Ctrl+Alt+D", PanelId.Drawer), ("Ctrl+Alt+A", PanelId.Bookshelf), ("Ctrl+Alt+N", PanelId.Post), ("Ctrl+Alt+C", PanelId.Control), ("Ctrl+Alt+M", PanelId.Memo),
        };
        foreach (var (chord, id) in pairs)
        {
            Assert.True(rig.Platform.Hotkeys.Press(chord), chord + " reaches the program.");
            Assert.Equal(id, rig.Director.Panels.Current);
            Assert.True(rig.Platform.Hotkeys.Press(chord));
            Assert.False(rig.Director.Panels.IsOpen, chord + " again puts it away.");
        }
    }

    [Fact]
    public void A_chord_works_whether_the_desk_is_in_front_behind_or_away()
    {
        using var rig = new DirectorRig();
        foreach (var command in new[] { DeskCommand.ToggleDesk, DeskCommand.HideDesk })
        {
            rig.Director.Execute(command);
            rig.Platform.Hotkeys.Press("Ctrl+Alt+N");
            Assert.Equal(PanelId.Post, rig.Director.Panels.Current);
            rig.Platform.Hotkeys.Press("Ctrl+Alt+N");
            Assert.False(rig.Director.Panels.IsOpen);
        }
    }

    [Fact]
    public void With_the_desk_behind_a_chord_opens_the_panel_on_the_screen_of_the_window_in_use()
    {
        using var rig = new DirectorRig(screens: 2, before: r =>
        {
            var notes = r.Window("Notes");
            r.MoveToScreen(notes, 2);
        });
        rig.Director.Execute(DeskCommand.ToggleDesk);
        rig.Platform.Hotkeys.Press("Ctrl+Alt+N");
        Assert.Equal("DISPLAY2", rig.Director.Panels.Monitor?.Name);
        Assert.True(rig.PanelLayers.Single().Bounds.X >= DirectorRig.Small.Width, "The panel is on the second screen.");
    }

    [Fact]
    public void With_the_desk_in_front_a_chord_opens_the_panel_on_the_screen_whose_desk_has_the_keyboard()
    {
        using var rig = new DirectorRig(screens: 2);
        rig.Platform.Hotkeys.Press("Ctrl+Alt+D");
        Assert.Equal("DISPLAY1", rig.Director.Panels.Monitor?.Name);
        rig.Platform.Hotkeys.Press("Ctrl+Alt+D");

        rig.Desk(2).Focus();
        rig.Platform.Hotkeys.Press("Ctrl+Alt+D");
        Assert.Equal("DISPLAY2", rig.Director.Panels.Monitor?.Name);
    }

    [Fact]
    public void A_chord_another_program_holds_is_left_alone_and_the_person_is_told_once()
    {
        using var rig = new DirectorRig(before: r => r.Platform.Hotkeys.Taken.Add(Hotkey.Parse("Ctrl+Alt+M")));
        Assert.Equal(4, rig.Platform.Hotkeys.Registered.Count);
        Assert.Equal(ShortcutState.Taken, rig.Shortcut(ShortcutSlot.Memo).State);
        Assert.Equal(1, rig.LettersTitled("Ctrl+Alt+M is not working"));
        Assert.Contains("Another program already uses", rig.LetterTitled("Ctrl+Alt+M")!.Body);
        Assert.False(rig.Platform.Hotkeys.Press("Ctrl+Alt+M"), "The chord belongs to the other program.");
        Assert.DoesNotContain("Ctrl+Alt+M", rig.Platform.Tray.Item(TrayCommand.Memo)!.Text);

        // changing another chord does not say it all again
        rig.Director.Settings.Update(s => s with { Hotkeys = s.Hotkeys with { Drawer = "Ctrl+Alt+J" } });
        Assert.Equal(1, rig.LettersTitled("is not working"));
    }

    [Fact]
    public void Changing_a_chord_in_the_settings_moves_its_registration()
    {
        using var rig = new DirectorRig();
        rig.Director.Settings.Update(s => s with { Hotkeys = s.Hotkeys with { Drawer = "Ctrl+Alt+J" } });
        Assert.Equal(5, rig.Platform.Hotkeys.Registered.Count);
        Assert.Contains(Hotkey.Parse("Ctrl+Alt+J"), rig.Platform.Hotkeys.Registered.Values);
        Assert.DoesNotContain(Hotkey.Parse("Ctrl+Alt+D"), rig.Platform.Hotkeys.Registered.Values);
        Assert.False(rig.Platform.Hotkeys.Press("Ctrl+Alt+D"));
        Assert.True(rig.Platform.Hotkeys.Press("Ctrl+Alt+J"));
        Assert.Equal(PanelId.Drawer, rig.Director.Panels.Current);
        Assert.Contains("Ctrl+Alt+J", rig.Platform.Tray.Item(TrayCommand.Drawer)!.Text);
    }

    [Fact]
    public void Chords_switched_off_register_nothing_and_say_nothing()
    {
        using var rig = new DirectorRig(settings: s => s with { Hotkeys = s.Hotkeys with { Enabled = false } });
        Assert.Empty(rig.Platform.Hotkeys.Registered);
        Assert.All(rig.Director.Shortcuts, s => Assert.Equal(ShortcutState.Off, s.State));
        Assert.Equal(0, rig.Director.PostBox.Letters.Count);
        Assert.DoesNotContain("Ctrl", rig.Platform.Tray.Item(TrayCommand.Drawer)!.Text);

        rig.Director.Settings.Update(s => s with { Hotkeys = s.Hotkeys with { Enabled = true } });
        Assert.Equal(5, rig.Platform.Hotkeys.Registered.Count);
    }

    [Fact]
    public void A_chord_that_windows_cannot_register_for_another_reason_gets_its_own_letter()
    {
        using var rig = new DirectorRig(before: r => r.Platform.Hotkeys.Broken.Add(Hotkey.Parse("Ctrl+Alt+A")));
        Assert.Equal(ShortcutState.Failed, rig.Shortcut(ShortcutSlot.Bookshelf).State);
        Assert.Contains("would not register", rig.LetterTitled("Ctrl+Alt+A is not working")!.Body);
    }

    [Fact]
    public void A_chord_that_was_taken_and_is_free_again_works_after_the_chords_are_applied_again()
    {
        using var rig = new DirectorRig(before: r => r.Platform.Hotkeys.Taken.Add(Hotkey.Parse("Ctrl+Alt+M")));
        Assert.Equal(ShortcutState.Taken, rig.Shortcut(ShortcutSlot.Memo).State);
        rig.Platform.Hotkeys.Taken.Clear();
        rig.Director.Settings.Update(s => s with { Hotkeys = s.Hotkeys with { Enabled = false } });
        rig.Director.Settings.Update(s => s with { Hotkeys = s.Hotkeys with { Enabled = true } });
        Assert.Equal(ShortcutState.Ready, rig.Shortcut(ShortcutSlot.Memo).State);
        Assert.Equal(5, rig.Platform.Hotkeys.Registered.Count);
    }

    [Fact]
    public void A_chord_that_is_not_a_chord_in_the_settings_file_is_replaced_by_the_standard_one_and_the_person_is_told()
    {
        using var rig = new DirectorRig(before: r =>
        {
            var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(r.Paths.SettingsFile))!;
            json["Hotkeys"]!["Memo"] = "banana";
            File.WriteAllText(r.Paths.SettingsFile, json.ToJsonString());
        });
        Assert.Equal("Ctrl+Alt+M", rig.Director.Settings.Current.Hotkeys.Memo);
        Assert.Equal(ShortcutState.Ready, rig.Shortcut(ShortcutSlot.Memo).State);
        Assert.Equal(1, rig.LettersTitled("settings were not valid"));
    }

    [Fact]
    public void The_chords_are_given_back_when_the_desk_ends()
    {
        var rig = new DirectorRig();
        Assert.Equal(5, rig.Platform.Hotkeys.Registered.Count);
        rig.Director.Dispose();
        Assert.Empty(rig.Platform.Hotkeys.Registered);
        rig.Dispose();
    }

    [Fact]
    public void A_chord_pressed_while_the_desk_is_quitting_does_nothing()
    {
        using var rig = new DirectorRig();
        rig.Director.Quit();
        rig.Platform.Hotkeys.Press("Ctrl+Alt+D");
        Assert.False(rig.Director.Panels.IsOpen);
    }
}

/// <summary>The icon in the notification area: it is the way back to everything, so it must say the truth and always work.</summary>
public class DeskDirectorTrayTests
{
    [Fact]
    public void The_icon_is_there_from_the_start_and_its_menu_says_where_the_desk_is()
    {
        using var rig = new DirectorRig();
        var tray = rig.Platform.Tray;
        Assert.True(tray.Visible);
        Assert.Equal("Put the desk behind my windows", tray.Item(TrayCommand.Show)!.Text);
        rig.Director.Execute(DeskCommand.ToggleDesk);
        Assert.Equal("Bring the desk forward", tray.Item(TrayCommand.Show)!.Text);
        rig.Director.Execute(DeskCommand.HideDesk);
        Assert.Equal("Show the desk", tray.Item(TrayCommand.Show)!.Text);
        Assert.Contains("put away", tray.Tooltip);
        Assert.False(tray.Item(TrayCommand.Hide)!.Enabled);
    }

    [Fact]
    public void The_menu_shows_the_chords_that_work_beside_the_entries()
    {
        using var rig = new DirectorRig();
        Assert.Contains("Ctrl+Alt+D", rig.Platform.Tray.Item(TrayCommand.Drawer)!.Text);
        Assert.Contains("Ctrl+Alt+A", rig.Platform.Tray.Item(TrayCommand.Bookshelf)!.Text);
        Assert.Contains("Ctrl+Alt+N", rig.Platform.Tray.Item(TrayCommand.PostBox)!.Text);
        Assert.Contains("Ctrl+Alt+C", rig.Platform.Tray.Item(TrayCommand.ControlPanel)!.Text);
        Assert.Contains("Ctrl+Alt+M", rig.Platform.Tray.Item(TrayCommand.Memo)!.Text);
    }

    [Fact]
    public void Each_entry_of_the_menu_opens_what_it_says()
    {
        using var rig = new DirectorRig();
        var tray = rig.Platform.Tray;
        var pairs = new[]
        {
            (TrayCommand.Drawer, PanelId.Drawer), (TrayCommand.Bookshelf, PanelId.Bookshelf), (TrayCommand.PostBox, PanelId.Post), (TrayCommand.ControlPanel, PanelId.Control),
            (TrayCommand.Calendar, PanelId.Calendar), (TrayCommand.Memo, PanelId.Memo), (TrayCommand.Settings, PanelId.Settings),
        };
        foreach (var (command, id) in pairs)
        {
            Assert.True(tray.Choose(command));
            Assert.Equal(id, rig.Director.Panels.Current);
        }
    }

    [Fact]
    public void Putting_the_desk_away_from_the_menu_leaves_the_way_back()
    {
        using var rig = new DirectorRig();
        Assert.True(rig.Platform.Tray.Choose(TrayCommand.Hide));
        Assert.Equal(DeskPresence.Away, rig.Director.Presence);
        Assert.True(rig.Platform.Tray.Visible);
        Assert.True(rig.Platform.Tray.Choose(TrayCommand.Show));
        Assert.Equal(DeskPresence.Forward, rig.Director.Presence);
    }

    [Fact]
    public void Quitting_from_the_menu_unfolds_what_the_desk_folded_and_ends_the_program()
    {
        nint notes = 0;
        using var rig = new DirectorRig(before: r => notes = r.Window("Notes"));
        rig.Director.Shell.Fold(notes);
        Assert.True(rig.Platform.Windows.Query(notes)!.IsMinimized);
        Assert.True(rig.Platform.Tray.Choose(TrayCommand.Quit));
        Assert.True(rig.Platform.QuitRequested);
        Assert.Equal(0, rig.Platform.ExitCode);
        Assert.False(rig.Platform.Windows.Query(notes)!.IsMinimized, "The ordinary desktop is as it was.");
    }

    [Fact]
    public void Start_with_Windows_changes_the_list_only_when_chosen_and_the_menu_shows_the_truth()
    {
        using var rig = new DirectorRig();
        var tray = rig.Platform.Tray;
        Assert.False(tray.Item(TrayCommand.StartWithWindows)!.Checked);

        Assert.True(tray.Choose(TrayCommand.StartWithWindows));
        Assert.True(rig.Platform.Startup.Enabled);
        Assert.Equal("\"C:\\Walnut\\WalnutDesk.exe\" --startup", rig.Platform.Startup.Command);
        Assert.True(rig.Director.Settings.Current.Startup.StartWithWindows);
        Assert.True(tray.Item(TrayCommand.StartWithWindows)!.Checked);

        Assert.True(tray.Choose(TrayCommand.StartWithWindows));
        Assert.False(rig.Platform.Startup.Enabled);
        Assert.Null(rig.Platform.Startup.Command);
        Assert.False(rig.Director.Settings.Current.Startup.StartWithWindows);
        Assert.False(tray.Item(TrayCommand.StartWithWindows)!.Checked);
        Assert.Equal(2, rig.Platform.Startup.Writes);
    }

    [Fact]
    public void When_windows_refuses_the_start_up_entry_nothing_changes_and_the_person_is_told()
    {
        using var rig = new DirectorRig();
        rig.Platform.Startup.Refuse = true;
        Assert.True(rig.Platform.Tray.Choose(TrayCommand.StartWithWindows));
        Assert.False(rig.Platform.Startup.Enabled);
        Assert.False(rig.Director.Settings.Current.Startup.StartWithWindows);
        Assert.False(rig.Platform.Tray.Item(TrayCommand.StartWithWindows)!.Checked);
        Assert.Equal(1, rig.LettersTitled("would not add the desk to your start-up programs"));
    }

    [Fact]
    public void A_click_on_the_icon_brings_the_desk_and_another_puts_it_behind_the_windows()
    {
        using var rig = new DirectorRig(plan: new StartPlan(StartMode.Run, DeskCommand.None, true, null, null));
        Assert.Equal(DeskPresence.Away, rig.Director.Presence);
        rig.Platform.Tray.Click();
        Assert.Equal(DeskPresence.Forward, rig.Director.Presence);
        rig.Platform.Tray.Click();
        Assert.Equal(DeskPresence.Behind, rig.Director.Presence);
    }

    [Fact]
    public void Without_the_icon_by_the_person_s_choice_none_shows_and_it_comes_back_when_chosen()
    {
        using var rig = new DirectorRig(settings: s => s with { Startup = s.Startup with { ShowTrayIcon = false } });
        Assert.False(rig.Platform.Tray.Visible);
        Assert.Equal(DeskPresence.Forward, rig.Director.Presence);
        rig.Director.Settings.Update(s => s with { Startup = s.Startup with { ShowTrayIcon = true } });
        Assert.True(rig.Platform.Tray.Visible);
        rig.Director.Settings.Update(s => s with { Startup = s.Startup with { ShowTrayIcon = false } });
        Assert.False(rig.Platform.Tray.Visible);
    }

    [Fact]
    public void Unread_letters_are_counted_beside_the_post_box_and_in_the_words_by_the_icon()
    {
        using var rig = new DirectorRig();
        Assert.DoesNotContain("unread", rig.Platform.Tray.Tooltip);
        rig.Director.PostBox.Add("Test", "First", "One.", LetterKind.Info, null);
        rig.Director.PostBox.Add("Test", "Second", "Two.", LetterKind.Info, null);
        Assert.Contains("2 unread letters", rig.Platform.Tray.Tooltip);
        Assert.Contains("(2 unread)", rig.Platform.Tray.Item(TrayCommand.PostBox)!.Text);
    }

    [Fact]
    public void The_icon_is_taken_away_when_the_desk_ends()
    {
        var rig = new DirectorRig();
        Assert.True(rig.Platform.Tray.Visible);
        rig.Director.Dispose();
        Assert.False(rig.Platform.Tray.Visible);
        rig.Dispose();
    }
}

/// <summary>Letters that arrive show as a slip of paper in the corner, when the person can see the desk and has not asked otherwise.</summary>
public class DeskDirectorLetterTests
{
    [Fact]
    public void A_new_letter_shows_as_a_slip_while_the_desk_is_in_use()
    {
        using var rig = new DirectorRig();
        rig.Director.PostBox.Add("Calendar", "Dentist at ten", "Your reminder.", LetterKind.Info, null);
        Assert.True(rig.Director.Slips.IsShowing);
        Assert.Equal("Dentist at ten", rig.Director.Slips.Current!.Title);
        Assert.Equal(1, rig.SlipLayers.Count(o => o.IsVisible));
        Assert.Empty(rig.Platform.Sound.Played);    // sounds are off unless the person turned them on
    }

    [Fact]
    public void A_letter_rings_a_soft_bell_only_when_the_person_turned_sounds_on()
    {
        using var rig = new DirectorRig(settings: s => s with { Audio = s.Audio with { Enabled = true } });
        rig.Platform.Sound.Played.Clear();
        rig.Director.PostBox.Add("Test", "Ring", "A bell.", LetterKind.Info, null);
        Assert.Equal(1, rig.Platform.Sound.Played.Count);
        Assert.True(rig.Platform.Sound.Played[0].Length > 44, "A real sound file, not an empty one.");
    }

    [Fact]
    public void A_slip_is_shown_behind_the_windows_too_but_not_while_the_desk_is_put_away()
    {
        using var rig = new DirectorRig();
        rig.Director.Execute(DeskCommand.ToggleDesk);
        rig.Director.PostBox.Add("Test", "Behind", "Visible.", LetterKind.Info, null);
        Assert.True(rig.Director.Slips.IsShowing);

        rig.Director.Execute(DeskCommand.HideDesk);
        Assert.False(rig.Director.Slips.IsShowing, "Putting the desk away takes the slip away.");
        rig.Director.PostBox.Add("Test", "Away", "Not shown.", LetterKind.Info, null);
        Assert.False(rig.Director.Slips.IsShowing);
        Assert.Equal(2, rig.Director.PostBox.Letters.Count);
    }

    [Fact]
    public void No_slip_while_the_post_box_is_open_and_the_post_box_opening_takes_the_slip_away()
    {
        using var rig = new DirectorRig();
        rig.Director.PostBox.Add("Test", "One", "First.", LetterKind.Info, null);
        Assert.True(rig.Director.Slips.IsShowing);
        rig.Director.Execute(DeskCommand.TogglePostBox);
        Assert.False(rig.Director.Slips.IsShowing);
        rig.Director.PostBox.Add("Test", "Two", "Second.", LetterKind.Info, null);
        Assert.False(rig.Director.Slips.IsShowing, "The letter is in the box in front of the person.");
    }

    [Fact]
    public void No_slip_when_the_person_switched_them_off_but_the_letters_still_arrive()
    {
        using var rig = new DirectorRig(settings: s => s with { Post = s.Post with { ShowToast = false } });
        rig.Director.PostBox.Add("Test", "Quiet", "No slip.", LetterKind.Info, null);
        Assert.False(rig.Director.Slips.IsShowing);
        Assert.Equal(1, rig.Director.PostBox.Letters.Count);
        Assert.Equal(1, rig.Director.PostBox.Unread);
    }

    [Fact]
    public void Switching_slips_off_takes_one_that_is_showing_away()
    {
        using var rig = new DirectorRig();
        rig.Director.PostBox.Add("Test", "Showing", "Now.", LetterKind.Info, null);
        Assert.True(rig.Director.Slips.IsShowing);
        rig.Director.Settings.Update(s => s with { Post = s.Post with { ShowToast = false } });
        Assert.False(rig.Director.Slips.IsShowing);
    }

    [Fact]
    public void Clicking_the_slip_opens_the_post_box_and_the_slip_goes()
    {
        using var rig = new DirectorRig();
        rig.Director.PostBox.Add("Test", "Read me", "Please.", LetterKind.Info, null);
        var layer = rig.SlipLayers.Single();
        layer.Click(layer.Bounds.Width / 2, layer.Bounds.Height / 2);
        Assert.Equal(PanelId.Post, rig.Director.Panels.Current);
        Assert.False(rig.Director.Slips.IsShowing);
    }

    [Fact]
    public void A_slip_goes_by_itself_after_a_few_seconds()
    {
        using var rig = new DirectorRig();
        rig.Director.PostBox.Add("Test", "Short stay", "Gone soon.", LetterKind.Info, null);
        rig.Settle(3000);
        Assert.True(rig.Director.Slips.IsShowing);
        rig.Settle(6000);
        Assert.False(rig.Director.Slips.IsShowing);
    }

    [Fact]
    public void A_letter_that_arrives_while_the_screen_is_locked_shows_no_slip_and_waits_in_the_post_box()
    {
        using var rig = new DirectorRig(settings: s => s with { Audio = s.Audio with { Enabled = true } });
        rig.Platform.Sound.Played.Clear();
        rig.Platform.RaiseSession(SessionChange.Locked);
        rig.Director.PostBox.Add("Test", "While locked", "Wait.", LetterKind.Info, null);
        Assert.False(rig.Director.Slips.IsShowing, "Nothing is drawn for a person who is not there.");
        Assert.Empty(rig.Platform.Sound.Played);
        Assert.Equal(1, rig.Director.PostBox.Unread);

        rig.Platform.RaiseSession(SessionChange.Unlocked);
        Assert.False(rig.Director.Slips.IsShowing, "The letter is not shown later as if it were new; it is in the post box.");
        Assert.Equal(1, rig.Director.PostBox.Unread);
        rig.Director.PostBox.Add("Test", "After", "Back again.", LetterKind.Info, null);
        Assert.True(rig.Director.Slips.IsShowing, "Slips come back when the person does.");
    }

    [Fact]
    public void No_slip_and_no_bell_while_windows_says_a_full_screen_program_or_a_presentation_is_in_front_but_the_letter_is_kept()
    {
        using var rig = new DirectorRig(settings: s => s with { Audio = s.Audio with { Enabled = true } });
        rig.Platform.Sound.Played.Clear();
        rig.Platform.DoNotInterrupt = true;
        rig.Director.PostBox.Add("Calendar", "Dentist at ten", "Your reminder.", LetterKind.Info, null);
        Assert.False(rig.Director.Slips.IsShowing, "Nothing pops up over a game, a film or a presentation.");
        Assert.Empty(rig.Platform.Sound.Played);
        Assert.Equal(1, rig.Director.PostBox.Letters.Count);
        Assert.Equal(1, rig.Director.PostBox.Unread);

        rig.Platform.DoNotInterrupt = false;
        rig.Director.PostBox.Add("Calendar", "Lunch", "Your reminder.", LetterKind.Info, null);
        Assert.True(rig.Director.Slips.IsShowing, "Slips are back once Windows says the person may be interrupted.");
        Assert.Equal("Lunch", rig.Director.Slips.Current!.Title);
    }


    [Fact]
    public void When_the_post_box_is_switched_off_nothing_is_kept()
    {
        using var rig = new DirectorRig(settings: s => s with { Post = s.Post with { Enabled = false } });
        Assert.Null(rig.Director.PostBox.Add("Test", "Nobody home", "Dropped.", LetterKind.Info, null));
        Assert.Equal(0, rig.Director.PostBox.Letters.Count);
        Assert.False(rig.Director.Slips.IsShowing);
    }

    [Fact]
    public void The_post_box_keeps_no_more_letters_than_the_person_allowed()
    {
        using var rig = new DirectorRig(settings: s => s with { Post = s.Post with { MaxLetters = 10 } });
        for (var i = 0; i < 14; i++) rig.Director.PostBox.Add("Test", "Letter " + i, "Body.", LetterKind.Info, null);
        Assert.Equal(10, rig.Director.PostBox.Letters.Count);
    }
}

/// <summary>What a run that ended badly leaves behind, and what a clean ending leaves: windows must never stay hidden from the person.</summary>
public class DeskDirectorRecoveryTests
{
    private static JournalEntry Entry(nint handle, string title, uint processId = 321) =>
        new((long)handle, processId, "TestWindow", title, false, DateTimeOffset.UtcNow);

    /// <summary>What an earlier run left in the journal: it had folded these windows and then ended (cleanly or not).</summary>
    private static void LeaveJournal(DirectorRig rig, bool clean, params JournalEntry[] folded)
    {
        var journal = new RecoveryJournal(rig.Paths.RecoveryJournalFile, NullLog.Instance, () => DateTimeOffset.UtcNow);
        journal.Begin(deskVisible: true);
        journal.Update(true, folded);
        if (clean) journal.EndCleanly(folded);
    }

    [Fact]
    public void A_window_left_folded_by_a_run_that_ended_badly_is_unfolded_at_the_next_start()
    {
        nint budget = 0;
        using var rig = new DirectorRig(before: r =>
        {
            budget = r.Window("Budget", processId: 321);
            r.Platform.Windows.Minimize(budget);
            LeaveJournal(r, clean: false, Entry(budget, "Budget"));
        });
        Assert.False(rig.Platform.Windows.Query(budget)!.IsMinimized, "The window is back.");
        var letter = rig.LetterTitled("did not close properly");
        Assert.NotNull(letter);
        Assert.Contains("1 window", letter!.Body);
    }

    [Fact]
    public void A_window_left_folded_on_purpose_by_a_clean_ending_stays_folded()
    {
        nint budget = 0;
        using var rig = new DirectorRig(before: r =>
        {
            budget = r.Window("Budget", processId: 321);
            r.Platform.Windows.Minimize(budget);
            LeaveJournal(r, clean: true, Entry(budget, "Budget"));
        });
        Assert.True(rig.Platform.Windows.Query(budget)!.IsMinimized);
        Assert.Equal(0, rig.LettersTitled("did not close properly"));
    }

    [Fact]
    public void A_bad_ending_with_nothing_folded_only_says_so()
    {
        using var rig = new DirectorRig(before: r => LeaveJournal(r, clean: false));
        var letter = rig.LetterTitled("did not close properly");
        Assert.NotNull(letter);
        Assert.Contains("nothing of yours was lost", letter!.Body);
    }

    [Fact]
    public void A_window_that_a_different_program_now_has_under_the_same_number_is_left_alone()
    {
        using var rig = new DirectorRig(before: r =>
        {
            // the desk had folded handle 0x777 (a program with process 321); that window is gone and another program got the same number
            r.Platform.Windows.AddWithHandle(0x777, "Somebody else", DirectorRig.Box, processId: 999);
            r.Platform.Windows.Minimize(0x777);
            LeaveJournal(r, clean: false, Entry(0x777, "Budget", processId: 321));
        });
        Assert.True(rig.Platform.Windows.Query(0x777)!.IsMinimized, "Only the window the desk folded is brought back.");
        Assert.Contains("No window needed bringing back", rig.LetterTitled("did not close properly")!.Body);
    }

    [Fact]
    public void A_window_that_is_gone_is_not_a_problem()
    {
        using var rig = new DirectorRig(before: r => LeaveJournal(r, clean: false, Entry(0x888, "Closed meanwhile")));
        Assert.Equal(DeskPresence.Forward, rig.Director.Presence);
        Assert.Equal(1, rig.LettersTitled("did not close properly"));
    }

    [Fact]
    public void A_clean_start_makes_no_recovery_letter()
    {
        using var rig = new DirectorRig();
        Assert.Equal(0, rig.LettersTitled("did not close properly"));
    }

    [Fact]
    public void Quitting_unfolds_the_windows_the_desk_folded_and_marks_the_ending_clean()
    {
        nint notes = 0;
        using var rig = new DirectorRig(before: r => notes = r.Window("Notes"));
        rig.Director.Shell.Fold(notes);
        rig.Settle();
        Assert.True(rig.Platform.Windows.Query(notes)!.IsMinimized);
        var journal = RecoveryJournal.TryRead(rig.Paths.RecoveryJournalFile)!;
        Assert.Equal(1, journal.Folded.Count);

        rig.Director.Quit();
        Assert.False(rig.Platform.Windows.Query(notes)!.IsMinimized);
        var after = RecoveryJournal.TryRead(rig.Paths.RecoveryJournalFile)!;
        Assert.True(after.CleanExit);
        Assert.Empty(after.Folded);
        Assert.True(rig.Platform.QuitRequested);
    }

    [Fact]
    public void Quitting_can_leave_windows_folded_when_the_person_chose_so_and_the_journal_keeps_them()
    {
        nint notes = 0;
        using var rig = new DirectorRig(settings: s => s with { Startup = s.Startup with { RestoreFoldedWindowsOnExit = false } }, before: r => notes = r.Window("Notes"));
        rig.Director.Shell.Fold(notes);
        rig.Settle();
        rig.Director.Quit();
        Assert.True(rig.Platform.Windows.Query(notes)!.IsMinimized, "The person chose to leave it folded.");
        var after = RecoveryJournal.TryRead(rig.Paths.RecoveryJournalFile)!;
        Assert.True(after.CleanExit);
        Assert.Equal(1, after.Folded.Count);
        Assert.Equal((long)notes, after.Folded[0].Handle);
    }

    [Fact]
    public void A_window_the_person_minimised_themselves_is_never_touched_on_quit()
    {
        nint notes = 0;
        using var rig = new DirectorRig(before: r => notes = r.Window("Notes"));
        rig.Platform.Windows.Minimize(notes);      // with the window's own button, not the desk's corner
        rig.Settle();
        rig.Director.Quit();
        Assert.True(rig.Platform.Windows.Query(notes)!.IsMinimized);
        Assert.DoesNotContain($"restore {notes:X}", rig.Commands);
    }

    [Fact]
    public void The_restore_command_unfolds_every_folded_window_without_stealing_the_keyboard()
    {
        nint a = 0, b = 0;
        using var rig = new DirectorRig(before: r => { a = r.Window("A"); b = r.Window("B"); });
        rig.Director.Shell.Fold(a);
        rig.Director.Shell.Fold(b);
        rig.Settle();
        rig.Platform.Windows.Commands.Clear();
        rig.Director.Execute(DeskCommand.RestoreWindows);
        Assert.False(rig.Platform.Windows.Query(a)!.IsMinimized);
        Assert.False(rig.Platform.Windows.Query(b)!.IsMinimized);
        Assert.DoesNotContain(rig.Commands, c => c.StartsWith("activate", StringComparison.Ordinal));
    }

    [Fact]
    public void Disposing_without_a_quit_command_still_unfolds_and_marks_the_ending_clean()
    {
        nint notes = 0;
        var rig = new DirectorRig(before: r => notes = r.Window("Notes"));
        rig.Director.Shell.Fold(notes);
        rig.Settle();
        var path = rig.Paths.RecoveryJournalFile;
        rig.Director.Dispose();
        Assert.False(rig.Platform.Windows.Query(notes)!.IsMinimized);
        Assert.True(RecoveryJournal.TryRead(path)!.CleanExit);
        rig.Dispose();
    }

    [Fact]
    public void Quitting_twice_is_the_same_as_quitting_once()
    {
        using var rig = new DirectorRig();
        rig.Director.Quit();
        rig.Director.Quit();
        rig.Director.Execute(DeskCommand.Quit);
        Assert.True(rig.Director.IsQuitting);
        Assert.Equal(0, rig.Platform.ExitCode);
    }

    [Fact]
    public void After_quitting_commands_are_ignored()
    {
        using var rig = new DirectorRig();
        rig.Director.Quit();
        rig.Director.Execute(DeskCommand.ToggleMemo);
        Assert.False(rig.Director.Panels.IsOpen);
    }
}

/// <summary>Changes the person makes in Settings take effect at once, in the right place, and no further.</summary>
public class DeskDirectorSettingsTests
{
    [Fact]
    public void The_room_is_asked_for_on_every_screen_at_start_and_shown_on_its_desk_when_drawn()
    {
        using var rig = new DirectorRig(screens: 2);
        Assert.True(rig.PendingDrawings >= 2);
        Assert.Null(rig.Surface(1).Frame);
        rig.DrawRooms();
        Assert.NotNull(rig.Surface(1).Frame);
        Assert.NotNull(rig.Surface(2).Frame);
        Assert.True(rig.Desk(1).Presents > 0);
        Assert.Equal(rig.Desk(1).Bounds.Width, rig.Desk(1).LastPicture!.Width);
    }

    [Fact]
    public void A_changed_graphics_level_asks_for_the_room_again_after_a_short_wait()
    {
        using var rig = new DirectorRig();
        rig.DrawRooms();
        Assert.Equal(0, rig.PendingDrawings);
        rig.Director.Settings.Update(s => s with { Performance = s.Performance with { Quality = QualityMode.Low } });
        Assert.Equal(0, rig.PendingDrawings);
        rig.Settle(100);
        Assert.True(rig.PendingDrawings > 0, "A change waits a moment, in case there are more.");
        rig.DrawRooms();
        Assert.Equal(QualityMode.Low, rig.Director.Quality.Current.Mode);
    }

    [Fact]
    public void A_change_of_the_lamp_draws_the_room_again()
    {
        using var rig = new DirectorRig();
        rig.DrawRooms();
        rig.Director.Settings.Update(s => s with { Lighting = s.Lighting with { LampIntensity = 0.5 } });
        rig.Settle(100);
        Assert.True(rig.PendingDrawings > 0);
    }

    [Fact]
    public void A_setting_that_does_not_touch_the_room_does_not_draw_it_again()
    {
        using var rig = new DirectorRig();
        rig.DrawRooms();
        rig.Director.Settings.Update(s => s with { Post = s.Post with { ShowToast = false } });
        rig.Settle(200);
        Assert.Equal(0, rig.PendingDrawings);
    }

    [Fact]
    public void Reduced_motion_follows_the_settings_and_windows()
    {
        using var rig = new DirectorRig(settings: s => s with { Motion = s.Motion with { Enabled = true } });
        Assert.False(rig.Director.Animator.ReducedMotion);
        rig.Platform.PrefersReducedMotion = true;
        rig.Platform.RaiseSystemSettingsChanged();
        Assert.True(rig.Director.Animator.ReducedMotion, "Windows asked for fewer animations.");

        rig.Director.Settings.Update(s => s with { Motion = s.Motion with { FollowWindowsSetting = false } });
        Assert.False(rig.Director.Animator.ReducedMotion, "The person said not to follow Windows.");

        rig.Director.Settings.Update(s => s with { Accessibility = s.Accessibility with { ReduceMotion = true } });
        Assert.True(rig.Director.Animator.ReducedMotion);
    }

    [Fact]
    public void The_speed_of_motion_is_kept_within_sensible_limits()
    {
        using var rig = new DirectorRig(settings: s => s with { Motion = s.Motion with { Enabled = true, Speed = 2.0 } });
        Assert.Equal(2.0f, rig.Director.Animator.Speed);
    }

    [Fact]
    public void The_detail_of_the_log_follows_the_settings()
    {
        using var rig = new DirectorRig();
        Assert.True(rig.LogLevels.Count >= 1, "The log is given its level at start.");
        rig.Director.Settings.Update(s => s with { Performance = s.Performance with { LogLevel = LogLevel.Debug } });
        Assert.Equal(LogLevel.Debug, rig.LogLevels[^1]);
    }

    [Fact]
    public void Turning_paper_off_removes_every_sheet_and_turning_it_on_brings_them_back()
    {
        using var rig = new DirectorRig(before: r => { r.Window("A"); r.Window("B", processId: 101); });
        rig.Director.Execute(DeskCommand.ToggleDesk);
        rig.Settle();
        Assert.Equal(2, rig.ShownPapers.Count());

        rig.Director.Settings.Update(s => s with { Paper = s.Paper with { FramesEnabled = false } });
        rig.Settle();
        Assert.Equal(0, rig.ShownPapers.Count());

        rig.Director.Settings.Update(s => s with { Paper = s.Paper with { FramesEnabled = true } });
        rig.Settle();
        Assert.Equal(2, rig.ShownPapers.Count());
    }

    [Fact]
    public void A_window_that_is_opened_while_the_desk_is_behind_gets_its_paper_and_loses_it_when_it_closes()
    {
        using var rig = new DirectorRig();
        rig.Director.Execute(DeskCommand.ToggleDesk);
        var window = rig.Window("Late arrival");
        rig.Settle();
        Assert.Equal(1, rig.ShownPapers.Count());
        rig.Platform.Windows.Remove(window);
        rig.Settle();
        Assert.Equal(0, rig.ShownPapers.Count());
        Assert.Equal(0, rig.Papers.Count(p => p.IsVisible));
    }

    [Fact]
    public void The_memo_is_kept_after_the_time_the_person_chose_and_not_before()
    {
        using var rig = new DirectorRig(settings: s => s with { Time = s.Time with { MemoAutosaveSeconds = 3 } });
        rig.Director.Memo.SetText("A thought that must not be lost.");
        rig.Settle(1000);
        Assert.False(File.Exists(rig.Paths.MemoFile) && File.ReadAllText(rig.Paths.MemoFile).Contains("must not be lost"), "Not yet.");
        rig.Settle(3000);
        Assert.Contains("must not be lost", File.ReadAllText(rig.Paths.MemoFile));
    }

    [Fact]
    public void Letters_are_written_out_soon_after_they_arrive()
    {
        using var rig = new DirectorRig();
        rig.Director.PostBox.Add("Test", "Soon on disk", "Body.", LetterKind.Info, null);
        rig.Settle(10_000);
        Assert.Contains("Soon on disk", File.ReadAllText(rig.Paths.PostFile));
    }

    [Fact]
    public void Everything_is_written_out_when_the_desk_ends_even_without_waiting()
    {
        var rig = new DirectorRig();
        rig.Director.Memo.SetText("Last words before the end.");
        rig.Director.PostBox.Add("Test", "Final letter", "Body.", LetterKind.Info, null);
        rig.Director.Dispose();
        Assert.Contains("Last words", File.ReadAllText(rig.Paths.MemoFile));
        Assert.Contains("Final letter", File.ReadAllText(rig.Paths.PostFile));
        rig.Dispose();
    }
}

/// <summary>What the panels can ask of the desk: these are the ways the Settings page, the drawer and the calendar reach Windows.</summary>
public class DeskDirectorActionsTests
{
    private static IDeskActions ActionsOf(DirectorRig rig)
    {
        rig.Director.Execute(DeskCommand.OpenSettings);
        return rig.Services!.Actions;
    }

    [Fact]
    public void Exporting_the_calendar_writes_a_new_file_each_time_and_never_overwrites()
    {
        using var rig = new DirectorRig();
        var actions = ActionsOf(rig);
        var first = actions.ExportCalendar("BEGIN:VCALENDAR\r\nEND:VCALENDAR\r\n", out var message);
        Assert.NotNull(first);
        Assert.True(File.Exists(first!), message);
        Assert.Contains("WalnutDesk-calendar-2026-11-25", Path.GetFileName(first));
        var second = actions.ExportCalendar("BEGIN:VCALENDAR\r\nEND:VCALENDAR\r\n", out _);
        Assert.NotNull(second);
        Assert.NotEqual(first, second);
        Assert.True(File.Exists(first) && File.Exists(second!));
    }

    [Fact]
    public void Exporting_where_nothing_can_be_written_says_so_and_returns_nothing()
    {
        using var rig = new DirectorRig(before: r => File.WriteAllText(r.Folder.File("export"), "a file where the folder should be"));
        var actions = ActionsOf(rig);
        var path = actions.ExportCalendar("BEGIN:VCALENDAR\r\nEND:VCALENDAR\r\n", out var message);
        Assert.Null(path);
        Assert.False(string.IsNullOrWhiteSpace(message));
    }

    [Fact]
    public void Launching_a_program_from_a_panel_steps_the_desk_aside_and_a_failed_launch_does_not()
    {
        using var rig = new DirectorRig();
        var app = rig.Platform.Apps.Add("Paint");
        var actions = ActionsOf(rig);

        rig.Platform.Apps.OnLaunch = _ => new LaunchResult(LaunchOutcome.Failed, "It would not start.");
        actions.Launch(app);
        Assert.Contains(app, rig.Platform.Apps.Launched);
        Assert.True(rig.Director.Presence == DeskPresence.Forward, "A program that did not start is no reason to put the desk away.");

        rig.Platform.Apps.OnLaunch = null;
        actions.Launch(app);
        Assert.Equal(DeskPresence.Behind, rig.Director.Presence);
    }

    [Fact]
    public void Opening_a_panel_from_a_panel_works_through_the_same_door_as_a_shortcut()
    {
        using var rig = new DirectorRig();
        var actions = ActionsOf(rig);
        actions.Open(PanelId.Calendar);
        rig.Settle();
        Assert.Equal(PanelId.Calendar, rig.Director.Panels.Current);
    }

    [Fact]
    public void The_diagnostics_say_how_the_desk_stands_without_claiming_what_it_does_not_do()
    {
        using var rig = new DirectorRig();
        var lines = ActionsOf(rig).Diagnostics();
        Assert.Contains(lines, l => l.Name == "Version");
        Assert.Contains(lines, l => l.Name == "Shortcut Ctrl+Alt+D" && l.Value.StartsWith("Drawer: ready", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.Value.Contains("ray tracing", StringComparison.OrdinalIgnoreCase) && !l.Value.Contains("no ", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(lines, l => l.Name.StartsWith("Screen", StringComparison.Ordinal));
    }

    [Fact]
    public void The_diagnostics_say_what_windows_answered_about_interrupting()
    {
        using var rig = new DirectorRig();
        Assert.Contains(ActionsOf(rig).Diagnostics(), l => l.Name == "Windows says not to interrupt" && l.Value == "no");
        rig.Platform.DoNotInterrupt = true;
        Assert.Contains(ActionsOf(rig).Diagnostics(), l => l.Name == "Windows says not to interrupt" && l.Value.StartsWith("yes", StringComparison.Ordinal));
    }

    [Fact]
    public void The_diagnostics_name_a_shortcut_that_does_not_work()
    {
        using var rig = new DirectorRig(before: r => r.Platform.Hotkeys.Taken.Add(Hotkey.Parse("Ctrl+Alt+M")));
        var lines = ActionsOf(rig).Diagnostics();
        Assert.Contains(lines, l => l.Name == "Shortcut Ctrl+Alt+M" && l.Value.StartsWith("Memo pad:", StringComparison.Ordinal) && l.Value.Contains("left alone", StringComparison.Ordinal));
    }

    [Fact]
    public void The_restore_action_reports_how_many_windows_it_unfolded()
    {
        nint a = 0, b = 0;
        using var rig = new DirectorRig(before: r => { a = r.Window("A"); b = r.Window("B"); });
        rig.Director.Shell.Fold(a);
        rig.Director.Shell.Fold(b);
        rig.Settle();
        var actions = ActionsOf(rig);
        Assert.Equal(2, actions.RestoreAllWindows());
        Assert.Equal(0, actions.RestoreAllWindows());
    }

    [Fact]
    public void Start_with_Windows_from_the_settings_page_goes_through_the_same_rules_as_the_menu()
    {
        using var rig = new DirectorRig();
        var actions = ActionsOf(rig);
        Assert.False(actions.StartWithWindowsEnabled);
        Assert.True(actions.SetStartWithWindows(true));
        Assert.True(actions.StartWithWindowsEnabled);
        Assert.True(rig.Platform.Startup.Enabled);
        rig.Platform.Startup.Refuse = true;
        Assert.False(actions.SetStartWithWindows(false));
        Assert.True(actions.StartWithWindowsEnabled, "Windows said no, so the answer is still yes.");
    }
}

/// <summary>
/// The wood of the drawer, the shelf and the Control Panel is made in advance so that the first opening is quick. It is a courtesy: it never gets in the way of the
/// person, never shows anything, and is not done at all on a computer that is already struggling.
/// </summary>
public class DeskDirectorWarmUpTests
{
    private static DeskSettings Medium(DeskSettings s) => s with { Performance = s.Performance with { Quality = QualityMode.Medium } };

    private static PanelId[] Made(DirectorRig rig) => rig.Spies.Select(s => s.Id).ToArray();

    [Fact]
    public void The_wood_is_made_a_few_seconds_after_start_one_panel_at_a_time()
    {
        using var rig = new DirectorRig(settings: Medium, warmUp: true);
        var clock = rig.Platform.Scheduler;
        clock.Advance(2999);
        Assert.Empty(rig.Spies);                                   // the person is not made to wait for it
        clock.Advance(1);
        Assert.Equal(new[] { PanelId.Drawer }, Made(rig));
        clock.Advance(399);
        Assert.Equal(1, rig.Spies.Count);                          // one at a time, with a pause between
        clock.Advance(1);
        Assert.Equal(new[] { PanelId.Drawer, PanelId.Bookshelf }, Made(rig));
        clock.Advance(400);
        Assert.Equal(new[] { PanelId.Drawer, PanelId.Bookshelf, PanelId.Post }, Made(rig));
        clock.Advance(400);
        Assert.Equal(new[] { PanelId.Drawer, PanelId.Bookshelf, PanelId.Post, PanelId.Control }, Made(rig));
        clock.Advance(60_000);
        Assert.Equal(4, rig.Spies.Count);                          // and never again
    }

    [Fact]
    public void Each_panel_is_painted_once_and_let_go_and_nothing_is_ever_shown_or_opened()
    {
        using var rig = new DirectorRig(settings: Medium, warmUp: true);
        rig.Platform.Scheduler.Advance(10_000);
        Assert.Equal(4, rig.Spies.Count);
        Assert.All(rig.Spies, s =>
        {
            Assert.Equal(1, s.Paints);
            Assert.Equal(0, s.Openings);
            Assert.Equal(1, s.Disposals);
        });
        Assert.Empty(rig.PanelLayers);
        Assert.Empty(rig.Platform.Sound.Played);
        Assert.Empty(rig.Director.PostBox.Letters);
        Assert.False(rig.Director.Panels.IsOpen);
    }

    [Theory]
    [InlineData(QualityMode.Compatibility)]
    [InlineData(QualityMode.Low)]
    public void A_computer_that_is_already_struggling_is_not_given_the_extra_work(QualityMode mode)
    {
        using var rig = new DirectorRig(settings: s => s with { Performance = s.Performance with { Quality = mode } }, warmUp: true);
        rig.Platform.Scheduler.Advance(60_000);
        Assert.Empty(rig.Spies);
    }

    [Fact]
    public void Nothing_is_made_in_advance_unless_it_was_asked_for()
    {
        using var rig = new DirectorRig(settings: Medium);
        rig.Platform.Scheduler.Advance(60_000);
        Assert.Empty(rig.Spies);
    }

    [Fact]
    public void While_a_panel_is_open_the_warm_up_waits_and_carries_on_when_it_is_put_away()
    {
        using var rig = new DirectorRig(settings: Medium, warmUp: true);
        rig.Director.Execute(DeskCommand.ToggleMemo);
        Assert.Equal(new[] { PanelId.Memo }, Made(rig));
        var clock = rig.Platform.Scheduler;
        clock.Advance(3000);
        clock.Advance(20_000);
        Assert.Equal(new[] { PanelId.Memo }, Made(rig));           // the person is using the desk; nothing else is made
        Assert.True(rig.Director.Panels.IsOpen);

        rig.Director.Execute(DeskCommand.ToggleMemo);
        Assert.False(rig.Director.Panels.IsOpen);
        clock.Advance(1999);
        Assert.Equal(new[] { PanelId.Memo }, Made(rig));           // it looks again every couple of seconds, not at once
        clock.Advance(1);
        Assert.Equal(new[] { PanelId.Memo, PanelId.Drawer }, Made(rig));
        clock.Advance(1200);
        Assert.Equal(new[] { PanelId.Memo, PanelId.Drawer, PanelId.Bookshelf, PanelId.Post, PanelId.Control }, Made(rig));
    }

    [Fact]
    public void A_panel_opened_in_the_middle_of_the_warm_up_stops_it_until_it_is_put_away()
    {
        using var rig = new DirectorRig(settings: Medium, warmUp: true);
        var clock = rig.Platform.Scheduler;
        clock.Advance(3000);
        Assert.Equal(new[] { PanelId.Drawer }, Made(rig));
        rig.Director.Execute(DeskCommand.ToggleCalendar);          // the person opens something in the pause
        clock.Advance(10_000);
        Assert.Equal(new[] { PanelId.Drawer, PanelId.Calendar }, Made(rig));
        rig.Director.Execute(DeskCommand.ToggleCalendar);
        clock.Advance(10_000);
        Assert.Equal(new[] { PanelId.Drawer, PanelId.Calendar, PanelId.Bookshelf, PanelId.Post, PanelId.Control }, Made(rig));
    }

    [Fact]
    public void Quitting_ends_the_warm_up()
    {
        using var rig = new DirectorRig(settings: Medium, warmUp: true);
        rig.Platform.Scheduler.Advance(3000);
        Assert.Equal(1, rig.Spies.Count);
        rig.Director.Quit();
        rig.Platform.Scheduler.Advance(60_000);
        Assert.Equal(new[] { PanelId.Drawer }, Made(rig));
    }

    [Fact]
    public void A_desk_that_has_been_let_go_before_the_warm_up_begins_makes_nothing()
    {
        using var rig = new DirectorRig(settings: Medium, warmUp: true);
        rig.Platform.Scheduler.Advance(2000);
        rig.Director.Dispose();
        rig.Platform.Scheduler.Advance(60_000);
        Assert.Empty(rig.Spies);
    }

    [Fact]
    public void The_wood_is_made_for_the_main_screen_at_the_size_its_pixels_need()
    {
        using var rig = new DirectorRig(screens: 2, settings: Medium, warmUp: true, before: r =>
        {
            var list = r.Platform.Windows.MonitorList;
            list[0] = list[0] with { Dpi = 144 };       // the main screen is sharper than the second one
            list[1] = list[1] with { Dpi = 192 };
        });
        rig.Platform.Scheduler.Advance(10_000);
        Assert.Equal(4, rig.Spies.Count);
        // the screen is 480 x 300 with 20 taken by the taskbar, so the panel is made to fit the 280 that are left
        Assert.All(rig.Spies, s => Assert.Equal(new[] { (new SizeI(400, 280), 1.5f) }, s.Resizes.ToArray()));
    }
}
