# Testing Walnut Desk for Windows

> **What has and has not been run.** The automated tests below were run **on Linux, with a small
> stand-in for xUnit** (`tools/OfflineTestRunner`), against a **fake Windows**. They have **not** been
> run under the real xUnit (NuGet could not be reached where this was built, so the package versions in
> the test projects were written from memory and never restored), and **nothing in this repository has
> ever been run on Windows**. A green run here shows that the program's logic is right *against a model
> of Windows*. It does not show that the program works on Windows. Sections 5 and 6 are for a person
> with a Windows 11 PC, and the first real run is expected to find bugs
> ([TROUBLESHOOTING.md](TROUBLESHOOTING.md), section 2, says where I would look first).

---

## 1. What there is

| Part | What it is | Tests |
| --- | --- | --- |
| `tests/WalnutDesk.Core.Tests` | Logic that needs no Windows: settings, data stores, the panels (drawn into memory and driven with fake keys and mouse), app discovery, hotkey rules, quality levels, which windows get paper, sounds, the scripts' safety rules, the launcher's source rules, the GitHub workflow's rules, **the 3D furniture** the panels stand on (the camera and the tracer, the background studio that draws it, the four pieces, and each panel on its picture), this documentation | 806 |
| `tests/WalnutDesk.Integration.Tests` | The whole desk (`DeskDirector`) over a **fake Windows**: windows appearing and going, paper, folding, the room, panels, letters, shortcut keys, start-up and shut-down, crash recovery, **the paper corner against the window's own buttons**, **how the desk wires and warms up the 3D furniture**, the end-to-end walk | 711 |
| `tests/WalnutDesk.WindowsInterop.Tests` | The Windows layer as far as it can be checked without Windows: hand-derived structure sizes and offsets, **the exact list of Windows functions the program may call**, the rules for what counts as a program | 55 |
| `tests/WalnutDesk.TestSupport` | Not a test project: the fakes the others share (`FakeWindowSystem`, `FakePlatform`, `FakeOverlays`, `FakeScheduler`, `FakeClipboard`), a panel harness, and a temporary-folder helper | — |
| `tools/OfflineTestRunner` | The stand-in for xUnit (section 2.2) | — |
| `tools/AcceptanceApp`, `scripts/acceptance.ps1` | A disposable test program and a guided walk on a **real** desktop (section 4). Never run | — |
| `tools/WalnutDesk.Launcher/selftest.sh` | Starts the launcher of the Linux-made test build under **Wine**, against a stand-in for the .NET host, and checks what it does (38 checks; section 2.3). Not in the totals below | — |
| `tools/WalnutDesk.Preview` | Draws the room, a sheet of paper, the panels on their 3D furniture, the cards and the icon into PNG files, and makes the pictures and films of the README (`tools/make-media.sh`, into `docs/media`), to be **looked at**. Nothing asserts on them | — |

Total: **1,572** tests. (A `[Theory]` counts once for each row of data.)

The tests need no display, never call the real Windows, and write only to temporary folders.

---

## 2. Running them

### 2.1 On Windows, with the .NET 10 SDK

```powershell
powershell -NoProfile -File .\scripts\test.ps1
powershell -NoProfile -File .\scripts\test.ps1 -Filter "FullyQualifiedName~Quality"
powershell -NoProfile -File .\scripts\test.ps1 -Configuration Debug -NoBuild
```

