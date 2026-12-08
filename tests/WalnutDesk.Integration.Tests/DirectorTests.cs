using WalnutDesk.Components.Panels;
using WalnutDesk.Components.Ui;
using WalnutDesk.Core.Data;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Input;
using WalnutDesk.Core.Windows;
using WalnutDesk.Desktop.Desk;
using WalnutDesk.Desktop.Recovery;
using WalnutDesk.Desktop.Startup;
using WalnutDesk.Settings;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Integration.Tests;

/// <summary>Starting the desk: what shows, where the keyboard goes, and what is left alone.</summary>
public class DeskDirectorStartTests
{
    [Fact]
    public void Starting_puts_the_desk_in_front_on_every_screen_and_the_keyboard_on_the_main_one()
    {
        using var rig = new DirectorRig(screens: 2);
        Assert.Equal(DeskPresence.Forward, rig.Director.Presence);
        Assert.Equal(2, rig.Desks.Count());
        Assert.All(rig.Desks, d => Assert.True(d.IsVisible, "Every screen has its desk."));
        Assert.True(rig.Desk(1).HasFocus, "The keyboard is on the desk of the main screen.");
        Assert.False(rig.Desk(2).HasFocus);
        Assert.Equal(2, rig.Director.Surfaces.Count);
    }

    [Fact]
    public void Starting_at_sign_in_leaves_the_desk_behind_the_windows_and_does_not_take_the_keyboard()
    {
        var plan = new StartPlan(StartMode.Run, DeskCommand.None, false, null, null) { AtSignIn = true };
        using var rig = new DirectorRig(plan: plan);
        Assert.Equal(DeskPresence.Behind, rig.Director.Presence);
        Assert.True(rig.Desk().IsVisible);
        Assert.False(rig.Desk().HasFocus);
        Assert.Equal(ZPlacement.Bottom, rig.Desk().Z);
        Assert.DoesNotContain(rig.Commands, c => c.StartsWith("activate", StringComparison.Ordinal));
    }

    [Fact]
    public void Starting_hidden_puts_the_desk_away_but_keeps_the_icon_and_the_shortcuts()
    {
        var plan = new StartPlan(StartMode.Run, DeskCommand.None, true, null, null);
        using var rig = new DirectorRig(plan: plan);
        Assert.Equal(DeskPresence.Away, rig.Director.Presence);
        Assert.All(rig.Desks, d => Assert.False(d.IsVisible, "No desk is shown."));
        Assert.True(rig.Platform.Tray.Visible, "The icon is the way back.");
        Assert.Equal(5, rig.Platform.Hotkeys.Registered.Count);
        Assert.Equal("Show the desk", rig.Platform.Tray.Item(TrayCommand.Show)!.Text);
        Assert.False(rig.Platform.Tray.Item(TrayCommand.Hide)!.Enabled);
    }

    [Fact]
    public void The_setting_to_start_hidden_does_the_same_as_the_command_line()
    {
        using var rig = new DirectorRig(settings: s => s with { Startup = s.Startup with { StartHidden = true } });
        Assert.Equal(DeskPresence.Away, rig.Director.Presence);
        Assert.All(rig.Desks, d => Assert.False(d.IsVisible));
    }

    [Fact]
    public void The_welcome_page_opens_once_when_setup_has_not_been_done_and_not_otherwise()
    {
        using (var first = new DirectorRig(firstRunDone: false))
        {
            Assert.Null(first.SpyFor(PanelId.FirstRun));
            first.Settle(600);
            Assert.NotNull(first.SpyFor(PanelId.FirstRun));
            Assert.Equal(PanelId.FirstRun, first.Director.Panels.Current);
        }

        using var later = new DirectorRig(firstRunDone: true);
        later.Settle(2000);
        Assert.Null(later.SpyFor(PanelId.FirstRun));
        Assert.False(later.Director.Panels.IsOpen);
    }

    [Fact]
    public void A_command_from_the_command_line_is_carried_out_once_the_desk_is_up()
    {
        var plan = new StartPlan(StartMode.Run, DeskCommand.OpenSettings, false, null, null);
        using var rig = new DirectorRig(plan: plan);
        Assert.Equal(PanelId.Settings, rig.Director.Panels.Current);
        Assert.NotNull(rig.SpyFor(PanelId.Settings));
    }

