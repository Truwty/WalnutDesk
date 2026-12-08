using System.Globalization;
using System.Numerics;
using WalnutDesk.Components.Panels;
using WalnutDesk.Core;
using WalnutDesk.Core.Animation;
using WalnutDesk.Core.Data;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Input;
using WalnutDesk.Core.Quality;
using WalnutDesk.Core.Windows;
using WalnutDesk.Desktop.Desk;
using WalnutDesk.Desktop.Paper;
using WalnutDesk.Desktop.Room;
using WalnutDesk.Settings;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Integration.Tests;

/// <summary>The key chords of the five pieces of furniture, registered with Windows: what is accepted, what is refused, and what is given back.</summary>
public class ShortcutBindingsTests
{
    private static ShortcutBindings Make(FakeHotkeys keys) => new(keys);

    [Fact]
    public void The_standard_settings_register_five_chords_that_are_all_ready()
    {
        var keys = new FakeHotkeys();
        using var bindings = Make(keys);
        var status = bindings.Apply(new HotkeySettings());
        Assert.Equal(5, status.Count);
        Assert.All(status, s => Assert.True(s.IsReady, s.Value));
        Assert.Equal(5, keys.Registered.Count);
        Assert.Equal(5, keys.Registered.Keys.Distinct().Count());
        Assert.Equal("Ctrl+Alt+D", bindings.ReadyChord(ShortcutSlot.Drawer));
        Assert.Equal("Ctrl+Alt+M", bindings.ReadyChord(ShortcutSlot.Memo));
    }

    [Fact]
    public void Pressing_a_chord_says_which_piece_of_furniture_it_is_for()
    {
        var keys = new FakeHotkeys();
        using var bindings = Make(keys);
        var pressed = new List<ShortcutSlot>();
        bindings.Pressed += pressed.Add;
        bindings.Apply(new HotkeySettings());
        keys.Press("Ctrl+Alt+A");
        keys.Press("Ctrl+Alt+C");
        Assert.Equal(new[] { ShortcutSlot.Bookshelf, ShortcutSlot.ControlPanel }, pressed.ToArray());
    }

    [Fact]
    public void Applying_again_takes_back_what_was_registered_before()
    {
        var keys = new FakeHotkeys();
        using var bindings = Make(keys);
        bindings.Apply(new HotkeySettings());
        bindings.Apply(new HotkeySettings { Drawer = "Ctrl+Alt+J" });
        Assert.Equal(5, keys.Registered.Count);
        Assert.Equal(5, keys.Unregistrations);
        Assert.Contains(Hotkey.Parse("Ctrl+Alt+J"), keys.Registered.Values);
        Assert.DoesNotContain(Hotkey.Parse("Ctrl+Alt+D"), keys.Registered.Values);
    }

    [Fact]
    public void Switched_off_registers_nothing_and_says_so()
    {
        var keys = new FakeHotkeys();
        using var bindings = Make(keys);
        var status = bindings.Apply(new HotkeySettings { Enabled = false });
        Assert.Empty(keys.Registered);
        Assert.All(status, s => Assert.Equal(ShortcutState.Off, s.State));
        Assert.Null(bindings.ReadyChord(ShortcutSlot.Drawer));
    }

    [Fact]
    public void A_text_that_is_not_a_chord_is_refused_with_a_reason_and_nothing_is_registered_for_it()
    {
        var keys = new FakeHotkeys();
        using var bindings = Make(keys);
        var status = bindings.Apply(new HotkeySettings { Drawer = "banana" });
        var drawer = status.Single(s => s.Slot == ShortcutSlot.Drawer);
        Assert.Equal(ShortcutState.Refused, drawer.State);
        Assert.Contains("not a key chord", drawer.Detail);
        Assert.Equal(4, keys.Registered.Count);
    }

    [Fact]
    public void A_chord_that_would_take_over_ordinary_typing_is_refused_with_the_rule_that_says_why()
    {
        var keys = new FakeHotkeys();
        using var bindings = Make(keys);
        var status = bindings.Apply(new HotkeySettings { Drawer = "Ctrl+D", Bookshelf = "Ctrl+C", PostBox = "Alt+F4" });
        foreach (var slot in new[] { ShortcutSlot.Drawer, ShortcutSlot.Bookshelf, ShortcutSlot.PostBox })
        {
            var s = status.Single(x => x.Slot == slot);
            Assert.Equal(ShortcutState.Refused, s.State);
            Assert.False(string.IsNullOrWhiteSpace(s.Detail));
        }
        Assert.Equal(2, keys.Registered.Count);
    }

    [Fact]
    public void Two_pieces_of_furniture_cannot_share_a_chord_the_first_one_keeps_it()
    {
        var keys = new FakeHotkeys();
        using var bindings = Make(keys);
        var status = bindings.Apply(new HotkeySettings { Bookshelf = "Ctrl+Alt+D" });
        Assert.Equal(ShortcutState.Ready, status.Single(s => s.Slot == ShortcutSlot.Drawer).State);
        var shelf = status.Single(s => s.Slot == ShortcutSlot.Bookshelf);
        Assert.Equal(ShortcutState.Refused, shelf.State);
        Assert.Contains("drawer", shelf.Detail);
        Assert.Equal(4, keys.Registered.Count);
    }

    [Fact]
    public void A_chord_another_program_holds_is_taken_not_registered_and_left_alone()
    {
        var keys = new FakeHotkeys();
        keys.Taken.Add(Hotkey.Parse("Ctrl+Alt+N"));
        using var bindings = Make(keys);
        var status = bindings.Apply(new HotkeySettings());
        var post = status.Single(s => s.Slot == ShortcutSlot.PostBox);
        Assert.Equal(ShortcutState.Taken, post.State);
        Assert.Contains("another program", post.Detail);
        Assert.Null(bindings.ReadyChord(ShortcutSlot.PostBox));
        Assert.Equal(4, keys.Registered.Count);
    }

    [Fact]
    public void A_chord_windows_fails_on_for_another_reason_is_failed()
    {
        var keys = new FakeHotkeys();
        keys.Broken.Add(Hotkey.Parse("Ctrl+Alt+C"));
        using var bindings = Make(keys);
        Assert.Equal(ShortcutState.Failed, bindings.Apply(new HotkeySettings()).Single(s => s.Slot == ShortcutSlot.ControlPanel).State);
    }