It runs `dotnet test` on each of the three projects in turn, writes `artifacts\test-results\*.trx`,
and ends with a summary and exit code 1 if anything failed. The first run restores NuGet packages
(`xunit`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk`). **If restore fails because a
version does not exist, change the version in the three `tests\*\*.csproj` files** (they are my
recollection of the current ones). If a test then fails to compile, the likeliest cause is an
`Assert` overload I remembered wrongly; the fix is local to that line.

`scripts\test.ps1` has never been run (PowerShell could not be installed where it was written).

### 2.2 Without NuGet: the stand-in runner (how the numbers above were got)

```sh
dotnet build tools/OfflineTestRunner -c Debug -p:TestProject=WalnutDesk.Core.Tests -p:WalnutWindowsTfm=net10.0 -p:WalnutStrict=false
dotnet tools/OfflineTestRunner/bin/Debug/net10.0/WalnutDesk.Core.Tests.dll              # all of them
dotnet tools/OfflineTestRunner/bin/Debug/net10.0/WalnutDesk.Core.Tests.dll Quality      # names containing "Quality"
```

Use `WalnutDesk.Integration.Tests` or `WalnutDesk.WindowsInterop.Tests` for the other two. It
compiles that test project's sources together with a small `XunitShim.cs` (the `[Fact]`, `[Theory]`,
`[InlineData]` attributes and the `Assert` methods the tests use) and a `Runner.cs` that runs every
public `[Fact]` and `[Theory]` row with a new instance of its class, disposes `IDisposable` classes,
prints one line for each failure and a summary, and exits with 1 on a failure. The filter is a
case-insensitive piece of `Class.Method`. `-p:WalnutWindowsTfm=net10.0` is needed because the Windows
layer is otherwise built for `net10.0-windows`, which a plain `net10.0` program cannot reference.

**What the stand-in is not.** It has no parallelism, no fixtures, no `[Collection]`, no
`ITestOutputHelper` and no data source but `[InlineData]`. It was written to give the same *signatures*
as xUnit for what the tests use (it caught one test that used an `Assert.Null` overload that real xUnit
does not have), but where I remembered a signature wrongly, a test can compile here and not under the
real xUnit. **It is a way to run the tests where NuGet is unreachable, not a replacement for running
them under xUnit.**

### 2.3 The launcher's self-test: Linux, Wine, a stand-in host

```sh
tools/WalnutDesk.Launcher/build.sh /tmp/launcher                      # compiles the launcher and reads the finished file back
tools/WalnutDesk.Launcher/selftest.sh /tmp/launcher/WalnutDesk.exe    # about a minute; ends with "N checks passed, M failed"
tools/WalnutDesk.Launcher/make-test-build.sh                          # does both, then packs artifacts/test-build/*.zip
```

`build.sh` needs MinGW-w64 (on Ubuntu: `gcc-mingw-w64-x86-64` and `binutils-mingw-w64-x86-64`) and Python 3.
`selftest.sh` also needs 64-bit Wine (Ubuntu's `wine64`). It builds a stand-in `hostfxr.dll`
(`fake_hostfxr.c`) that writes down what the launcher gives it, starts the real `WalnutDesk.exe` under Wine in
a clean environment, and checks: which .NET folder the launcher picks (the environment variables first, then
the registry value, then `%ProgramFiles%\dotnet`) and which `hostfxr.dll` in it (the newest release; not a
pre-release of the same number; not a folder without the library; not a folder whose name is not a version);
that the command line, the path of the program, the .NET folder and the path of `WalnutDesk.dll` reach the host
exactly, in a folder with spaces and non-English letters; that the host's exit code is the launcher's exit code;
and that every way of not being able to start ends in a message box (read from Wine's call trace) and exit code
6, with nothing else started.

**What it is not.** Wine is not Windows, and the stand-in is not .NET. The self-test shows that the launcher does
what it was written to do with the arguments it is given. It does not show that the real `hostfxr.dll` takes
those arguments the way I wrote them, from my understanding of Microsoft's launcher; that is the first thing to
look at on a real PC. (On the machine this was written on, Wine's loader aborted in the ordinary environment, so
the script runs every Wine call in a clean one.)

---

## 3. The 17 areas the brief requires, and the tests for them

Names are test methods (`Class.Method`) that exist in `tests\`. A test run on the fakes is only as
good as what the fake does; the last column says what the real thing could still do differently.

| # | Area | Tests | What stays unproven |
| --- | --- | --- | --- |
| 1 | Configuration creates and loads | `SettingsStoreTests.Without_a_file_the_settings_are_the_defaults_and_nothing_is_written_until_something_changes`, `SettingsStoreFirstFileTests.The_first_start_leaves_a_settings_file_with_the_defaults`, `SettingsStoreTests.Everything_that_was_set_comes_back_when_the_file_is_read_again`, `SettingsStoreTests.The_round_trip_test_sets_every_setting_to_something_other_than_its_default`, `ProgramMainTests.A_data_folder_on_the_command_line_is_where_everything_goes` | Real `%LOCALAPPDATA%` and real disks (permissions, antivirus holding a file, a synchronised folder) |
| 2 | Corruption recovery | `SettingsStoreTests.A_file_that_is_not_settings_gives_the_defaults_and_is_kept_aside_before_it_is_written_over`, `SettingsStoreTests.A_value_of_the_wrong_kind_costs_only_that_setting_and_is_listed`, `SettingsStoreTests.Reading_never_throws_whatever_the_file_holds_and_always_gives_valid_settings`, `DataFileTests.A_damaged_file_is_kept_aside_and_the_last_good_copy_is_used`, `DataFileTests.A_damaged_file_with_no_backup_starts_fresh_but_is_never_deleted`, `DataFileTests.A_file_lost_between_saves_comes_back_from_its_backup`, `DataFileTests.Only_a_few_damaged_files_are_kept_aside`, `RecoveryTests.A_damaged_journal_is_set_aside_and_ignored` | A power cut in the middle of a real write (the tests make damaged files by hand) |
| 3 | Application discovery | `AppCategoryTests`, `AppCategorizerTests`, `AppIndexTests`, `AppCatalogTests.Nothing_is_looked_for_until_asked_and_the_first_look_fills_the_index_and_says_so_once`, `AppCatalogTests.A_start_menu_that_cannot_be_read_is_reported_and_the_earlier_list_stays_on_show`, `AppSourceTests.Links_that_are_not_programs_are_left_out_of_the_list`, `AppSourceTests.A_shortcut_that_is_not_in_the_start_menu_is_never_started_from_the_bookshelf` | Reading a **real** Start Menu and the real packaged-apps list (shortcut resolution, `shell:AppsFolder` items) |
| 4 | Window registry lifecycle | `WindowRegistryTests.A_new_window_is_added_and_is_on_top`, `WindowRegistryTests.A_closed_window_is_removed`, `WindowRegistryTests.Focus_moves_a_window_to_the_top`, `WindowRegistryTests.A_minimised_window_stays_tracked`, `WindowRegistryTests.Windows_that_get_no_paper_are_not_tracked` | That Windows sends the events the fake sends, in that order |
| 5 | Tracking and stale handles | `WindowRegistryTests.A_handle_reused_by_another_program_is_a_new_window`, `RecoveryTests.A_handle_that_now_belongs_to_another_program_is_not_touched`, `RecoveryTests.A_window_that_has_closed_is_counted_as_gone`, `PaperShellTests.Commands_for_a_window_that_has_gone_say_so`, `DeskDirectorRecoveryTests.A_window_that_a_different_program_now_has_under_the_same_number_is_left_alone` | Real handle reuse, which is rare and cannot be forced |
| 6 | Restoring windows, normal and maximised | `PaperShellTests.Reopening_restores_and_brings_the_window_to_the_front`, `PaperShellTests.Opening_out_and_refolding_keep_their_own_sizes`, `PaperShellTests.A_window_folded_while_opened_out_comes_back_opened_out`, `RecoveryTests.Restoring_brings_back_the_same_window_that_was_folded` | That `WM_SYSCOMMAND` posted to every kind of program minimises, restores and maximises it the way the fake does. Some programs ignore it |
| 7 | Drawer persistence | `DrawerStoreTests.Unpinning_and_reordering_work_and_are_remembered`, `DrawerStoreTests.A_pin_is_only_ever_started_if_the_start_menu_still_lists_that_program`, `DrawerStoreTests.A_hand_edited_file_is_cleaned_when_it_is_read`, `DrawerPanelTests` | Starting a real program |
| 8 | Calendar persistence | `CalendarStoreTests.Everything_is_remembered_across_runs`, `CalendarStoreTests.A_hand_edited_file_has_what_cannot_be_used_left_out`, `CalendarStoreTests.Reminders_fall_due_between_two_moments_and_only_once`, `CalendarStoreTests.A_clock_set_back_does_not_repeat_reminders`, `CalendarPanelTests` | The real clock, time zones and daylight-saving changes (the store works in the times it is given) |
| 9 | Memo persistence | `MemoStoreTests.Typing_is_saved_a_moment_after_the_last_keystroke_and_not_before`, `MemoStoreTests.Closing_or_exiting_flushes_what_is_waiting`, `MemoStoreTests.The_page_being_read_and_the_pages_are_remembered`, `MemoStoreTests.Text_in_other_scripts_and_emoji_survives_a_round_trip`, `MemoPanelTests`, `TextEditorTests` | A real input method editor (IME) and the real clipboard |
| 10 | Hotkey registration and cleanup | `HotkeyTests.A_chord_needs_a_modifier_and_a_key_that_is_not_itself_a_modifier`, `ShortcutBindingsTests.A_chord_another_program_holds_is_taken_not_registered_and_left_alone`, `ShortcutBindingsTests.Disposing_gives_every_chord_back_and_later_presses_are_ignored`, `DeskDirectorShortcutTests.The_five_chords_are_registered_at_start_one_for_each_piece_of_furniture`, `DeskDirectorShortcutTests.A_chord_another_program_holds_is_left_alone_and_the_person_is_told_once`, `DeskDirectorShortcutTests.The_chords_are_given_back_when_the_desk_ends` | The real `RegisterHotKey`: which chords Windows refuses, and the keyboard layouts where AltGr counts as Ctrl+Alt |
| 11 | Multi-monitor geometry | `DeskDirectorPresenceTests.A_screen_that_is_plugged_in_gets_a_desk_and_one_that_is_unplugged_loses_it`, `DeskDirectorPresenceTests.A_screen_that_changes_size_gets_a_desk_of_the_new_size`, `PaperLayoutTests.A_window_lost_between_two_screens_goes_to_the_nearer`, `PaperLayoutTests.A_window_lost_off_the_screen_is_brought_back_and_one_in_view_is_left`, `LetterSlipsTests.The_slip_goes_on_the_screen_the_person_is_working_on_else_the_main_one`, `CardLayoutTests.Every_card_is_whole_on_the_screen_and_clear_of_the_drawer` | Real monitors: negative coordinates, a primary screen that is not at the left, hot-plugging |
| 12 | DPI scaling | `PaperLayoutTests.The_margins_grow_with_the_dpi`, `LetterSlipsTests.The_slip_grows_with_the_text_size_and_with_the_scale_of_the_screen`, `DeskDirectorWarmUpTests.The_wood_is_made_for_the_main_screen_at_the_size_its_pixels_need`, `DeskSurfaceTests`, `CameraRigTests`, `ResamplerTests` | **Mixed scales on real hardware**; Windows' own rounding of window rectangles |
| 13 | Renderer fallback selection | `QualityProfileTests.Left_to_choose_the_desk_takes_the_level_the_computer_can_keep_up_with`, `QualityProfileTests.A_remote_desktop_session_always_gets_the_plain_level_whatever_the_computer`, `QualityProfileTests.The_plain_level_is_only_ever_reached_on_a_remote_connection_or_by_choice_never_by_a_slow_computer`, `QualityGovernorTests`, `RoomFailureTests.A_room_that_cannot_be_drawn_is_reported_in_the_post_box_and_the_desk_carries_on` | Real machines' speed: the only measurement is that the 1920 × 1080 room took about 4 s on the two-core virtual machine used here. There is no GPU path to fall back from |
| 14 | Installer and uninstall (where possible) | `ScriptSafetyTests.The_install_is_for_the_current_user_only_with_no_elevation`, `ScriptSafetyTests.The_installer_and_the_uninstaller_make_and_remove_the_same_things`, `ScriptSafetyTests.The_uninstaller_keeps_the_persons_files_unless_told_otherwise`, `ScriptSafetyTests.The_uninstaller_asks_the_desk_to_quit_and_bring_windows_back_before_it_removes_anything`, `ScriptSafetyTests.The_install_only_replaces_a_folder_that_is_empty_or_an_earlier_install_of_the_program`, `PowerShellShapeTests` | **Static checks of the script text only.** No script was run, the Inno Setup file was never compiled, no install or uninstall has happened. Section 6 is how to find out |
| 15 | Graceful shutdown | `DeskDirectorRecoveryTests.Quitting_unfolds_the_windows_the_desk_folded_and_marks_the_ending_clean`, `DeskDirectorRecoveryTests.Quitting_twice_is_the_same_as_quitting_once`, `DeskDirectorRecoveryTests.Disposing_without_a_quit_command_still_unfolds_and_marks_the_ending_clean`, `ProgramMainTests.A_start_and_an_ordinary_end_leave_nothing_behind_on_the_screen`, `ProgramMainTests.A_second_copy_asks_the_running_desk_to_go_away_and_the_desk_quits` | Real overlays being destroyed, real tray icon removal, a sign-out in progress |
| 16 | Recovery from a terminated native application (and from the desk's own failure) | `AcceptanceTests.A_program_that_ends_while_it_is_folded_leaves_no_card_and_no_complaint`, `DeskDirectorRecoveryTests.A_window_that_is_gone_is_not_a_problem`, `DeskDirectorRecoveryTests.A_window_left_folded_by_a_run_that_ended_badly_is_unfolded_at_the_next_start`, `ProgramMainTests.A_failure_in_the_loop_ends_the_desk_properly_writes_a_report_and_tells_the_person`, `ProgramMainTests.After_a_failure_a_window_the_journal_still_lists_is_brought_back`, `ProgramMainTests.A_failure_on_another_thread_writes_the_report_and_brings_windows_back_from_the_journal`, `ProgramMainTests.A_rescue_that_itself_fails_does_not_hide_the_original_problem` | A genuine crash or `End task` (section 5, part F, does these by hand) |
| 17 | Exit to the normal Windows desktop | `AcceptanceTests.Ending_the_desk_while_windows_are_folded_leaves_the_computer_as_it_was`, `AcceptanceTests.The_whole_program_starts_folds_a_window_and_when_asked_to_quit_brings_it_back_and_leaves_nothing_on_the_screen`, `ProgramMainTests.Restore_windows_with_no_desk_running_unfolds_what_the_journal_lists_and_starts_no_desk`, `ProgramMainTests.Restore_windows_when_the_desk_is_stuck_does_it_from_the_journal_after_the_desk_stays_silent`, `RestoreFromJournalFileTests` | That the taskbar, Explorer and the other programs really look as before. The fake cannot say |

The brief's other two requirements: the **Release build** (the verification matrix in
[ARCHITECTURE.md](ARCHITECTURE.md#verification-matrix) says what was compiled, and how) and the
**end-to-end acceptance** (section 4 here).

---

## 4. The end-to-end acceptance walk

**Over fakes (runs with the tests).** `AcceptanceTests` has four tests. Each starts the desk beside
three ordinary programs that are already open, on a fake Windows, and drives it **with the pointer**
(resting on a sheet's corner until it lifts, then pressing a printed row), not by calling methods.
Three work at the level of the desk; the fourth starts from the program's real entry point
(`ProgramMain.Run`, the same one `WalnutDesk.exe` uses):

- `AcceptanceTests.A_window_is_folded_unfolded_from_its_card_and_discarded_and_the_shell_works_throughout`:
  every program gets paper and nothing of theirs is moved; a fourth program is opened and gets paper;
  *Fold* minimises it (it is not closed), its paper goes, a card appears on the desk and the recovery
  journal lists it; the other programs are as they were and the drawer opens and shuts; pressing the
  card brings the program back and the journal forgets it; *Discard* sends a close request (and no
  command that kills or terminates anything), and when the program has closed its paper is gone;
  at the end everything is exactly as it was before the desk started, and no "problem" letter was
  written. (A program that **refuses** the close request is kept, never forced:
  `PaperShellTests.A_program_that_keeps_its_window_open_is_never_forced_and_the_sheet_stops_looking_discarded`.)
- `AcceptanceTests.Ending_the_desk_while_windows_are_folded_leaves_the_computer_as_it_was`: two
  programs folded, the desk quits, both are open where they were, no overlay, icon or chord is left,
  and the journal says the ending was clean;
- `AcceptanceTests.A_program_that_ends_while_it_is_folded_leaves_no_card_and_no_complaint`;
- `AcceptanceTests.The_whole_program_starts_folds_a_window_and_when_asked_to_quit_brings_it_back_and_leaves_nothing_on_the_screen`:
  a second copy of the program is started with `--quit`, the first hears it, and it ends with exit
  code 0 and nothing left.

**On a real desktop (never run).** `scripts\acceptance.ps1` starts the desk with its own temporary
data folder (so your settings are not touched) and a **disposable test program**
(`tools\AcceptanceApp`: one ordinary window whose title carries a counter that goes up twice a
second, which ends when asked to close, and which can refuse the first close request, the way a
program with unsaved work does). It then checks, from outside:

1. the test program **keeps running while its paper is folded** (the counter keeps going) and is
   back when unfolded;
2. **Discard is only a polite request** to close, and a program that refuses is not ended from
   outside;
3. when the desk ends, the programs are as they were, the **taskbar and Explorer are untouched**,
   and **no desk process is left**.

The steps that need a pointer (folding a sheet by its corner, pressing a card) are done by you; the
script says what to press and checks the result.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\acceptance.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\acceptance.ps1 -NonInteractive
```

The only programs this script ends are the disposable test programs it started itself, and only if
they do not close when asked.

---

## 5. A first run on a real Windows 11 PC: a checklist

Do this on a computer or account where nothing is at stake, with your work saved. **Parts A to G are
safe to do in order.** For each line: do the thing, check what you see, and note anything different.
Every way back to the ordinary desktop is in [TROUBLESHOOTING.md](TROUBLESHOOTING.md), section 1.

**A. Before you start**

- [ ] You know where Task Manager is (Ctrl+Shift+Esc) and have read section 1 of the troubleshooting
      guide.
- [ ] Start the first time with a data folder of its own, so nothing here mixes with real notes:
      `WalnutDesk.exe --data "%TEMP%\walnut-test"`.
- [ ] `reg query HKCU\Software\Microsoft\Windows\CurrentVersion\Run` shows **no** Walnut Desk value
      (Start with Windows is off until you turn it on).

**B. First start**

- [ ] The first-run setup appears. It can be finished, or put away with *Not now* (it comes back at
      the next start). A rough picture of the room is shown first, then the finished one (a few
      seconds on a large screen).
- [ ] The room appears on **every** monitor. **The taskbar is still there and works**; so do the Start
      menu, search and the clock.
- [ ] The notification-area icon is there (maybe under the **^**). Its menu has *Put the desk away*,
      *Unfold all my windows* and *Quit*.
- [ ] **Escape** sends the desk behind your windows. *Put the desk away* shows the normal desktop
      again, with your wallpaper and icons.
- [ ] CPU use of `WalnutDesk.exe` is close to nothing when idle (Task Manager). It should be: nothing
      polls.

**C. Windows and paper** (open Notepad, File Explorer, a browser, Calculator and Settings)

- [ ] Which windows get paper? Note which do not. (Programs run as administrator, full-screen
      windows, tool windows and pop-ups should not; see
      [WINDOWS_LIMITATIONS.md](WINDOWS_LIMITATIONS.md), section 3. **Store apps may behave
      differently**: write down what you see.)
- [ ] The sheet sits **under** the program's window and its folded corner **over** it. Nothing
      covers controls. In particular the corner **never lies over the program's own minimise,
      maximise and close buttons**: with room above the window, the strip is in the paper's header
      band and ends at the window's top edge; with none (a window against the top of the screen, or
      maximised) it is along the window's lower right. Press the program's own buttons with the
      strip out: they work, and nothing here steals the click.