    [Fact]
    public void Starting_never_adds_the_desk_to_the_start_up_programs_by_itself()
    {
        using var rig = new DirectorRig();
        rig.Settle(5000);
        Assert.False(rig.Platform.Startup.Enabled);
        Assert.Equal(0, rig.Platform.Startup.Writes);
    }

    [Fact]
    public void The_start_up_setting_follows_what_windows_says_and_never_writes_the_list()
    {
        using (var on = new DirectorRig(settings: s => s with { Startup = s.Startup with { StartWithWindows = true } }))
        {
            Assert.False(on.Director.Settings.Current.Startup.StartWithWindows, "Windows has no entry, so the wish is withdrawn.");
            Assert.Equal(0, on.Platform.Startup.Writes);
        }

        using var off = new DirectorRig(before: r => r.Platform.Startup.Enabled = true);
        Assert.True(off.Director.Settings.Current.Startup.StartWithWindows, "The person added it in Windows' own list, so the setting agrees.");
        Assert.Equal(0, off.Platform.Startup.Writes);
    }

    [Fact]
    public void Starting_marks_the_run_as_not_yet_finished_in_the_journal_and_quitting_marks_it_finished()
    {
        using var rig = new DirectorRig();
        var during = RecoveryJournal.TryRead(rig.Paths.RecoveryJournalFile);
        Assert.NotNull(during);
        Assert.False(during!.CleanExit, "A run that is still going has not ended cleanly.");
        Assert.True(during.DeskVisible);

        rig.Director.Quit();
        var after = RecoveryJournal.TryRead(rig.Paths.RecoveryJournalFile);
        Assert.True(after!.CleanExit);
        Assert.True(rig.Platform.QuitRequested);
        Assert.Equal(0, rig.Platform.ExitCode);
    }

    [Fact]
    public void A_damaged_settings_file_is_reported_in_the_post_box_and_the_desk_still_starts()
    {
        using var rig = new DirectorRig(firstRunDone: true, before: r => File.WriteAllText(r.Paths.SettingsFile, "{ this is not settings"));
        Assert.Equal(DeskPresence.Forward, rig.Director.Presence);
        Assert.True(rig.Director.SettingsReport.FileUnreadable);
        Assert.Equal(1, rig.LettersTitled("settings file could not be read"));
    }

    [Fact]
    public void A_damaged_data_file_is_reported_and_replaced_by_an_empty_one()
    {
        using var rig = new DirectorRig(before: r => File.WriteAllText(r.Paths.DrawerFile, "garbage that is not json"));
        Assert.Equal(1, rig.LettersTitled("pinned programs file was damaged"));
        Assert.Empty(rig.Director.Drawer.Pinned);
    }

    [Fact]
    public void An_idle_desk_wakes_up_about_once_a_second_and_never_at_a_frame_rate()
    {
        using var rig = new DirectorRig();
        rig.Director.Execute(DeskCommand.ToggleDesk);   // behind the windows, nothing moving
        rig.Settle(100);
        var timers = rig.Platform.Scheduler.PendingTimers;
        Assert.True(timers < 12, $"An idle desk keeps only a few timers ({timers}).");
        Assert.False(rig.Director.Animator.IsAnimating);
        rig.Platform.Scheduler.Advance(10_000);
        Assert.True(rig.Platform.Scheduler.PendingTimers <= timers, "Time passing does not make the desk ask for more and more wake-ups.");
    }
}

/// <summary>Putting the desk in front of the windows, behind them, or away; and who has the keyboard at each step.</summary>
public class DeskDirectorPresenceTests
{
    [Fact]
    public void Toggling_the_desk_moves_it_between_in_front_and_behind_the_windows()
    {
        using var rig = new DirectorRig();
        Assert.Equal(ZPlacement.Top, rig.Desk().Z);
        rig.Director.Execute(DeskCommand.ToggleDesk);
        Assert.Equal(DeskPresence.Behind, rig.Director.Presence);
        Assert.Equal(ZPlacement.Bottom, rig.Desk().Z);
        Assert.True(rig.Desk().IsVisible, "Behind the windows the room still shows where no window is.");
        rig.Director.Execute(DeskCommand.ToggleDesk);
        Assert.Equal(DeskPresence.Forward, rig.Director.Presence);
        Assert.Equal(ZPlacement.Top, rig.Desk().Z);
        Assert.True(rig.Desk().HasFocus);
    }

