using WalnutDesk.Core;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Windows;
using WalnutDesk.Desktop.Recovery;
using WalnutDesk.Desktop.Startup;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Integration.Tests;

public class LauncherTests
{
    /// <summary>The desk that is running, as the second copy sees it: it hears the command on the try after the first <see cref="FailFirst"/> ones.</summary>
    private sealed class Line
    {
        public int FailFirst { get; init; }
        public List<DeskCommand> Sent { get; } = new();
        public List<TimeSpan> Waits { get; } = new();

        public bool Send(DeskCommand command)
        {
            Sent.Add(command);
            return Sent.Count > FailFirst;
        }
    }

    private static LaunchDecision Decide(Line line, bool running, params string[] args) =>
        Launcher.Decide(StartupArguments.Parse(args), running, line.Send, line.Waits.Add);

    [Fact]
    public void Help_is_answered_with_the_usage_and_nothing_is_started()
    {
        var line = new Line();
        var d = Decide(line, running: true, "--help");
        Assert.Equal(LaunchAction.ShowText, d.Action);
        Assert.Equal(ExitCodes.Ok, d.ExitCode);
        Assert.Equal(StartupArguments.Usage, d.Text);
        Assert.Empty(line.Sent);
    }

    [Fact]
    public void The_version_is_answered_with_the_product_and_its_version()
    {
        var d = Decide(new Line(), running: false, "--version");
        Assert.Equal(LaunchAction.ShowText, d.Action);
        Assert.Equal(ExitCodes.Ok, d.ExitCode);
        Assert.Contains(Branding.ProductName, d.Text!);
        Assert.Contains(Branding.Version, d.Text!);
    }

    [Fact]
    public void A_command_line_that_is_wrong_is_refused_with_the_problem_and_the_usage_even_when_a_desk_runs()
    {
        var line = new Line();
        var d = Decide(line, running: true, "--show", "--format-disk");
        Assert.Equal(LaunchAction.ShowText, d.Action);
        Assert.Equal(ExitCodes.BadCommandLine, d.ExitCode);
        Assert.True(d.IsError, "a wrong command line is an error");
        Assert.Contains("--format-disk", d.Text!);
        Assert.Contains(StartupArguments.Usage, d.Text!);
        Assert.Empty(line.Sent);
    }

    [Fact]
    public void Without_a_desk_running_the_program_becomes_the_desk()
    {
        var line = new Line();
        var d = Decide(line, running: false);
        Assert.Equal(LaunchAction.RunDesk, d.Action);
        Assert.Equal(DeskCommand.None, d.Command);
        Assert.Empty(line.Sent);
    }

    [Fact]
    public void A_command_given_at_start_is_carried_out_once_the_desk_is_up()
    {
        var d = Decide(new Line(), running: false, "--drawer");
        Assert.Equal(LaunchAction.RunDesk, d.Action);
        Assert.Equal(DeskCommand.ToggleDrawer, d.Command);
    }

    [Fact]
    public void Windows_starting_the_program_at_sign_in_starts_the_desk()
    {
        Assert.Equal(LaunchAction.RunDesk, Decide(new Line(), running: false, "--startup").Action);
        Assert.Equal(LaunchAction.RunDesk, Decide(new Line(), running: false, "--hidden").Action);
    }

    [Theory]
    [InlineData("--quit")]
    [InlineData("--hide")]
    public void Asking_a_desk_that_is_not_there_to_go_away_is_not_a_reason_to_start_one(string arg)
    {
        var line = new Line();
        var d = Decide(line, running: false, arg);
        Assert.Equal(LaunchAction.NothingToDo, d.Action);
        Assert.Equal(ExitCodes.Ok, d.ExitCode);
        Assert.Contains("No desk is running", d.Text!);
        Assert.Empty(line.Sent);
    }

    [Fact]
    public void Starting_the_program_by_hand_while_the_desk_runs_brings_the_desk_forward()
    {
        var line = new Line();
        var d = Decide(line, running: true);
        Assert.Equal(LaunchAction.PassedToRunningDesk, d.Action);
        Assert.Equal(DeskCommand.ShowDesk, d.Command);
        Assert.Equal(new[] { DeskCommand.ShowDesk }, line.Sent);
    }

    [Theory]
    [InlineData("--startup")]
    [InlineData("--hidden")]
    public void Windows_starting_the_program_again_does_not_pull_a_running_desk_to_the_front(string arg)
    {
        var line = new Line();
        var d = Decide(line, running: true, arg);
        Assert.Equal(LaunchAction.NothingToDo, d.Action);
        Assert.Equal(ExitCodes.Ok, d.ExitCode);
        Assert.Empty(line.Sent);
    }