- [ ] Clicks and typing reach the program normally, including near the window's edge. The transparent
      parts of the paper let the pointer through.
- [ ] **Fold** (the corner): the window is minimised and the program keeps running (play a video,
      or run `tools\AcceptanceApp` and watch the counter in its title, which shows when you hover
      over its taskbar button). Its taskbar button is still there. A card for it appears on the desk and in the drawer's *Folded on the
      desk* list.
- [ ] **Unfold** from the card (and from the drawer list): the window returns where it was, in front.
- [ ] **Refold / Unfold** (maximise and restore) remember each size. Windows' own Snap still works.
- [ ] **Discard** on Notepad with unsaved text: Notepad asks whether to save. Nothing is closed behind
      your back. Choosing *Cancel* leaves the sheet and the window as they were.
- [ ] Drag a sheet by its header: Windows' own move starts and Snap layouts behave. Resize by an edge.
- [ ] Close a program normally while it is folded: its card goes away, with no error.
- [ ] Start Notepad **as administrator**: no paper, nothing breaks.
- [ ] Put a browser in full screen (F11) and play a video: no paper, nothing drawn over it. Then make
      a calendar reminder fall due during it: **no slip and no bell**; the letter is in the post box
      afterwards.
- [ ] Move a window between two monitors of different scale (if you have them): the paper stays
      aligned. Unplug one monitor: windows that were on it come back onto a screen.