    [Fact]
    public void Putting_the_desk_away_hides_the_desk_and_the_paper_and_showing_it_brings_them_back()
    {
        using var rig = new DirectorRig(before: r => r.Window("Notes"));
        rig.Director.Execute(DeskCommand.ToggleDesk);
        rig.Settle();
        Assert.Equal(1, rig.ShownPapers.Count());

        rig.Director.Execute(DeskCommand.HideDesk);
        rig.Settle();
        Assert.Equal(DeskPresence.Away, rig.Director.Presence);
        Assert.All(rig.Desks, d => Assert.False(d.IsVisible));
        Assert.Equal(0, rig.ShownPapers.Count());
        Assert.True(rig.Platform.Tray.Visible, "The way back stays.");

        rig.Director.Execute(DeskCommand.ShowDesk);
        Assert.Equal(DeskPresence.Forward, rig.Director.Presence);
        Assert.All(rig.Desks, d => Assert.True(d.IsVisible));
    }

    [Fact]
    public void The_window_that_had_the_keyboard_gets_it_back_when_the_desk_goes_behind()
    {
        nint notes = 0;
        using var rig = new DirectorRig(before: r => notes = r.Window("Notes"));
        rig.Platform.Windows.Commands.Clear();
        rig.Director.Execute(DeskCommand.ToggleDesk);
        Assert.Contains(DirectorRig.Activated(notes), rig.Commands);
    }

    [Fact]
    public void A_window_that_was_minimised_meanwhile_is_not_pulled_back_by_the_desk()
    {
        nint notes = 0;
        using var rig = new DirectorRig(before: r => notes = r.Window("Notes"));
        rig.Platform.Windows.Minimize(notes);
        rig.Platform.Windows.Commands.Clear();
        rig.Director.Execute(DeskCommand.ToggleDesk);
        Assert.DoesNotContain(DirectorRig.Activated(notes), rig.Commands);
    }

    [Fact]
    public void Choosing_another_window_puts_the_desk_behind_without_taking_the_keyboard_back()
    {
        nint a = 0, b = 0;
        using var rig = new DirectorRig(before: r => { a = r.Window("A"); b = r.Window("B"); });
        rig.Platform.Windows.Commands.Clear();

        // the person picks A in the taskbar: Windows gives it the keyboard and the desk loses it
        Assert.True(rig.Desk().HasFocus);
        rig.Platform.Windows.Activate(a);
        Assert.False(rig.Desk().HasFocus);
        rig.Settle(150);

        Assert.Equal(DeskPresence.Behind, rig.Director.Presence);
        Assert.Equal(ZPlacement.Bottom, rig.Desk().Z);
        Assert.DoesNotContain(DirectorRig.Activated(b), rig.Commands);
        Assert.Equal(a, rig.Platform.Windows.Foreground);
    }

    [Fact]
    public void Losing_the_keyboard_to_a_panel_does_not_put_the_desk_away()
    {
        using var rig = new DirectorRig();
        rig.Director.Execute(DeskCommand.ToggleDrawer);
        Assert.Equal(PanelId.Drawer, rig.Director.Panels.Current);
        Assert.False(rig.Desk().HasFocus, "The panel has the keyboard now.");
        rig.Settle(300);
        Assert.Equal(DeskPresence.Forward, rig.Director.Presence);
    }

    [Fact]
    public void Losing_the_keyboard_for_a_moment_is_forgiven_when_it_comes_back()
    {
        using var rig = new DirectorRig(before: r => r.Window("Notes"));
        rig.Desk().SendFocusLost();
        rig.Settle(40);
        rig.Desk().Focus();
        rig.Settle(400);
        Assert.Equal(DeskPresence.Forward, rig.Director.Presence);
    }

    [Fact]
    public void The_escape_key_on_the_desk_puts_it_behind_the_windows()
    {
        using var rig = new DirectorRig();
        rig.Desk().SendKey(Keys.Escape);
        Assert.Equal(DeskPresence.Behind, rig.Director.Presence);
    }

    [Fact]
    public void The_desk_coming_forward_closes_an_open_panel()
    {
        using var rig = new DirectorRig();
        rig.Director.Execute(DeskCommand.ToggleDesk);
        rig.Director.Execute(DeskCommand.ToggleMemo);
        Assert.Equal(PanelId.Memo, rig.Director.Panels.Current);
        rig.Director.Execute(DeskCommand.ShowDesk);
        Assert.False(rig.Director.Panels.IsOpen);
    }