    [Fact]
    public void Every_command_word_reaches_the_running_desk_as_exactly_that_command()
    {
        var checkedAny = 0;
        foreach (var command in Enum.GetValues<DeskCommand>())
        {
            if (command is DeskCommand.None or DeskCommand.RestoreWindows) continue;
            var line = new Line();
            var d = Decide(line, running: true, "--" + DeskCommands.ToSwitch(command));
            Assert.Equal(LaunchAction.PassedToRunningDesk, d.Action);
            Assert.Equal(new[] { command }, line.Sent);
            checkedAny++;
        }
        Assert.True(checkedAny >= 10, "the commands were all tried");
    }

    [Fact]
    public void A_desk_that_is_slow_to_listen_is_tried_again_after_a_pause()
    {
        var line = new Line { FailFirst = 3 };
        var d = Decide(line, running: true, "--drawer");
        Assert.Equal(LaunchAction.PassedToRunningDesk, d.Action);
        Assert.Equal(4, line.Sent.Count);
        Assert.Equal(3, line.Waits.Count);
        Assert.All(line.Waits, w => Assert.Equal(Launcher.Pause, w));
    }

    [Fact]
    public void A_desk_that_never_answers_ends_with_its_own_exit_code_and_says_how_to_get_the_windows_back()
    {
        var line = new Line { FailFirst = int.MaxValue };
        var d = Decide(line, running: true, "--drawer");
        Assert.Equal(LaunchAction.RunningDeskDidNotAnswer, d.Action);
        Assert.Equal(ExitCodes.DeskDidNotAnswer, d.ExitCode);
        Assert.Equal(Launcher.Attempts, line.Sent.Count);
        Assert.Equal(Launcher.Attempts - 1, line.Waits.Count);
        Assert.Contains("--restore-windows", d.Text!);
        Assert.Contains("Task Manager", d.Text!);
    }

    [Fact]
    public void Restoring_windows_is_asked_of_the_running_desk_first()
    {
        var line = new Line();
        var d = Decide(line, running: true, "--restore-windows");
        Assert.Equal(LaunchAction.PassedToRunningDesk, d.Action);
        Assert.Equal(new[] { DeskCommand.RestoreWindows }, line.Sent);
    }

    [Fact]
    public void Restoring_windows_with_no_desk_running_is_done_in_this_copy_from_the_journal()
    {
        var line = new Line();
        var d = Decide(line, running: false, "--restore-windows");
        Assert.Equal(LaunchAction.RestoreWindowsHere, d.Action);
        Assert.Empty(line.Sent);
    }

    [Fact]
    public void Restoring_windows_when_the_desk_is_stuck_is_done_in_this_copy_after_it_stays_silent()
    {
        var line = new Line { FailFirst = int.MaxValue };
        var d = Decide(line, running: true, "--restore-windows");
        Assert.Equal(LaunchAction.RestoreWindowsHere, d.Action);
        Assert.Equal(ExitCodes.Ok, d.ExitCode);
        Assert.Equal(Launcher.Attempts, line.Sent.Count);
    }

    [Fact]
    public void A_data_folder_does_not_change_what_is_decided()
    {
        var line = new Line();
        var d = Decide(line, running: true, "--data", "/somewhere/else", "--show");
        Assert.Equal(LaunchAction.PassedToRunningDesk, d.Action);
        Assert.Equal(new[] { DeskCommand.ShowDesk }, line.Sent);
    }
}

public class StartupCommandBuilderTests
{
    private static readonly string Exe = Path.Combine(Path.DirectorySeparatorChar.ToString(), "opt", "walnut", "WalnutDesk.exe");

    [Fact]
    public void The_command_is_the_quoted_path_of_the_program_and_the_startup_flag()
    {
        Assert.Equal($"\"{Exe}\" --startup", StartupCommandBuilder.Build(Exe, null));
    }

    [Fact]
    public void A_data_folder_given_on_the_command_line_is_kept_so_a_portable_copy_starts_with_its_own_data()
    {
        var folder = Path.Combine(Path.DirectorySeparatorChar.ToString(), "usb", "walnut data");
        Assert.Equal($"\"{Exe}\" --startup --data \"{folder}\"", StartupCommandBuilder.Build(Exe, folder));
    }