    private sealed class ThrowingHotkeys : IHotkeyService
    {
        public Hotkey Bad { get; init; }
        public int Registered { get; private set; }
        public HotkeyResult Register(int id, Hotkey hotkey)
        {
            if (hotkey == Bad) throw new InvalidOperationException("The service broke.");
            Registered++;
            return new HotkeyResult(HotkeyOutcome.Registered);
        }
        public void Unregister(int id) { }
        public event Action<int>? Pressed { add { } remove { } }
        public void Dispose() { }
    }

    [Fact]
    public void A_service_that_throws_for_one_chord_fails_that_one_and_the_others_still_work()
    {
        var service = new ThrowingHotkeys { Bad = Hotkey.Parse("Ctrl+Alt+A") };
        using var bindings = new ShortcutBindings(service);
        var status = bindings.Apply(new HotkeySettings());
        Assert.Equal(ShortcutState.Failed, status.Single(s => s.Slot == ShortcutSlot.Bookshelf).State);
        Assert.Equal(4, service.Registered);
    }

    [Fact]
    public void Disposing_gives_every_chord_back_and_later_presses_are_ignored()
    {
        var keys = new FakeHotkeys();
        var bindings = Make(keys);
        var pressed = 0;
        bindings.Pressed += _ => pressed++;
        bindings.Apply(new HotkeySettings());
        bindings.Dispose();
        Assert.Empty(keys.Registered);
        Assert.False(keys.Press("Ctrl+Alt+D"));
        Assert.Equal(0, pressed);
        bindings.Apply(new HotkeySettings());     // after the end it does nothing
        Assert.Empty(keys.Registered);
    }

    [Fact]
    public void Every_slot_has_a_name_and_a_command()
    {
        foreach (var slot in Enum.GetValues<ShortcutSlot>())
        {
            Assert.False(string.IsNullOrWhiteSpace(ShortcutBindings.Label(slot)));
            Assert.True(ShortcutBindings.CommandFor(slot) != DeskCommand.None, slot + " has a command.");
        }
        Assert.Equal(5, Enum.GetValues<ShortcutSlot>().Length);
    }

    [Fact]
    public void A_status_reads_as_a_line_for_the_diagnostics_page()
    {
        var keys = new FakeHotkeys();
        using var bindings = Make(keys);
        var drawer = bindings.Apply(new HotkeySettings()).Single(s => s.Slot == ShortcutSlot.Drawer);
        Assert.Equal("Shortcut Ctrl+Alt+D", drawer.Name);
        Assert.Equal("Drawer: ready.", drawer.Value);
        var none = new ShortcutStatus(ShortcutSlot.Memo, "", ShortcutState.Refused, "not used.");
        Assert.Equal("Shortcut (none)", none.Name);
    }
}

/// <summary>The menu of the icon in the notification area.</summary>
public class TrayMenusTests
{
    private static TrayMenuState State(DeskPresence presence = DeskPresence.Forward, int unread = 0, bool canRestore = false, bool startWithWindows = false,
                                       Func<ShortcutSlot, string?>? chord = null) =>
        new(presence, unread, canRestore, startWithWindows, chord ?? (_ => null));

    private static TrayMenuItem Item(IReadOnlyList<TrayMenuItem> menu, TrayCommand command) => menu.Single(i => !i.Separator && i.Command == command);

    [Fact]
    public void The_menu_has_every_entry_in_the_order_a_person_would_look_for_them()
    {
        var menu = TrayMenus.Build(State());
        var order = menu.Select(i => i.Separator ? (TrayCommand?)null : i.Command).ToArray();
        var expected = new TrayCommand?[]
        {
            TrayCommand.Show, TrayCommand.Hide, null, TrayCommand.Drawer, TrayCommand.Bookshelf, TrayCommand.PostBox, TrayCommand.ControlPanel, TrayCommand.Calendar,
            TrayCommand.Memo, null, TrayCommand.RestoreWindows, TrayCommand.Settings, TrayCommand.StartWithWindows, null, TrayCommand.Quit,
        };
        Assert.Equal(expected, order);
    }

    [Fact]
    public void The_first_entry_says_what_it_will_do_from_where_the_desk_is()
    {
        Assert.Equal("Show the desk", Item(TrayMenus.Build(State(DeskPresence.Away)), TrayCommand.Show).Text);
        Assert.Equal("Bring the desk forward", Item(TrayMenus.Build(State(DeskPresence.Behind)), TrayCommand.Show).Text);
        Assert.Equal("Put the desk behind my windows", Item(TrayMenus.Build(State(DeskPresence.Forward)), TrayCommand.Show).Text);
    }

    [Fact]
    public void Putting_the_desk_away_is_only_offered_when_it_is_not_away_already()
    {
        Assert.False(Item(TrayMenus.Build(State(DeskPresence.Away)), TrayCommand.Hide).Enabled);
        Assert.True(Item(TrayMenus.Build(State(DeskPresence.Behind)), TrayCommand.Hide).Enabled);
        Assert.True(Item(TrayMenus.Build(State(DeskPresence.Forward)), TrayCommand.Hide).Enabled);
    }

    [Fact]
    public void Unread_letters_are_counted_beside_the_post_box_only_when_there_are_some()
    {
        Assert.Equal("Post box", Item(TrayMenus.Build(State(unread: 0)), TrayCommand.PostBox).Text);
        Assert.Equal("Post box (3 unread)", Item(TrayMenus.Build(State(unread: 3)), TrayCommand.PostBox).Text);
    }

    [Fact]
    public void A_chord_that_works_is_written_after_a_tab_and_one_that_does_not_is_left_out()
    {
        var menu = TrayMenus.Build(State(chord: slot => slot is ShortcutSlot.Drawer or ShortcutSlot.PostBox ? "Ctrl+Alt+" + slot.ToString()[0] : null));
        Assert.Equal("Drawer\tCtrl+Alt+D", Item(menu, TrayCommand.Drawer).Text);
        Assert.Equal("Post box\tCtrl+Alt+P", Item(menu, TrayCommand.PostBox).Text);
        Assert.Equal("Bookshelf", Item(menu, TrayCommand.Bookshelf).Text);
        Assert.Equal("Control panel", Item(menu, TrayCommand.ControlPanel).Text);
        Assert.Equal("Memo pad", Item(menu, TrayCommand.Memo).Text);
        Assert.Equal("Calendar", Item(menu, TrayCommand.Calendar).Text);
    }