    [Fact]
    public void Closing_a_panel_gives_the_keyboard_back_to_the_desk()
    {
        using var rig = new DirectorRig();
        rig.Director.Execute(DeskCommand.ToggleMemo);
        Assert.True(rig.Director.Panels.IsOpen);
        rig.Director.Execute(DeskCommand.ToggleMemo);
        rig.Settle();
        Assert.False(rig.Director.Panels.IsOpen);
        Assert.True(rig.Desk().HasFocus);
    }

    [Fact]
    public void A_screen_that_is_plugged_in_gets_a_desk_and_one_that_is_unplugged_loses_it()
    {
        using var rig = new DirectorRig();
        Assert.Equal(1, rig.Desks.Count());

        var wide = new RectI(DirectorRig.Small.Width, 0, DirectorRig.Small.Width, DirectorRig.Small.Height);
        rig.Platform.Windows.MonitorList.Add(new MonitorInfo(2, "DISPLAY2", wide, new RectI(wide.X, wide.Y, wide.Width, wide.Height - 20), 96, false));
        rig.Platform.RaiseDisplayChanged();
        Assert.Equal(2, rig.Desks.Count());
        Assert.All(rig.Desks, d => Assert.True(d.IsVisible));

        rig.Platform.Windows.MonitorList.RemoveAt(1);
        rig.Platform.RaiseDisplayChanged();
        Assert.Equal(1, rig.Platform.Overlays.Alive.Count(o => o.Role == OverlayRole.Desk));
        Assert.Equal(1, rig.Director.Surfaces.Count);
    }

    [Fact]
    public void A_screen_that_changes_size_gets_a_desk_of_the_new_size()
    {
        using var rig = new DirectorRig();
        rig.Platform.Windows.MonitorList[0] = new MonitorInfo(1, "DISPLAY1", new RectI(0, 0, 640, 400), new RectI(0, 0, 640, 380), 96, true);
        rig.Platform.RaiseDisplayChanged();
        Assert.Equal(640, rig.Desk().Bounds.Width);
        Assert.Equal(380, rig.Desk().Bounds.Height);   // the desk covers the work area: the taskbar stays where it is
    }

    [Fact]
    public void Restarting_the_shell_puts_the_desk_back_in_place()
    {
        using var rig = new DirectorRig(before: r => r.Window("Notes"));
        rig.Director.Execute(DeskCommand.ToggleDesk);
        rig.Platform.Tray.Hide();
        Assert.False(rig.Platform.Tray.Visible);
        rig.Platform.RaiseShellRestarted();
        Assert.True(rig.Platform.Tray.Visible, "The icon is put back when Explorer restarts.");
        Assert.Equal(DeskPresence.Behind, rig.Director.Presence);
        Assert.Equal(ZPlacement.Bottom, rig.Desk().Z);
    }

    [Fact]
    public void Locking_the_screen_hides_a_letter_and_unlocking_carries_on_where_it_was()
    {
        using var rig = new DirectorRig();
        rig.Director.PostBox.Add("Test", "Hello", "A short note.", LetterKind.Info, null);
        Assert.True(rig.Director.Slips.IsShowing);
        rig.Platform.RaiseSession(SessionChange.Locked);
        Assert.False(rig.Director.Slips.IsShowing, "Nothing is shown on a locked screen.");
        rig.Platform.RaiseSession(SessionChange.Unlocked);
        Assert.Equal(DeskPresence.Forward, rig.Director.Presence);
    }

    [Fact]
    public void Ending_the_session_writes_out_the_post_and_marks_the_run_as_finished()
    {
        using var rig = new DirectorRig();
        rig.Director.PostBox.Add("Test", "Please keep me", "This letter must survive a sign-out.", LetterKind.Info, null);
        rig.Platform.RaiseSession(SessionChange.Ending);
        Assert.Contains("Please keep me", File.ReadAllText(rig.Paths.PostFile));
        Assert.True(RecoveryJournal.TryRead(rig.Paths.RecoveryJournalFile)!.CleanExit);
    }

    [Fact]
    public void Going_to_sleep_writes_out_the_person_s_things()
    {
        using var rig = new DirectorRig();
        rig.Director.PostBox.Add("Test", "Before sleep", "Written before the computer slept.", LetterKind.Info, null);
        rig.Platform.RaiseSession(SessionChange.Suspending);
        Assert.Contains("Before sleep", File.ReadAllText(rig.Paths.PostFile));
    }
}