- [ ] Switch virtual desktops (Win+Ctrl+Right): **expected gap**, the room may be missing on the
      other desktop. Note what you see.

**D. Shortcut keys**

- [ ] `Ctrl+Alt+D`, `A`, `N`, `C`, `M` open the drawer, bookshelf, post box, Control Panel and memo
      pad; the same chord again puts it away. (INSTALLATION.md, section 8.)
- [ ] Hold one chord with another program (any program that registers a global hotkey): the desk
      leaves it alone and says so **once** in the post box.
- [ ] **Win+L** locks; Ctrl+Alt+Delete works. The desk is unchanged on coming back; no slip is stuck
      on the screen.

**E. Panels and what they keep**

- [ ] **Drawer**: pin a program; quit and start the desk; the pin is there and starts the program.
- [ ] **Bookshelf and ALL APPS**: your Start Menu programs are listed in the right binders; starting
      one works. Nothing starts that is not in the Start Menu.
- [ ] **Memo pad**: type, *Quit*, start again: the text is there. Type, then **End task** the desk
      straight away: at most the last moment of typing is lost.
- [ ] **Calendar**: an event with a reminder two minutes ahead gives one letter, once, and a slip
      if slips are on.
- [ ] **Post box**: only the desk's own letters are in it. Open, mark and delete them.
- [ ] **Control Panel**: the volume slider changes the real volume and follows the Windows volume
      flyout; mute works; network shows the right state and *Network settings* opens Windows' page
      (so do *Bluetooth settings*, *Sound settings* and *Display settings*); Bluetooth says
      *Present* or *None*; brightness works on a laptop or says it does not;
      the lamp changes the **room's** lamp, not the screen. *Lock* asks, then locks. *Sign out*,
      *Restart* and *Shut down* each **ask first** and are never forced (try them only with
      everything saved, and cancel at least once).