    [Fact]
    public void The_unread_count_and_the_chord_go_together()
    {
        var menu = TrayMenus.Build(State(unread: 2, chord: slot => slot == ShortcutSlot.PostBox ? "Ctrl+Alt+N" : null));
        Assert.Equal("Post box (2 unread)\tCtrl+Alt+N", Item(menu, TrayCommand.PostBox).Text);
    }

    [Fact]
    public void Unfolding_everything_is_offered_only_when_something_is_folded()
    {
        Assert.False(Item(TrayMenus.Build(State(canRestore: false)), TrayCommand.RestoreWindows).Enabled);
        Assert.True(Item(TrayMenus.Build(State(canRestore: true)), TrayCommand.RestoreWindows).Enabled);
    }

    [Fact]
    public void Start_with_Windows_is_ticked_when_windows_has_it()
    {
        Assert.False(Item(TrayMenus.Build(State(startWithWindows: false)), TrayCommand.StartWithWindows).Checked);
        Assert.True(Item(TrayMenus.Build(State(startWithWindows: true)), TrayCommand.StartWithWindows).Checked);
    }

    [Fact]
    public void Quit_names_the_program_by_its_short_name()
    {
        Assert.Equal("Quit " + Branding.ShortName, Item(TrayMenus.Build(State()), TrayCommand.Quit).Text);
    }

    [Fact]
    public void Separators_are_not_commands_and_nothing_else_is_empty()
    {
        var menu = TrayMenus.Build(State());
        Assert.Equal(3, menu.Count(i => i.Separator));
        Assert.All(menu.Where(i => !i.Separator), i => Assert.False(string.IsNullOrWhiteSpace(i.Text)));
    }

    [Fact]
    public void The_words_by_the_icon_say_whether_the_desk_is_away_and_how_many_letters_wait()
    {
        Assert.Equal(Branding.ProductName, TrayMenus.Tooltip(DeskPresence.Forward, 0));
        Assert.Equal(Branding.ProductName, TrayMenus.Tooltip(DeskPresence.Behind, 0));
        Assert.Equal(Branding.ProductName + " (put away)", TrayMenus.Tooltip(DeskPresence.Away, 0));
        Assert.Equal(Branding.ProductName + ": 1 unread letter", TrayMenus.Tooltip(DeskPresence.Forward, 1));
        Assert.Equal(Branding.ProductName + " (put away): 4 unread letters", TrayMenus.Tooltip(DeskPresence.Away, 4));
    }

    [Fact]
    public void Every_tray_command_but_the_start_up_choice_stands_for_a_command_of_the_desk()
    {
        foreach (var command in Enum.GetValues<TrayCommand>())
        {
            var desk = TrayMenus.CommandFor(command);
            if (command == TrayCommand.StartWithWindows) Assert.Equal(DeskCommand.None, desk);
            else Assert.True(desk != DeskCommand.None, command + " does something.");
        }
    }

    [Fact]
    public void The_commands_in_the_menu_reach_the_panels_they_are_named_for()
    {
        Assert.Equal(DeskCommand.ToggleDrawer, TrayMenus.CommandFor(TrayCommand.Drawer));
        Assert.Equal(DeskCommand.ToggleBookshelf, TrayMenus.CommandFor(TrayCommand.Bookshelf));
        Assert.Equal(DeskCommand.TogglePostBox, TrayMenus.CommandFor(TrayCommand.PostBox));
        Assert.Equal(DeskCommand.ToggleControlPanel, TrayMenus.CommandFor(TrayCommand.ControlPanel));
        Assert.Equal(DeskCommand.ToggleCalendar, TrayMenus.CommandFor(TrayCommand.Calendar));
        Assert.Equal(DeskCommand.ToggleMemo, TrayMenus.CommandFor(TrayCommand.Memo));
        Assert.Equal(DeskCommand.OpenSettings, TrayMenus.CommandFor(TrayCommand.Settings));
        Assert.Equal(DeskCommand.RestoreWindows, TrayMenus.CommandFor(TrayCommand.RestoreWindows));
        Assert.Equal(DeskCommand.Quit, TrayMenus.CommandFor(TrayCommand.Quit));
        Assert.Equal(DeskCommand.HideDesk, TrayMenus.CommandFor(TrayCommand.Hide));
        Assert.Equal(DeskCommand.ToggleDesk, TrayMenus.CommandFor(TrayCommand.Show));
    }
}

/// <summary>How much care the desk takes over the room: the person's choice always wins, and Auto watches itself.</summary>
public class QualityGovernorTests
{
    private static readonly MonitorInfo[] Screen = { new(1, "DISPLAY1", new RectI(0, 0, 1920, 1080), new RectI(0, 0, 1920, 1040), 96, true) };

    private static QualityGovernor Make(QualityMode chosen, MachineProfile machine, out List<(QualityProfile Profile, string Why)> steps)
    {
        var list = new List<(QualityProfile, string)>();
        var governor = new QualityGovernor(() => new PerformanceSettings { Quality = chosen }, machine);
        governor.SteppedDown += (p, why) => list.Add((p, why));
        steps = list;
        return governor;
    }

    private static readonly MachineProfile Strong = new(8, 16384, false);

    [Fact]
    public void A_level_the_person_chose_is_always_that_level_whatever_the_computer()
    {
        var governor = Make(QualityMode.Ultra, new MachineProfile(1, 1024, false), out _);
        Assert.Equal(QualityMode.Ultra, governor.Resolve(Screen).Mode);
        Assert.Equal("Ultra (your choice)", governor.Description);
    }

    [Fact]
    public void Auto_chooses_from_the_computer_and_says_why()
    {
        var governor = Make(QualityMode.Auto, Strong, out _);
        var expected = QualityProfile.Choose(8, 16384, 1920L * 1080, false);
        Assert.Equal(expected, governor.Resolve(Screen).Mode);
        Assert.StartsWith("Auto: " + expected, governor.Description);
        Assert.Contains("8 processors", governor.Description);
    }

    [Fact]
    public void Auto_on_a_remote_connection_is_the_plainest_level()
    {
        var governor = Make(QualityMode.Auto, new MachineProfile(16, 32768, true), out _);
        Assert.Equal(QualityMode.Compatibility, governor.Resolve(Screen).Mode);
        Assert.Contains("remote connection", governor.Description);
    }