/// <summary>The sheets of paper: folded windows become cards on the desk and come back from there.</summary>
public class DeskDirectorFoldedTests
{
    [Fact]
    public void A_folded_window_is_a_card_on_every_desk_and_clicking_the_card_unfolds_it_and_steps_aside()
    {
        nint notes = 0;
        using var rig = new DirectorRig(size: DirectorRig.Large, screens: 2, before: r => notes = r.Window("Budget"));
        rig.DrawRooms();
        Assert.Empty(rig.Surface(1).Cards);

        Assert.True(rig.Director.Shell.Fold(notes).IsOk);
        rig.Settle();
        Assert.True(rig.Platform.Windows.Query(notes)!.IsMinimized);
        Assert.Equal(1, rig.Surface(1).Cards.Count);
        Assert.Equal(1, rig.Surface(2).Cards.Count);

        var card = rig.Surface(1).Cards[0];
        rig.Desk(1).Click((int)card.Center.X, (int)card.Center.Y);
        rig.Settle();
        Assert.False(rig.Platform.Windows.Query(notes)!.IsMinimized, "The window is unfolded.");
        Assert.Equal(DeskPresence.Behind, rig.Director.Presence);
        Assert.Equal(notes, rig.Platform.Windows.Foreground);
        Assert.Empty(rig.Surface(1).Cards);
    }

    [Fact]
    public void A_folded_window_whose_program_refuses_gets_a_letter_that_says_why()
    {
        nint admin = 0;
        using var rig = new DirectorRig(size: DirectorRig.Large, before: r => admin = r.Window("Admin tool"));
        rig.DrawRooms();
        Assert.True(rig.Director.Shell.Fold(admin).IsOk);
        rig.Settle();
        rig.Platform.Windows.Refusing.Add(admin);

        var card = rig.Surface(1).Cards[0];
        rig.Desk().Click((int)card.Center.X, (int)card.Center.Y);
        rig.Settle();
        Assert.Equal(1, rig.LettersTitled("would not unfold"));
        Assert.Contains("rights", rig.LetterTitled("would not unfold")!.Body);
    }

    [Fact]
    public void A_folded_window_that_closed_meanwhile_just_disappears_from_the_desk()
    {
        nint gone = 0;
        using var rig = new DirectorRig(size: DirectorRig.Large, before: r => gone = r.Window("Short lived"));
        rig.DrawRooms();
        rig.Director.Shell.Fold(gone);
        rig.Settle();
        Assert.Equal(1, rig.Surface().Cards.Count);
        rig.Platform.Windows.Remove(gone);
        rig.Settle();
        Assert.Empty(rig.Surface().Cards);
        Assert.Equal(0, rig.LettersTitled("would not unfold"));
    }

    [Fact]
    public void The_tray_menu_offers_to_unfold_everything_only_when_something_is_folded()
    {
        nint notes = 0;
        using var rig = new DirectorRig(before: r => notes = r.Window("Notes"));
        Assert.False(rig.Platform.Tray.Item(TrayCommand.RestoreWindows)!.Enabled);
        rig.Director.Shell.Fold(notes);
        rig.Settle();
        Assert.True(rig.Platform.Tray.Item(TrayCommand.RestoreWindows)!.Enabled);
        Assert.True(rig.Platform.Tray.Choose(TrayCommand.RestoreWindows));
        Assert.False(rig.Platform.Windows.Query(notes)!.IsMinimized);
        Assert.False(rig.Platform.Tray.Item(TrayCommand.RestoreWindows)!.Enabled);
    }

    [Fact]
    public void A_program_that_gets_no_paper_by_the_person_s_choice_is_left_alone()
    {
        nint game = 0;
        using var rig = new DirectorRig(before: r =>
        {
            r.Platform.Windows.ProcessNames[200] = "game.exe";
            game = r.Window("A game", processId: 200);
            r.Window("Notes", processId: 100);
        });
        rig.Director.Execute(DeskCommand.ToggleDesk);
        rig.Settle();
        Assert.Equal(2, rig.Director.Registry.Count);

        rig.Director.Settings.Update(s => s with { Paper = s.Paper with { ExcludedPrograms = new List<string> { "Game" } } });
        rig.Settle();
        Assert.Equal(1, rig.Director.Registry.Count);
        Assert.Null(rig.Director.Registry.Get(game));
        Assert.Equal(1, rig.ShownPapers.Count());

        rig.Director.Settings.Update(s => s with { Paper = s.Paper with { ExcludedPrograms = new List<string>() } });
        rig.Settle();
        Assert.Equal(2, rig.Director.Registry.Count);
    }
}