- [ ] **Settings notebook**: 14 categories; *Reduce motion*, *Text size* and *High contrast* change
      the desk. Turn on Windows' own high-contrast theme and animation setting and see the desk
      follow. *Diagnostics* lists the quality level, the 3D furniture, "Windows says not to interrupt"
      and any shortcut that does not work.
- [ ] **3D furniture** (drawer, bookshelf, post box, Control Panel): open each one. For a moment
      after the very first opening the panel may be drawn flat (the desk draws the four pieces in
      the background a few seconds after it starts, so usually it is ready at once); then the
      furniture is there with its soft shadow: the console's keys, dial and sliders are real parts
      of a metal console, the binders stand on planks, the post box has a slot with a flap. **Every
      control must work exactly where it is drawn**: press the keys on the console where they look,
      drag the dial, open a binder by its spine. Note how long the first drawing took
      (*Diagnostics*, the *3D furniture* line). In *Compatibility* quality, in a remote session and
      in Windows high contrast the panels must stay flat: that is by design.
- [ ] Keyboard only: Tab and Shift+Tab move through a panel; Escape puts it away.

**F. Ending and recovering** (the drills that matter most)

- [ ] **Quit** from the tray icon with a window folded: the window comes back first.
- [ ] Fold a window, then **End task** `WalnutDesk.exe` in Task Manager. The window stays minimised
      and the program keeps running. Run `WalnutDesk.exe --restore-windows`: it comes back, and no
      desk starts. (Or start the desk: a letter says what was recovered.)