    [Fact]
    public void Auto_looks_at_the_biggest_screen()
    {
        var governor = Make(QualityMode.Auto, new MachineProfile(16, 32768, false), out _);
        var huge = new[] { new MonitorInfo(1, "BIG", new RectI(0, 0, 7680, 4320), new RectI(0, 0, 7680, 4280), 96, true) };
        Assert.Equal(QualityProfile.Choose(16, 32768, 7680L * 4320, false), governor.Resolve(huge).Mode);
        Assert.Equal(QualityProfile.Choose(16, 32768, 1920L * 1080, false), governor.Resolve(Screen).Mode);
        Assert.Equal(QualityMode.High, governor.Resolve(huge).Mode);
    }

    [Fact]
    public void A_picture_that_took_far_too_long_steps_one_level_down_and_says_so_once()
    {
        var governor = Make(QualityMode.Auto, Strong, out var steps);
        var start = governor.Resolve(Screen).Mode;
        var slow = QualityGovernor.SlowRender + TimeSpan.FromSeconds(3);
        var next = governor.Report(start, slow);
        Assert.NotNull(next);
        Assert.Equal(1, steps.Count);
        Assert.NotEqual(start, next!.Mode);
        Assert.Contains("seconds", steps[0].Why);
        Assert.Equal(next.Mode, governor.Current.Mode);
        Assert.Contains("stepped down", governor.Description);
    }

    [Fact]
    public void Stepping_down_goes_ultra_high_medium_low_and_stops_there_never_reaching_compatibility()
    {
        var governor = Make(QualityMode.Auto, new MachineProfile(16, 32768, false), out var steps);
        governor.Resolve(new[] { new MonitorInfo(1, "S", new RectI(0, 0, 3840, 2160), new RectI(0, 0, 3840, 2120), 96, true) });
        var slow = QualityGovernor.SlowRender + TimeSpan.FromSeconds(1);
        var seen = new List<QualityMode> { governor.Current.Mode };
        for (var i = 0; i < 6; i++)
        {
            var next = governor.Report(governor.Current.Mode, slow);
            if (next is null) break;
            seen.Add(next.Mode);
        }
        Assert.Equal(new[] { QualityMode.Ultra, QualityMode.High, QualityMode.Medium, QualityMode.Low }, seen.ToArray());
        Assert.Equal(3, steps.Count);
        Assert.Null(governor.Report(QualityMode.Low, slow));
        Assert.Equal(QualityMode.Low, governor.Current.Mode);
    }

    [Fact]
    public void A_picture_that_was_quick_or_a_draft_or_read_from_disk_says_nothing_about_the_computer()
    {
        var governor = Make(QualityMode.Auto, Strong, out var steps);
        var start = governor.Resolve(Screen).Mode;
        var slow = QualityGovernor.SlowRender + TimeSpan.FromSeconds(5);
        Assert.Null(governor.Report(start, TimeSpan.FromSeconds(2)));
        Assert.Null(governor.Report(start, slow, isDraft: true));
        Assert.Null(governor.Report(start, slow, fromCache: true));
        Assert.Null(governor.Report(start, QualityGovernor.SlowRender - TimeSpan.FromMilliseconds(1)));
        Assert.Empty(steps);
        Assert.Equal(start, governor.Current.Mode);
    }

    [Fact]
    public void A_chosen_level_is_never_stepped_down_however_slow_it_is()
    {
        var governor = Make(QualityMode.High, Strong, out var steps);
        governor.Resolve(Screen);
        Assert.Null(governor.Report(QualityMode.High, TimeSpan.FromMinutes(1)));
        Assert.Empty(steps);
        Assert.Equal(QualityMode.High, governor.Current.Mode);
    }

    [Fact]
    public void A_step_down_is_remembered_when_the_screens_change_in_Auto_and_lifted_by_choosing_a_level()
    {
        var chosen = QualityMode.Auto;
        var governor = new QualityGovernor(() => new PerformanceSettings { Quality = chosen }, new MachineProfile(16, 32768, false));
        governor.Resolve(Screen);
        var start = governor.Current.Mode;
        var stepped = governor.Report(start, QualityGovernor.SlowRender + TimeSpan.FromSeconds(2))!.Mode;
        Assert.Equal(stepped, governor.Resolve(Screen).Mode);   // a screen change does not undo it

        chosen = QualityMode.Medium;
        Assert.Equal(QualityMode.Medium, governor.Resolve(Screen).Mode);
        chosen = QualityMode.Auto;
        Assert.Equal(start, governor.Resolve(Screen).Mode);     // back to Auto starts fresh
    }

    [Fact]
    public void Every_level_has_a_name_and_the_names_differ()
    {
        var names = Enum.GetValues<QualityMode>().Select(QualityGovernor.Name).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        Assert.Equal("Auto", QualityGovernor.Name(QualityMode.Auto));
    }

    [Fact]
    public void The_machine_is_read_without_surprises()
    {
        var machine = MachineProfile.Detect(remoteSession: false);
        Assert.True(machine.Processors >= 1);
        Assert.True(machine.MemoryMb >= 0);
        Assert.True(MachineProfile.Detect(true).RemoteSession);
    }
}

/// <summary>The lit display on the console: once a second while the desk shows, never while it is away.</summary>
public class ConsoleTickerTests
{
    private sealed class Rig
    {
        public FakeScheduler Scheduler { get; } = new();
        public DateTime Now { get; set; } = new(2026, 11, 25, 15, 4, 59, 700);
        public TimeSettings Time { get; set; } = new();
        public CultureInfo Culture { get; set; } = CultureInfo.InvariantCulture;
        public VolumeState Volume { get; set; } = new(true, 0.4f, false);
        public bool Steady { get; set; }
        public List<ConsoleReading> Published { get; } = new();
        public ConsoleTicker Ticker { get; }

        public Rig() => Ticker = new ConsoleTicker(Scheduler, () => Now, () => Time, () => Culture, () => Volume, () => Steady, Published.Add);

        /// <summary>Time passes for the clock and the scheduler together.</summary>
        public void Pass(double ms)
        {
            const double step = 5;
            for (var done = 0.0; done < ms; done += step)
            {
                Now = Now.AddMilliseconds(step);
                Scheduler.Advance(step);
            }
        }
    }

    [Fact]
    public void Starting_shows_the_display_at_once_and_then_each_second()
    {
        var rig = new Rig();
        rig.Ticker.Start();
        Assert.Equal(1, rig.Published.Count);
        Assert.Equal(new[] { 15, 4, 59 }, new[] { rig.Published[0].Hour, rig.Published[0].Minute, rig.Published[0].Second });
        rig.Pass(1100);
        Assert.True(rig.Published.Count >= 2);
        Assert.Equal(5, rig.Published[1].Minute);   // the minute turned over
        Assert.Equal(0, rig.Published[1].Second);
        rig.Pass(3000);
        Assert.True(rig.Published.Count is >= 4 and <= 6, $"About one reading a second, not a frame rate ({rig.Published.Count}).");
    }