    [Fact]
    public void A_closing_separator_is_left_off_the_folder_so_it_cannot_escape_the_quote()
    {
        var folder = Path.Combine(Path.DirectorySeparatorChar.ToString(), "usb", "walnut");
        Assert.Equal($"\"{Exe}\" --startup --data \"{folder}\"", StartupCommandBuilder.Build(Exe, folder + "\\"));
        Assert.Equal($"\"{Exe}\" --startup --data \"{folder}\"", StartupCommandBuilder.Build(Exe, folder + "/"));
    }

    [Fact]
    public void A_drive_root_ending_in_a_backslash_cannot_be_put_in_quotes_so_there_is_no_command()
    {
        Assert.Equal(string.Empty, StartupCommandBuilder.Build(Exe, @"C:\"));
    }

    [Fact]
    public void The_command_always_starts_with_the_quoted_path_which_is_what_the_registry_writer_insists_on()
    {
        var command = StartupCommandBuilder.Build(Exe, null);
        Assert.True(command[0] == '"', "starts with a quote");
        Assert.Equal(Exe, command.Substring(1, command.IndexOf('"', 1) - 1));
    }

    [Fact]
    public void A_capital_exe_is_still_a_program()
    {
        var path = Path.Combine(Path.DirectorySeparatorChar.ToString(), "opt", "WALNUTDESK.EXE");
        Assert.Equal($"\"{path}\" --startup", StartupCommandBuilder.Build(path, null));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("WalnutDesk.exe")]
    [InlineData("relative/WalnutDesk.exe")]
    public void A_path_that_is_not_complete_gives_no_command(string? path)
    {
        Assert.Equal(string.Empty, StartupCommandBuilder.Build(path, null));
    }

    [Theory]
    [InlineData("/opt/walnut/WalnutDesk.dll")]
    [InlineData("/opt/walnut/WalnutDesk")]
    [InlineData("/usr/share/dotnet/dotnet.exe")]
    [InlineData("/usr/share/dotnet/DOTNET.EXE")]
    public void Only_a_program_of_its_own_can_be_started_at_sign_in_never_the_runtime_that_hosts_it(string path)
    {
        Assert.Equal(string.Empty, StartupCommandBuilder.Build(path, null));
    }

    [Theory]
    [InlineData("/opt/wal\"nut/WalnutDesk.exe")]
    [InlineData("/opt/%TEMP%/WalnutDesk.exe")]
    [InlineData("/opt/wal\tnut/WalnutDesk.exe")]
    public void A_path_that_a_command_line_could_not_hold_safely_gives_no_command(string path)
    {
        Assert.Equal(string.Empty, StartupCommandBuilder.Build(path, null));
    }

    [Theory]
    [InlineData("/usb/wal\"nut")]
    [InlineData("/usb/%APPDATA%")]
    public void The_same_goes_for_the_data_folder(string folder)
    {
        Assert.Equal(string.Empty, StartupCommandBuilder.Build(Exe, folder));
    }
}

public class SingleInstanceTests
{
    private static T OnAnotherThread<T>(Func<T> work) => Task.Run(work).GetAwaiter().GetResult();

    private static string UniqueName() => SingleInstance.NameForSession(-Random.Shared.Next(100_000, int.MaxValue));

    [Fact]
    public void The_name_belongs_to_the_product_and_to_the_session()
    {
        Assert.Contains(Branding.InstanceName, SingleInstance.NameForSession(1));
        Assert.NotEqual(SingleInstance.NameForSession(1), SingleInstance.NameForSession(2));
    }

    [Fact]
    public void The_first_copy_takes_the_lock_and_a_second_one_is_told_it_is_taken()
    {
        var name = UniqueName();
        using var first = SingleInstance.TryAcquire(name);
        Assert.NotNull(first);
        Assert.Null(OnAnotherThread(() => SingleInstance.TryAcquire(name)));
    }

    [Fact]
    public void Another_session_or_another_name_is_a_different_desk()
    {
        using var first = SingleInstance.TryAcquire(UniqueName());
        Assert.NotNull(first);
        var other = OnAnotherThread(() =>
        {
            using var second = SingleInstance.TryAcquire(UniqueName());
            return second is not null;
        });
        Assert.True(other, "a different name can be taken");
    }

    [Fact]
    public void The_lock_is_free_again_once_the_first_copy_lets_go()
    {
        var name = UniqueName();
        var first = SingleInstance.TryAcquire(name);
        Assert.NotNull(first);
        first!.Dispose();
        var taken = OnAnotherThread(() =>
        {
            using var second = SingleInstance.TryAcquire(name);
            return second is not null;
        });
        Assert.True(taken, "free after the first let go");
    }

    [Fact]
    public void Letting_go_twice_is_harmless()
    {
        var first = SingleInstance.TryAcquire(UniqueName());
        Assert.NotNull(first);
        first!.Dispose();
        first.Dispose();
    }
}

public class CrashReportTests
{
    private static readonly DateTimeOffset Noon = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);

    private static Exception Failure()
    {
        try { throw new InvalidOperationException("The drawer jammed."); }
        catch (Exception ex) { return ex; }
    }

    [Fact]
    public void The_report_says_which_program_and_version_what_failed_and_where()
    {
        var text = CrashReport.Compose(Failure(), Noon);
        Assert.Contains(Branding.ProductName, text);
        Assert.Contains(Branding.Version, text);
        Assert.Contains("2026-11-27 12:00:00", text);
        Assert.Contains("InvalidOperationException", text);
        Assert.Contains("The drawer jammed.", text);
        Assert.Contains(nameof(Failure), text);
    }

    [Fact]
    public void The_report_is_honest_that_it_stays_on_this_computer_and_may_hold_file_names()
    {
        var text = CrashReport.Compose(Failure(), Noon);
        Assert.Contains("not sent anywhere", text);
        Assert.Contains("file names", text);
    }

    [Fact]
    public void A_report_is_written_into_the_folder_that_is_made_for_it()
    {
        using var temp = new TempFolder();
        var folder = Path.Combine(temp.Path, "logs", "deeper");
        var path = CrashReport.TryWrite(folder, Failure(), Noon);
        Assert.NotNull(path);
        Assert.Equal(Path.Combine(folder, "crash-20261127-120000.txt"), path);
        Assert.Contains("The drawer jammed.", File.ReadAllText(path!));
    }

    [Fact]
    public void Two_reports_in_the_same_second_do_not_overwrite_each_other()
    {
        using var temp = new TempFolder();
        var a = CrashReport.TryWrite(temp.Path, Failure(), Noon);
        var b = CrashReport.TryWrite(temp.Path, Failure(), Noon);
        Assert.NotNull(a);
        Assert.NotNull(b);
        Assert.NotEqual(a, b);
        Assert.True(File.Exists(a!) && File.Exists(b!), "both files exist");
    }

    [Fact]
    public void Only_the_newest_few_reports_are_kept_and_other_files_are_left_alone()
    {
        using var temp = new TempFolder();
        File.WriteAllText(temp.File("WalnutDesk.log"), "log");
        File.WriteAllText(temp.File("crash-notes.md"), "mine");
        for (var i = 0; i < 8; i++) CrashReport.TryWrite(temp.Path, Failure(), Noon.AddMinutes(i));

        var left = Directory.GetFiles(temp.Path, "crash-*.txt").Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal(CrashReport.Keep, left.Length);
        Assert.Equal("crash-20261127-120300.txt", left[0]);
        Assert.Equal("crash-20261127-120700.txt", left[^1]);
        Assert.True(File.Exists(temp.File("WalnutDesk.log")), "the log is not a report");
        Assert.True(File.Exists(temp.File("crash-notes.md")), "a person's own note is not a report");
    }

    [Fact]
    public void A_folder_that_cannot_be_made_gives_no_report_instead_of_a_second_failure()
    {
        using var temp = new TempFolder();
        File.WriteAllText(temp.File("blocker"), "a file where a folder is needed");
        Assert.Null(CrashReport.TryWrite(Path.Combine(temp.File("blocker"), "logs"), Failure(), Noon));
    }

    [Fact]
    public void Pruning_a_folder_that_is_not_there_does_nothing()
    {
        using var temp = new TempFolder();
        Assert.Equal(0, CrashReport.Prune(Path.Combine(temp.Path, "nowhere")));
    }
}

public class RestoreFromJournalFileTests
{
    private static string JournalIn(TempFolder temp) => temp.File("session.journal.json");