- [ ] Sleep and wake, lock and unlock, sign out and in: the desk is as it was, or (after a sign-out)
      not running unless you turned on Start with Windows.
- [ ] **Start with Windows**: turn it on in *Startup*; the Run value appears; sign out and in; the
      desk comes up after the shell. Turn it off; the value goes.

**G. Afterwards**

- [ ] `%TEMP%\walnut-test\logs\WalnutDesk.log` has no errors that matter. If something went wrong,
      TROUBLESHOOTING.md, section 12, says what to send. Read a crash report before sharing it: it
      can contain file names.

---

## 6. Trying a package on another computer: a checklist

Nothing the packaging scripts make has been tried on a computer other than the one it was made
on, and none of it has been run. Do this before handing a package to anyone. Use a clean Windows 11
user account, ideally a virtual machine you can roll back, **without** the .NET SDK.

- [ ] `scripts\package.ps1` finishes and its closing list says what it made **and what it did not
      make, and why**.
- [ ] On the other computer, `Get-FileHash <file> -Algorithm SHA256` matches `SHA256SUMS.txt`.
- [ ] **SmartScreen says the publisher is unknown.** That is expected: nothing is signed. Do not
      turn SmartScreen or Defender off to get past it; if Defender blocks the file, say so in your
      report.
- [ ] **Portable zip**: unpack somewhere you can write (not `Program Files`). Run `WalnutDesk.exe`.
      Its data appears in `WalnutDeskData\` beside it and **nothing** appears under
      `%LOCALAPPDATA%\WalnutDesk`.
- [ ] **Setup zip**: unpack, run `install.ps1 -WhatIf` first (it changes nothing and says what it
      would do), then `install.cmd`. It never asks for administrator rights. Afterwards: the folder
      `%LOCALAPPDATA%\Programs\WalnutDesk`, the Start Menu shortcut *Walnut Desk*, and an *Installed
      apps* entry exist. Then do parts B to F of section 5.
- [ ] **A computer with no .NET installed**: a self-contained package runs. A framework-dependent
      one (`-FrameworkDependent`) says it needs the .NET runtime, and installing that is enough.
- [ ] **Installing over an earlier install** keeps the settings, notes and calendar. It does not
      replace a folder that holds anything else.
- [ ] **A second Windows account** on the same computer has its own settings and its own desk.
- [ ] **Uninstall** (*Installed apps*, or `uninstall.ps1 -WhatIf` then without): the shortcut, the
      entry and the program folder go; the settings, notes and calendar **stay** unless you said
      `-RemoveUserData`; the Start with Windows value goes if it started this program; windows the
      desk had folded were brought back first.
- [ ] **`setup.exe`** (only if you have Inno Setup 6): `installer\WalnutDesk.iss` has never been
      compiled, so expect to fix it. It should do what the install script does, per user, with no
      administrator prompt.
- [ ] When you have finished, leave the computer as you found it: no desk running, no value under
      `HKCU\...\Run`, no leftover folder.

---

## 7. Other checks that keep the rules in the brief true

These are also ordinary tests, and they fail if the program drifts away from a promise.

| Promise | Test |
| --- | --- |
| The program calls only the 134 Windows functions that were reviewed, and nothing that watches keys, injects input, reads other programs' memory, captures windows, ends processes or reaches the network | `NativeSurfaceTests` (the list must equal the reviewed one; a forbidden-name guard; libraries that ship with Windows) |
| Structures passed to Windows have the sizes and offsets the SDK headers give | `NativeLayoutTests` (derived by hand; no Windows compiler checked them) |
| Which windows get paper, and why not the others | `WindowFilterTests` (one case for each row of the table in [WINDOWS_LIMITATIONS.md](WINDOWS_LIMITATIONS.md)) |
| Letters wait while Windows says not to interrupt, and while the screen is locked | `DeskDirectorLetterTests.A_letter_that_arrives_while_the_screen_is_locked_shows_no_slip_and_waits_in_the_post_box`, `DeskDirectorLetterTests.No_slip_and_no_bell_while_windows_says_a_full_screen_program_or_a_presentation_is_in_front_but_the_letter_is_kept` |
| Programs with more rights and full-screen windows get no paper | `PaperFramesTests.Programs_with_more_rights_and_full_screen_ones_get_no_paper` |
| The paper's corner never lies over the program's own minimise, maximise and close buttons, whatever the window's size, place and screen scale; a window against the top of the screen gets it at the lower right; one too short for it gets none | `PaperLayoutTests.The_corner_never_lies_over_the_programs_own_title_bar_at_any_size_place_or_dpi`, `PaperLayoutTests.A_window_against_the_top_of_the_screen_has_its_corner_at_the_lower_right_instead`, `PaperLayoutTests.A_window_too_short_for_a_corner_that_keeps_clear_of_its_title_bar_gets_none`, `PaperFramesTests.The_raised_corner_never_covers_the_programs_own_title_bar_buttons`, `PaperFramesTests.The_corner_moves_to_the_lower_right_when_the_window_is_dragged_to_the_top_and_back_when_it_leaves` |
| The 3D furniture is drawn in perspective, by the processor, with its parts where the controls are; it is made off the interface thread, never twice for the same thing, is given up on if it cannot be made, and is not made at all in the plain quality level or in high contrast; the drawer and the bookcase are made of the wood chosen in Settings | `StageCameraTests`, `StageSceneTests` and `StageTracerTests` (the camera, the scene and the tracer), `FurnitureStudioTests`, `FurnitureSetTests` (which part stands where in each of the four pieces, and the wood), `FurniturePanelTests` (each panel on its picture, the flat fallbacks, the wood from the settings, and with the real renderer the Control Panel's keys and dial and the bookshelf's binders under the widgets that work them) |
| A panel standing on its own 3D furniture carries its own shadow, and the desk puts no rectangle of shadow under it; the warm-up draws the four pieces in advance so the first opening is quick; the Diagnostics page says what was drawn | `PanelHostTests.A_panel_that_draws_its_own_shadow_is_not_given_the_soft_rectangle_under_it_and_is_again_when_it_stops`, `PanelHostTests.A_real_panel_on_its_3D_furniture_has_no_soft_rectangle_under_it_and_a_flat_one_has`, `DeskDirectorFurnitureTests` |
| The scripts never use the network, never replace the shell or touch security, never end a process except the acceptance script's own test program, and install for the current user only | `ScriptSafetyTests` (17) |
| The scripts are not obviously broken (brackets, strings, here-strings) | `PowerShellShapeTests` (a lint, not a parser: it proves shape, not function) |
| The launcher starts no program, uses no network and writes nothing, calls only the Windows functions on its list, hands the .NET host what Microsoft's launcher does, speaks only before the host is reached, and agrees with the program on the exit code; the build scripts keep to `Branding.props` and check what they made; the test build is labelled for what it is | `LauncherSourceTests` (13) |
| The GitHub workflow can only read the repository, starts only on a button or a version tag, runs only this repository's scripts and three first-party actions, uses no secrets or outside text, and collects the files the scripts write | `GitHubWorkflowTests` (5) |
| The documentation names files that exist, its links are not broken, the tests it names are real, and the number of tests it reports is the number there are | `DocumentationTests` |

---

## 8. What the tests do not cover

- **Anything that calls Windows at run time**: overlays, event hooks, hotkeys, the tray icon, the
  clipboard, input methods, audio, power, brightness, the Start Menu, the start-up value.
  They compile; they have never run.
- **The assumptions in the fakes.** `FakeWindowSystem` and `FakePlatform` encode what I understand
  Windows to do: that `WM_SYSCOMMAND` minimises a window; that a minimised window's rectangle is
  small and off screen; that window events arrive for creation, destruction, minimising, moving and
  focus; that z-order requests are obeyed; that a close request may be refused; that transparent
  pixels of a layered window let the pointer through; that `SHQueryUserNotificationState` says
  "busy" for a full-screen program. A test that passes shows only that the program agrees with the
  fake. **These are the first things to look at on a real PC.**
- **The launcher on Windows, and the real .NET host.** `selftest.sh` runs it under Wine against a stand-in
  (section 2.3). And **the GitHub workflow**, which has never run on GitHub: its tests check its shape.
- **Real xUnit**, the **real PowerShell scripts**, the **Inno Setup file**, the **disposable test
  program's window**, **mixed-DPI hardware**, **screen readers** (there is no UI Automation
  provider), **GPU rendering** (there is none), and **how the sounds sound** (they were measured, not
  listened to).
- **Long runs.** Nothing ran for hours; leaks, handle growth and log growth over days are
  untested, though the room cache, the icon cache, the log and the crash reports are all bounded
  by design.
- **Other versions of Windows** than 11 (the program refuses to start before Windows 10 version
  1809 and nothing was checked for Windows 10), and **ARM64**.