    [Fact]
    public void Stopping_stops_the_wake_ups_and_nothing_more_is_shown()
    {
        var rig = new Rig();
        rig.Ticker.Start();
        Assert.True(rig.Ticker.IsRunning);
        rig.Ticker.Stop();
        var count = rig.Published.Count;
        rig.Pass(5000);
        Assert.Equal(count, rig.Published.Count);
        Assert.Equal(0, rig.Scheduler.PendingTimers);
        Assert.False(rig.Ticker.IsRunning);
    }

    [Fact]
    public void Starting_twice_does_not_double_the_wake_ups()
    {
        var rig = new Rig();
        rig.Ticker.Start();
        rig.Ticker.Start();
        Assert.Equal(1, rig.Scheduler.PendingTimers);
        Assert.Equal(1, rig.Published.Count);
    }

    [Fact]
    public void Refreshing_shows_the_display_again_only_while_running()
    {
        var rig = new Rig();
        rig.Ticker.Refresh();
        Assert.Empty(rig.Published);
        rig.Ticker.Start();
        rig.Ticker.Refresh();
        Assert.Equal(2, rig.Published.Count);
    }

    [Fact]
    public void The_volume_is_read_when_the_display_is_made_and_a_muted_or_missing_volume_shows_as_muted()
    {
        var rig = new Rig();
        Assert.Equal(40, rig.Ticker.Reading().VolumePercent);
        Assert.False(rig.Ticker.Reading().Muted);
        rig.Volume = new VolumeState(true, 0.75f, true);
        Assert.True(rig.Ticker.Reading().Muted);
        rig.Volume = new VolumeState(false, 0f, false);
        Assert.True(rig.Ticker.Reading().Muted);
        Assert.Equal(0, rig.Ticker.Reading().VolumePercent);
    }

    [Fact]
    public void The_hours_follow_the_clock_the_person_chose()
    {
        var rig = new Rig();
        rig.Time = new TimeSettings { Clock = ClockFormat.TwelveHour };
        Assert.Equal(3, rig.Ticker.Reading().Hour);
        rig.Time = new TimeSettings { Clock = ClockFormat.TwentyFourHour };
        Assert.Equal(15, rig.Ticker.Reading().Hour);
        rig.Time = new TimeSettings { Clock = ClockFormat.Auto };
        rig.Culture = CultureInfo.GetCultureInfo("en-US");
        Assert.Equal(3, rig.Ticker.Reading().Hour);
        rig.Culture = CultureInfo.GetCultureInfo("de-DE");
        Assert.Equal(15, rig.Ticker.Reading().Hour);
    }

    [Fact]
    public void The_colon_does_not_blink_when_the_person_asked_for_less_movement()
    {
        var rig = new Rig();
        rig.Now = new DateTime(2026, 11, 25, 15, 4, 59);
        Assert.False(rig.Ticker.Reading().Colon);
        rig.Steady = true;
        Assert.True(rig.Ticker.Reading().Colon);
        rig.Now = new DateTime(2026, 11, 25, 15, 5, 0);
        Assert.True(rig.Ticker.Reading().Colon);
    }

    [Theory]
    [InlineData(0, 1005)]
    [InlineData(1, 1004)]
    [InlineData(500, 505)]
    [InlineData(979, 26)]
    [InlineData(990, 25)]
    [InlineData(999, 25)]
    public void The_next_wake_up_comes_just_after_the_next_second_begins_but_never_in_under_25_milliseconds(int millisecond, int expectedWait)
    {
        var rig = new Rig { Now = new DateTime(2026, 11, 25, 15, 0, 1, millisecond) };
        rig.Ticker.Start();
        Assert.Equal(1, rig.Published.Count);
        rig.Scheduler.Advance(expectedWait - 1);
        Assert.Equal(1, rig.Published.Count);   // not a moment sooner
        rig.Scheduler.Advance(1);
        Assert.Equal(2, rig.Published.Count);   // and then the next one is read
    }

    [Fact]
    public void After_dispose_nothing_is_shown_or_armed()
    {
        var rig = new Rig();
        rig.Ticker.Start();
        rig.Ticker.Dispose();
        var count = rig.Published.Count;
        rig.Pass(3000);
        Assert.Equal(count, rig.Published.Count);
        Assert.Equal(0, rig.Scheduler.PendingTimers);
        rig.Ticker.Start();
        Assert.False(rig.Ticker.IsRunning);
    }
}

/// <summary>The folded sheets as the panels and the desk's cards see them.</summary>
public class FoldedWindowsAdapterTests
{
    [Fact]
    public void A_folded_window_is_an_item_with_its_title_and_the_time_it_was_folded()
    {
        using var rig = new DeskRig();
        using var folded = new FoldedWindowsAdapter(rig.Shell);
        var h = rig.AddWindow("Budget");
        Assert.Empty(folded.Items);
        rig.Shell.Fold(h);
        var item = folded.Items.Single();
        Assert.Equal(h, item.Handle);
        Assert.Equal("Budget", item.Title);
        Assert.NotNull(item.FoldedAt);
    }

    [Fact]
    public void Folding_unfolding_closing_and_retitling_a_folded_window_are_reported_and_nothing_else_is()
    {
        using var rig = new DeskRig();
        using var folded = new FoldedWindowsAdapter(rig.Shell);
        var open = rig.AddWindow("Open one");
        var gone = rig.AddWindow("Will close");
        var changes = 0;
        folded.Changed += () => changes++;

        rig.Windows.Retitle(open, "Open one, renamed");      // an open sheet: nobody cares
        rig.Windows.MoveTo(open, new RectI(10, 10, 300, 200));
        Assert.Equal(0, changes);

        rig.Shell.Fold(gone);
        Assert.Equal(1, changes);
        rig.Windows.Retitle(gone, "Will close, renamed");
        Assert.Equal(2, changes);
        Assert.Equal("Will close, renamed", folded.Items.Single().Title);
        rig.Windows.Remove(gone);
        Assert.Equal(3, changes);
        Assert.Empty(folded.Items);

        rig.Shell.Fold(open);
        Assert.Equal(4, changes);
        Assert.True(folded.Reopen(open));
        Assert.Equal(5, changes);
    }