    /// <summary>A window the desk folded: minimised, and written down in a journal that a run which ended badly left.</summary>
    private static (FakeWindowSystem Windows, nint Handle, string Journal) FoldedWindow(TempFolder temp, uint processId = 100, string className = "TestWindow")
    {
        var windows = new FakeWindowSystem();
        var handle = windows.Add("Notes", new RectI(10, 10, 300, 200), processId, className);
        windows.Minimize(handle);
        var path = JournalIn(temp);
        var journal = new RecoveryJournal(path);
        journal.Begin(deskVisible: true);
        journal.Update(true, new[] { new JournalEntry(handle, processId, className, "Notes", false, Noon) });
        return (windows, handle, path);
    }

    private static readonly DateTimeOffset Noon = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_folded_window_is_brought_back_and_the_journal_forgets_it()
    {
        using var temp = new TempFolder();
        var (windows, handle, path) = FoldedWindow(temp);

        var report = NativeRestorer.RestoreFromFile(windows, path);

        Assert.NotNull(report);
        Assert.Equal(1, report!.Considered);
        Assert.Equal(1, report.Restored);
        Assert.False(windows.Query(handle)!.IsMinimized, "the window is back");
        var after = RecoveryJournal.TryRead(path);
        Assert.NotNull(after);
        Assert.True(after!.CleanExit, "the journal is now an ordinary clean ending");
        Assert.Empty(after.Folded);
    }