    [Fact]
    public void The_window_that_was_folded_longest_ago_comes_first()
    {
        using var rig = new DeskRig();
        using var folded = new FoldedWindowsAdapter(rig.Shell);
        var a = rig.AddWindow("A");
        var b = rig.AddWindow("B");
        var c = rig.AddWindow("C");
        rig.Shell.Fold(b);
        rig.Shell.Fold(c);
        rig.Shell.Fold(a);
        Assert.Equal(new[] { b, c, a }, folded.Items.Select(i => i.Handle).ToArray());
    }

    [Fact]
    public void A_window_the_person_minimised_themselves_is_folded_too()
    {
        using var rig = new DeskRig();
        using var folded = new FoldedWindowsAdapter(rig.Shell);
        var h = rig.AddWindow("By hand");
        rig.Windows.Minimize(h);
        Assert.Equal(1, folded.Items.Count);
    }

    [Fact]
    public void Reopening_says_whether_it_worked()
    {
        using var rig = new DeskRig();
        using var folded = new FoldedWindowsAdapter(rig.Shell);
        var h = rig.AddWindow("Budget");
        rig.Shell.Fold(h);
        Assert.True(folded.Reopen(h));
        Assert.False(rig.Windows.Query(h)!.IsMinimized);
        Assert.False(folded.Reopen(0x4242), "A window that is not there cannot be reopened.");

        rig.Shell.Fold(h);
        rig.Windows.Refusing.Add(h);
        Assert.False(folded.Reopen(h), "A window that refuses stays folded.");
        Assert.Equal(1, folded.Items.Count);
    }

    [Fact]
    public void After_dispose_nothing_is_reported()
    {
        using var rig = new DeskRig();
        var folded = new FoldedWindowsAdapter(rig.Shell);
        var changes = 0;
        folded.Changed += () => changes++;
        folded.Dispose();
        var h = rig.AddWindow("After the end");
        rig.Shell.Fold(h);
        Assert.Equal(0, changes);
    }
}

/// <summary>The slip of paper that comes up when a letter reaches the post box.</summary>
public class LetterSlipsTests
{
    private sealed class Rig : IDisposable
    {
        public FakeScheduler Scheduler { get; } = new();
        public FakeOverlayFactory Overlays { get; } = new();
        public Animator Animator { get; } = new() { ReducedMotion = true };
        public AnimationDriver Driver { get; }
        public List<MonitorInfo> Monitors { get; } = new() { new MonitorInfo(1, "DISPLAY1", new RectI(0, 0, 1920, 1080), new RectI(0, 0, 1920, 1040), 96, true) };
        public MonitorInfo? Where { get; set; }
        public float TextScale { get; set; } = 1f;
        public PaperStyle Style { get; set; } = PaperStyle.Create(0.5, 1.0, false, new Vector2(-0.7f, -0.7f));
        public List<Letter> Clicked { get; } = new();
        public LetterSlips Slips { get; }
        public FakeOverlay? Layer => Overlays.Of(OverlayRole.Toast).SingleOrDefault();
        private int _n;

        public Rig(TimeSpan? stay = null)
        {
            Driver = new AnimationDriver(Scheduler, Animator);
            Slips = new LetterSlips(new LetterSlipServices
            {
                Overlays = Overlays,
                Scheduler = Scheduler,
                Animator = Animator,
                Style = () => Style,
                Fonts = TestFonts.Get(),
                TextScale = () => TextScale,
                Monitors = () => Monitors,
                Where = () => Where,
                Stay = stay ?? TimeSpan.FromSeconds(7),
            });
            Slips.Clicked += Clicked.Add;
        }

        public Letter Letter(string title = "Dentist at ten", string body = "Your reminder for this morning.", LetterKind kind = LetterKind.Info, string source = "Calendar", int count = 1) =>
            new("L" + _n++, DateTimeOffset.UnixEpoch, source, title, body, kind, false, count);

        public void Move(int x, int y) => Layer!.SendPointer(PointerKind.Move, x, y);
        public void Leave() => Layer!.SendPointer(PointerKind.Leave, 0, 0);
        public void Click(int x, int y, PointerButton button = PointerButton.Left)
        {
            Layer!.SendPointer(PointerKind.Move, x, y);
            Layer.SendPointer(PointerKind.Down, x, y, button);
            Layer.SendPointer(PointerKind.Up, x, y, button);
        }

        public (int X, int Y) Body => (Layer!.Bounds.Width / 2, Layer.Bounds.Height / 2);
        public (int X, int Y) Cross => (Slips.CloseArea.X + Slips.CloseArea.Width / 2, Slips.CloseArea.Y + Slips.CloseArea.Height / 2);

        public void Dispose()
        {
            Slips.Dispose();
            Driver.Dispose();
        }
    }

    [Fact]
    public void A_slip_comes_up_in_the_lower_right_corner_of_the_work_area_clear_of_the_taskbar()
    {
        using var rig = new Rig();
        rig.Slips.Show(rig.Letter());
        Assert.True(rig.Slips.IsShowing);
        var work = rig.Monitors[0].WorkArea;
        var b = rig.Slips.Bounds;
        Assert.True(b.Right <= work.Right && b.Bottom <= work.Bottom, "Inside the work area, so above the taskbar.");
        Assert.True(work.Right - b.Right < 60 && work.Bottom - b.Bottom < 60, "In the corner.");
        Assert.Equal(b, rig.Layer!.Bounds);
        Assert.Equal(1, rig.Overlays.Of(OverlayRole.Toast).Count());
    }

    [Fact]
    public void The_slip_never_takes_the_keyboard_and_is_drawn_not_solid_so_the_pointer_goes_through_where_it_is_clear()
    {
        using var rig = new Rig();
        rig.Slips.Show(rig.Letter());
        Assert.False(rig.Layer!.HasFocus);
        Assert.Equal(OverlayInput.Drawn, rig.Layer.Input);
        Assert.Equal(ZPlacement.Top, rig.Layer.Z);
        Assert.NotNull(rig.Layer.LastPicture);
        Assert.Equal(255, rig.Layer.AlphaAt(rig.Layer.Bounds.Width / 2, rig.Layer.Bounds.Height / 2));
    }

    [Fact]
    public void It_stays_for_the_time_given_and_then_goes()
    {
        using var rig = new Rig();
        rig.Slips.Show(rig.Letter());
        rig.Scheduler.Advance(6900);
        Assert.True(rig.Slips.IsShowing);
        rig.Scheduler.Advance(300);
        Assert.False(rig.Slips.IsShowing);
        Assert.Null(rig.Slips.Current);
        Assert.False(rig.Layer!.IsVisible);
    }

    [Fact]
    public void It_fades_out_rather_than_vanishing_when_motion_is_on()
    {
        using var rig = new Rig();
        rig.Animator.ReducedMotion = false;
        rig.Slips.Show(rig.Letter());
        rig.Scheduler.Advance(500);
        Assert.Equal(1f, rig.Slips.Opacity);
        rig.Scheduler.Advance(6600);                       // 7.1 s: the fade has begun
        Assert.True(rig.Slips.IsShowing);
        Assert.True(rig.Slips.Opacity < 1f && rig.Slips.Opacity > 0f, $"Half gone ({rig.Slips.Opacity}).");
        rig.Scheduler.Advance(600);
        Assert.False(rig.Slips.IsShowing);
    }

    [Fact]
    public void It_fades_in_too()
    {
        using var rig = new Rig();
        rig.Animator.ReducedMotion = false;
        rig.Slips.Show(rig.Letter());
        Assert.Equal(0f, rig.Slips.Opacity);
        rig.Scheduler.Advance(100);
        Assert.True(rig.Slips.Opacity > 0f && rig.Slips.Opacity < 1f);
        rig.Scheduler.Advance(200);
        Assert.Equal(1f, rig.Slips.Opacity);
    }

    [Fact]
    public void A_second_letter_replaces_the_first_and_is_counted_and_the_slip_grows_a_line()
    {
        using var rig = new Rig();
        var first = rig.Letter("First");
        var second = rig.Letter("Second");
        rig.Slips.Show(first);
        var height = rig.Slips.Bounds.Height;
        rig.Slips.Show(second);
        Assert.Equal("Second", rig.Slips.Current!.Title);
        Assert.Equal(1, rig.Slips.More);
        Assert.True(rig.Slips.Bounds.Height > height, "There is a line for the count.");
        rig.Slips.Show(rig.Letter("Third"));
        Assert.Equal(2, rig.Slips.More);
        Assert.Equal(1, rig.Overlays.Of(OverlayRole.Toast).Count());
    }

    [Fact]
    public void A_letter_after_the_slip_went_starts_from_nothing()
    {
        using var rig = new Rig();
        rig.Slips.Show(rig.Letter("One"));
        rig.Slips.Dismiss();
        rig.Slips.Show(rig.Letter("Two"));
        Assert.Equal(0, rig.Slips.More);
        Assert.Equal("Two", rig.Slips.Current!.Title);
    }

    [Fact]
    public void A_second_letter_restarts_the_wait()
    {
        using var rig = new Rig();
        rig.Slips.Show(rig.Letter("One"));
        rig.Scheduler.Advance(5000);
        rig.Slips.Show(rig.Letter("Two"));
        rig.Scheduler.Advance(5000);
        Assert.True(rig.Slips.IsShowing);
        rig.Scheduler.Advance(2100);
        Assert.False(rig.Slips.IsShowing);
    }

    [Fact]
    public void While_the_pointer_is_on_the_slip_it_stays_and_after_it_leaves_it_goes_after_a_short_wait()
    {
        using var rig = new Rig();
        rig.Slips.Show(rig.Letter());
        rig.Move(rig.Body.X, rig.Body.Y);
        Assert.Equal(CursorKind.Hand, rig.Layer!.Cursor);
        rig.Scheduler.Advance(30_000);
        Assert.True(rig.Slips.IsShowing, "It waits while the person reads.");
        rig.Leave();
        Assert.Equal(CursorKind.Arrow, rig.Layer.Cursor);
        rig.Scheduler.Advance(2400);
        Assert.True(rig.Slips.IsShowing);
        rig.Scheduler.Advance(300);
        Assert.False(rig.Slips.IsShowing);
    }

    [Fact]
    public void A_slip_that_was_fading_comes_back_when_the_pointer_arrives()
    {
        using var rig = new Rig();
        rig.Animator.ReducedMotion = false;
        rig.Slips.Show(rig.Letter());
        rig.Scheduler.Advance(7150);
        Assert.True(rig.Slips.Opacity < 1f);
        rig.Move(rig.Body.X, rig.Body.Y);
        rig.Scheduler.Advance(300);
        Assert.Equal(1f, rig.Slips.Opacity);
        Assert.True(rig.Slips.IsShowing);
    }

    [Fact]
    public void Clicking_the_slip_puts_it_away_and_tells_which_letter_was_clicked()
    {
        using var rig = new Rig();
        var letter = rig.Letter("Read me");
        rig.Slips.Show(letter);
        rig.Click(rig.Body.X, rig.Body.Y);
        Assert.False(rig.Slips.IsShowing);
        Assert.Equal(new[] { letter }, rig.Clicked.ToArray());
    }

    [Fact]
    public void Clicking_the_cross_puts_the_slip_away_without_opening_anything()
    {
        using var rig = new Rig();
        rig.Slips.Show(rig.Letter());
        Assert.True(rig.Slips.CloseArea.Width > 0);
        rig.Click(rig.Cross.X, rig.Cross.Y);
        Assert.False(rig.Slips.IsShowing);
        Assert.Empty(rig.Clicked);
    }

    [Fact]
    public void A_right_click_puts_the_slip_away_without_opening_anything()
    {
        using var rig = new Rig();
        rig.Slips.Show(rig.Letter());
        rig.Click(rig.Body.X, rig.Body.Y, PointerButton.Right);
        Assert.False(rig.Slips.IsShowing);
        Assert.Empty(rig.Clicked);
    }

    [Fact]
    public void A_press_on_the_cross_that_is_let_go_elsewhere_does_nothing()
    {
        using var rig = new Rig();
        rig.Slips.Show(rig.Letter());
        rig.Layer!.SendPointer(PointerKind.Move, rig.Cross.X, rig.Cross.Y);
        rig.Layer.SendPointer(PointerKind.Down, rig.Cross.X, rig.Cross.Y, PointerButton.Left);
        rig.Layer.SendPointer(PointerKind.Up, 40, rig.Layer.Bounds.Height / 2, PointerButton.Left);
        Assert.True(rig.Slips.IsShowing);
        Assert.Empty(rig.Clicked);
    }