    [Fact]
    public void Doing_it_twice_leaves_a_window_the_person_minimised_in_between_alone()
    {
        using var temp = new TempFolder();
        var (windows, handle, path) = FoldedWindow(temp);
        NativeRestorer.RestoreFromFile(windows, path);
        windows.Minimize(handle);      // the person's own doing

        var again = NativeRestorer.RestoreFromFile(windows, path);

        Assert.Equal(0, again!.Considered);
        Assert.True(windows.Query(handle)!.IsMinimized, "still minimised: it was never the desk's to bring back");
    }

    [Fact]
    public void There_is_nothing_to_do_without_a_journal()
    {
        using var temp = new TempFolder();
        Assert.Null(NativeRestorer.RestoreFromFile(new FakeWindowSystem(), JournalIn(temp)));
    }

    [Fact]
    public void A_journal_that_is_damaged_is_set_aside_and_nothing_is_touched()
    {
        using var temp = new TempFolder();
        File.WriteAllText(JournalIn(temp), "{ this is not a journal");
        Assert.Null(NativeRestorer.RestoreFromFile(new FakeWindowSystem(), JournalIn(temp)));
        Assert.True(File.Exists(JournalIn(temp) + ".bad"), "the damaged file is kept beside it");
    }

    [Fact]
    public void A_window_number_that_now_belongs_to_another_program_is_left_alone()
    {
        using var temp = new TempFolder();
        var (windows, handle, path) = FoldedWindow(temp, processId: 100);
        windows.Modify(handle, w => w with { ProcessId = 999 }, WindowEventKind.TitleChanged);   // the number was reused by a minimised window of another program

        var report = NativeRestorer.RestoreFromFile(windows, path);

        Assert.Equal(1, report!.Skipped);
        Assert.Equal(0, report.Restored);
        Assert.True(windows.Query(handle)!.IsMinimized, "someone else's window stays as it is");
    }

    [Fact]
    public void A_window_that_has_closed_in_the_meantime_is_counted_as_gone()
    {
        using var temp = new TempFolder();
        var (windows, handle, path) = FoldedWindow(temp);
        windows.Remove(handle);
        var report = NativeRestorer.RestoreFromFile(windows, path);
        Assert.Equal(1, report!.Gone);
    }

    [Fact]
    public void A_window_that_is_already_open_is_left_alone()
    {
        using var temp = new TempFolder();
        var (windows, handle, path) = FoldedWindow(temp);
        windows.Restore(handle);
        var report = NativeRestorer.RestoreFromFile(windows, path);
        Assert.Equal(1, report!.Skipped);
    }
}

public class FileLogClosingTests
{
    [Fact]
    public void Flush_waits_until_what_was_written_is_on_the_disk()
    {
        using var temp = new TempFolder();
        var log = new FileLog(temp.File("a.log"));
        for (var i = 0; i < 50; i++) log.Info("test", "line", ("n", i));
        Assert.True(log.Flush(TimeSpan.FromSeconds(5)), "everything was written");
        var text = File.ReadAllText(temp.File("a.log"));
        Assert.Contains("n=0", text);
        Assert.Contains("n=49", text);
        log.Dispose();
    }

    [Fact]
    public void Writing_after_the_log_was_closed_is_not_a_failure()
    {
        using var temp = new TempFolder();
        var log = new FileLog(temp.File("b.log"));
        log.Info("test", "before");
        log.Dispose();
        log.Info("test", "after");
        log.Error("test", "after", new InvalidOperationException("late"));
        Assert.True(log.Flush(TimeSpan.FromMilliseconds(200)), "nothing is waiting for a closed log");
        Assert.DoesNotContain("after", File.ReadAllText(temp.File("b.log")));
    }

    [Fact]
    public void A_log_with_nothing_to_write_flushes_at_once()
    {
        using var temp = new TempFolder();
        using var log = new FileLog(temp.File("c.log"));
        Assert.True(log.Flush(TimeSpan.Zero), "nothing pending");
    }
}