    [Fact]
    public void Dismissing_twice_is_harmless_and_a_dismissed_slip_ignores_the_pointer()
    {
        using var rig = new Rig();
        rig.Slips.Show(rig.Letter());
        rig.Slips.Dismiss();
        rig.Slips.Dismiss();
        rig.Layer!.SendPointer(PointerKind.Down, 20, 20, PointerButton.Left);
        rig.Layer.SendPointer(PointerKind.Up, 20, 20, PointerButton.Left);
        Assert.Empty(rig.Clicked);
        Assert.Equal(RectI.Empty, rig.Slips.Bounds);
    }

    [Fact]
    public void The_slip_goes_on_the_screen_the_person_is_working_on_else_the_main_one()
    {
        using var rig = new Rig();
        var second = new MonitorInfo(2, "DISPLAY2", new RectI(1920, 0, 1280, 800), new RectI(1920, 0, 1280, 760), 96, false);
        rig.Monitors.Add(second);
        rig.Slips.Show(rig.Letter());
        Assert.True(rig.Slips.Bounds.X < 1920, "Main screen.");
        rig.Where = second;
        rig.Slips.Show(rig.Letter());
        Assert.True(rig.Slips.Bounds.X >= 1920 && rig.Slips.Bounds.Right <= second.WorkArea.Right);
        rig.Where = new MonitorInfo(99, "GONE", default, default, 96, false);
        rig.Slips.Dismiss();
        rig.Slips.Show(rig.Letter());
        Assert.True(rig.Slips.Bounds.X < 1920, "A screen that is not there is not used.");
    }

    [Fact]
    public void The_slip_grows_with_the_text_size_and_with_the_scale_of_the_screen()
    {
        using var rig = new Rig();
        rig.Slips.Show(rig.Letter());
        var normal = rig.Slips.Bounds.Width;
        rig.Slips.Dismiss();
        rig.TextScale = 2f;
        rig.Slips.Show(rig.Letter());
        Assert.True(rig.Slips.Bounds.Width > normal * 3 / 2);
        rig.Slips.Dismiss();
        rig.TextScale = 1f;
        rig.Monitors[0] = new MonitorInfo(1, "DISPLAY1", new RectI(0, 0, 1920, 1080), new RectI(0, 0, 1920, 1040), 192, true);
        rig.Slips.Show(rig.Letter());
        Assert.True(rig.Slips.Bounds.Width > normal * 3 / 2);
    }

    [Fact]
    public void On_a_very_small_screen_the_slip_still_fits_inside_it()
    {
        using var rig = new Rig();
        rig.Monitors[0] = new MonitorInfo(1, "TINY", new RectI(0, 0, 320, 240), new RectI(0, 0, 320, 220), 96, true);
        rig.Slips.Show(rig.Letter(body: "A longer note that needs more than one line to say what it has to say to the person."));
        var b = rig.Slips.Bounds;
        Assert.True(b.X >= 0 && b.Y >= 0 && b.Right <= 320 && b.Bottom <= 220, $"Inside the screen: {b}");
    }

    [Fact]
    public void Restyling_draws_it_again_where_it_is_and_a_screen_that_has_gone_puts_it_away()
    {
        using var rig = new Rig();
        rig.Slips.Show(rig.Letter());
        var presents = rig.Layer!.Presents;
        rig.Slips.Restyle();
        Assert.True(rig.Layer.Presents > presents);
        Assert.True(rig.Slips.IsShowing);
        rig.Monitors.Clear();
        rig.Slips.Restyle();
        Assert.False(rig.Slips.IsShowing);
    }

    [Fact]
    public void With_no_screen_there_is_no_slip()
    {
        using var rig = new Rig();
        rig.Monitors.Clear();
        rig.Slips.Show(rig.Letter());
        Assert.False(rig.Slips.IsShowing);
        Assert.Empty(rig.Overlays.Alive);
    }

    [Fact]
    public void The_three_kinds_of_letter_have_three_colours_down_the_edge()
    {
        using var rig = new Rig();
        var seen = new List<uint>();
        foreach (var kind in new[] { LetterKind.Info, LetterKind.Warning, LetterKind.Error })
        {
            rig.Slips.Show(rig.Letter(kind: kind));
            var picture = rig.Layer!.LastPicture!;
            seen.Add(picture[16, picture.Height / 2]);
            rig.Slips.Dismiss();
        }
        Assert.Equal(3, seen.Distinct().Count());
    }

    [Fact]
    public void A_letter_with_no_words_still_makes_a_slip()
    {
        using var rig = new Rig();
        rig.Slips.Show(rig.Letter(title: "", body: "", source: ""));
        Assert.True(rig.Slips.IsShowing);
    }

    [Fact]
    public void A_letter_that_came_many_times_says_so()
    {
        using var rig = new Rig();
        rig.Slips.Show(rig.Letter(count: 1));
        var one = rig.Layer!.LastPicture!;
        rig.Slips.Show(rig.Letter(count: 5));
        Assert.Equal(1, rig.Overlays.Of(OverlayRole.Toast).Count());
        Assert.True(rig.Slips.IsShowing);
        Assert.NotSame(one, rig.Layer.LastPicture);
    }

    [Fact]
    public void High_contrast_paper_makes_a_slip_all_the_same()
    {
        using var rig = new Rig();
        rig.Style = PaperStyle.Create(0.5, 1.0, true, new Vector2(-0.7f, -0.7f));
        rig.Slips.Show(rig.Letter());
        Assert.True(rig.Slips.IsShowing);
        Assert.Equal(255, rig.Layer!.AlphaAt(rig.Layer.Bounds.Width / 2, rig.Layer.Bounds.Height / 2));
    }

    [Fact]
    public void The_words_are_made_into_one_line_and_cut_when_too_long()
    {
        Assert.Equal("one two three", LetterSlips.Flatten("one\r\n  two\t\tthree  ", 100));
        Assert.Equal(20, LetterSlips.Flatten(new string('x', 500), 20).Length);
        Assert.Equal(string.Empty, LetterSlips.Flatten("   \r\n  ", 10));
    }

    [Fact]
    public void After_dispose_nothing_shows_and_the_overlay_is_gone()
    {
        var rig = new Rig();
        rig.Slips.Show(rig.Letter());
        rig.Slips.Dispose();
        Assert.False(rig.Slips.IsShowing);
        rig.Slips.Show(rig.Letter());
        Assert.False(rig.Slips.IsShowing);
        Assert.Empty(rig.Overlays.Alive);
        rig.Driver.Dispose();
    }
}
