using WalnutDesk.Core;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Windows;
using WalnutDesk.Desktop.Recovery;
using WalnutDesk.Desktop.Room;
using WalnutDesk.Desktop.Startup;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Integration.Tests;

/// <summary>One thing the program said to the person who started it.</summary>
internal sealed record Spoken(string Text, bool IsError, bool Dialog);

/// <summary>
/// The machine behind <see cref="ProgramMain"/> in a test: a fake Windows, a program folder of its own (made portable, so nothing is written outside it), and a note of
/// everything the program asked of it. Each copy has a session number that no real session has, so the locks and pipes of one test never meet another's; a second
/// copy in the same session is made with <c>new FakeHost(first)</c>.
/// </summary>
internal sealed class FakeHost : IProgramHost, IDisposable
{
    private static int s_session = -1000;
    private readonly TempFolder _folder = new();

    public FakeHost(FakeHost? sameSessionAs = null, bool portable = true)
    {
        SessionId = sameSessionAs?.SessionId ?? Interlocked.Decrement(ref s_session);
        ProcessPath = Path.Combine(_folder.Path, "WalnutDesk.exe");
        if (portable) File.WriteAllText(Path.Combine(_folder.Path, "portable.flag"), string.Empty);
    }

    public string ProgramFolder => _folder.Path;
    public string? ProcessPath { get; set; }
    public int SessionId { get; }

    public FakePlatform Platform { get; } = new();
    public Exception? PlatformFailure { get; set; }
    public bool RescueFails { get; set; }
    public int PlatformsMade { get; private set; }
    public int RescuesMade { get; private set; }

    public List<Spoken> Messages { get; } = new();
    public List<TimeSpan> Waits { get; } = new();
    public Action<Exception>? CrashHandler { get; private set; }
    public bool Watching { get; private set; }

    /// <summary>Where the program keeps everything when it is portable (the program folder holds the flag).</summary>
    public AppPaths Paths => AppPaths.ForRoot(Path.Combine(_folder.Path, "WalnutDeskData"));

    public MachineProfile? Machine => new(4, 8192, false);
    public Action<Action>? Background => static _ => { };
    public bool WarmUp => false;
    public TimeSpan SendTimeout => TimeSpan.FromMilliseconds(40);

    public IDeskPlatform CreatePlatform(ILog log)
    {
        PlatformsMade++;
        if (PlatformFailure is not null) throw PlatformFailure;
        return Platform;
    }

    public IWindowSystem CreateRescueWindowSystem(ILog log)
    {
        RescuesMade++;
        if (RescueFails) throw new InvalidOperationException("Windows could not be asked about windows.");
        return Platform.Windows;
    }

    public void Say(string text, bool isError, bool dialogIfNoConsole)
    {
        lock (Messages) Messages.Add(new Spoken(text, isError, dialogIfNoConsole));
    }

    public void Wait(TimeSpan time) => Waits.Add(time);

    public IDisposable WatchForCrashes(Action<Exception> onCrash)
    {
        CrashHandler = onCrash;
        Watching = true;
        return new Stop(() => Watching = false);
    }

    public string LogText => File.Exists(Paths.LogFile) ? File.ReadAllText(Paths.LogFile) : string.Empty;

    public void Dispose() => _folder.Dispose();

    private sealed class Stop(Action action) : IDisposable
    {
        public void Dispose() => action();
    }
}

public class ProgramMainTests
{
    private static int Run(FakeHost host, params string[] args) => ProgramMain.Run(args, host);

    /// <summary>Waits (without a fixed pause) for something another thread is about to do: the desk hears a command through its pipe a moment after it is sent.</summary>
    private static bool Eventually(Func<bool> condition, Action? meanwhile = null, int milliseconds = 8000)
    {
        var until = DateTime.UtcNow.AddMilliseconds(milliseconds);
        while (DateTime.UtcNow < until)
        {
            meanwhile?.Invoke();
            if (condition()) return true;
            Thread.Sleep(5);
        }
        meanwhile?.Invoke();
        return condition();
    }

    private static T OnAnotherThread<T>(Func<T> work) => Task.Run(work).GetAwaiter().GetResult();

    // ------------------------------------------------------------------------------------------------------------------------------- asking, not starting

    [Fact]
    public void Help_and_version_are_answered_without_touching_Windows_or_the_disk()
    {
        using var host = new FakeHost();
        Assert.Equal(0, Run(host, "--help"));
        Assert.Equal(0, Run(host, "--version"));
        Assert.Equal(2, host.Messages.Count);
        Assert.Equal(StartupArguments.Usage, host.Messages[0].Text);
        Assert.Contains(Branding.Version, host.Messages[1].Text);
        Assert.Equal(0, host.PlatformsMade);
        Assert.False(Directory.Exists(host.Paths.DataRoot), "nothing was made on the disk");
    }

    [Fact]
    public void A_command_line_that_is_wrong_says_so_in_a_dialog_when_there_is_no_console_and_starts_nothing()
    {
        using var host = new FakeHost();
        Assert.Equal(ExitCodes.BadCommandLine, Run(host, "--no-such-thing"));
        var said = Assert.Single(host.Messages);
        Assert.True(said.IsError, "an error");
        Assert.True(said.Dialog, "worth a dialog when no console is there to read it");
        Assert.Contains("--no-such-thing", said.Text);
        Assert.Equal(0, host.PlatformsMade);
    }

    [Fact]
    public void A_data_folder_that_is_not_a_valid_path_is_a_problem_with_the_command_line()
    {
        using var host = new FakeHost();
        Assert.Equal(ExitCodes.BadCommandLine, Run(host, "--data", "bad\0folder"));
        Assert.Contains("--data", Assert.Single(host.Messages).Text);
        Assert.Equal(0, host.PlatformsMade);
    }

    [Theory]
    [InlineData("--quit")]
    [InlineData("--hide")]
    public void Asking_for_a_desk_that_is_not_there_to_end_or_hide_starts_nothing(string arg)
    {
        using var host = new FakeHost();
        Assert.Equal(0, Run(host, arg));
        Assert.Equal(0, host.PlatformsMade);
        var said = Assert.Single(host.Messages);
        Assert.False(said.Dialog, "only worth saying where someone is reading");
        Assert.Contains("No desk is running", said.Text);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the desk's own life

    [Fact]
    public void A_start_and_an_ordinary_end_leave_nothing_behind_on_the_screen()
    {
        using var host = new FakeHost();
        host.Platform.OnRun = () =>
        {
            host.Platform.Scheduler.Drain();
            Assert.True(host.Platform.Tray.Visible, "the icon is there while the desk runs");
            Assert.True(host.Platform.Overlays.Of(OverlayRole.Desk).Any(o => o.IsVisible), "the desk is on the screen");
            Assert.True(host.Watching, "crashes are being watched");
            return 0;
        };

        var code = Run(host);

        Assert.Equal(0, code);
        Assert.Equal(1, host.PlatformsMade);
        Assert.True(host.Platform.Disposed, "Windows was let go of");
        Assert.False(host.Platform.Tray.Visible, "the icon is gone");
        Assert.Empty(host.Platform.Hotkeys.Registered);
        Assert.Empty(host.Platform.Overlays.Alive);
        Assert.False(host.Watching, "no longer watching for crashes");
        Assert.Empty(host.Messages);
        Assert.Equal(0, host.RescuesMade);
    }

    [Fact]
    public void The_desk_keeps_its_files_where_the_portable_flag_says_and_writes_the_log_and_the_journal()
    {
        using var host = new FakeHost();
        Assert.Equal(0, Run(host));
        Assert.True(Directory.Exists(host.Paths.DataRoot), "settings and notes folder");
        Assert.True(Directory.Exists(host.Paths.CacheRoot), "cache folder");
        Assert.True(File.Exists(host.Paths.SettingsFile), "settings are written on the way out");
        var log = host.LogText;
        Assert.Contains("program starting", log);
        Assert.Contains($"version={Branding.Version}", log);
        Assert.Contains("program ended", log);
        var journal = RecoveryJournal.TryRead(host.Paths.RecoveryJournalFile);
        Assert.NotNull(journal);
        Assert.True(journal!.CleanExit, "the journal says the desk ended as it meant to");
    }

    [Fact]
    public void A_data_folder_on_the_command_line_is_where_everything_goes()
    {
        using var host = new FakeHost(portable: false);
        using var elsewhere = new TempFolder();
        var root = Path.Combine(elsewhere.Path, "mine");
        Assert.Equal(0, Run(host, "--data", root));
        var paths = AppPaths.ForRoot(root);
        Assert.True(File.Exists(paths.SettingsFile), "settings are in the folder that was asked for");
        Assert.True(File.Exists(paths.LogFile), "and so is the log");
        Assert.False(Directory.Exists(host.Paths.DataRoot), "nothing went to the program's own folder");
    }

    [Fact]
    public void A_data_folder_that_cannot_be_made_is_explained_and_nothing_starts()
    {
        using var host = new FakeHost(portable: false);
        using var elsewhere = new TempFolder();
        File.WriteAllText(elsewhere.File("blocker"), "a file where a folder is needed");

        var code = Run(host, "--data", Path.Combine(elsewhere.File("blocker"), "inside"));

        Assert.Equal(ExitCodes.DataFolderUnusable, code);
        var said = Assert.Single(host.Messages);
        Assert.True(said.IsError && said.Dialog, "an error, in a dialog");
        Assert.Contains("--data", said.Text);
        Assert.Equal(0, host.PlatformsMade);
    }

    [Fact]
    public void A_windows_that_is_too_old_is_explained_and_the_lock_is_given_back()
    {
        using var host = new FakeHost();
        host.PlatformFailure = new PlatformNotSupportedException("Windows 10 version 1809 or newer is needed.");

        Assert.Equal(ExitCodes.WindowsTooOld, Run(host));

        var said = Assert.Single(host.Messages);
        Assert.True(said.IsError && said.Dialog, "an error, in a dialog");
        Assert.Contains("Windows 10", said.Text);
        Assert.Contains("windows-too-old", host.LogText);
        Assert.True(OnAnotherThread(() =>
        {
            using var again = SingleInstance.TryAcquire(SingleInstance.NameForSession(host.SessionId));
            return again is not null;
        }), "a later start can take the lock");
    }

    [Fact]
    public void Any_other_failure_to_reach_Windows_is_explained_with_where_the_log_is()
    {
        using var host = new FakeHost();
        host.PlatformFailure = new InvalidOperationException("The message window could not be made.");
        Assert.Equal(ExitCodes.CouldNotStart, Run(host));
        var said = Assert.Single(host.Messages);
        Assert.Contains("The message window could not be made.", said.Text);
        Assert.Contains(host.Paths.LogRoot, said.Text);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- two copies

    [Fact]
    public void A_second_copy_asks_the_running_desk_to_go_away_and_the_desk_quits()
    {
        using var first = new FakeHost();
        using var second = new FakeHost(first);
        var secondCode = -1;
        first.Platform.OnRun = () =>
        {
            secondCode = OnAnotherThread(() => Run(second, "--quit"));
            Assert.True(Eventually(() => first.Platform.QuitRequested, first.Platform.Scheduler.Drain), "the desk heard the command and quit");
            return first.Platform.ExitCode;
        };

        Assert.Equal(0, Run(first));
        Assert.Equal(0, secondCode);
        Assert.Equal(0, second.PlatformsMade);
        Assert.Empty(second.Messages);
        Assert.Empty(first.Platform.Overlays.Alive);
    }

    [Fact]
    public void A_second_copy_brings_a_desk_that_was_put_away_back_and_a_third_puts_it_away_again()
    {
        using var first = new FakeHost();
        var overlays = first.Platform.Overlays;
        first.Platform.OnRun = () =>
        {
            Assert.False(overlays.Of(OverlayRole.Desk).Any(o => o.IsVisible), "started put away");

            using var show = new FakeHost(first);
            Assert.Equal(0, OnAnotherThread(() => Run(show, "--show")));
            Assert.True(Eventually(() => overlays.Of(OverlayRole.Desk).Any(o => o.IsVisible), first.Platform.Scheduler.Drain), "the desk came forward");

            using var hide = new FakeHost(first);
            Assert.Equal(0, OnAnotherThread(() => Run(hide, "--hide")));
            Assert.True(Eventually(() => overlays.Of(OverlayRole.Desk).All(o => !o.IsVisible), first.Platform.Scheduler.Drain), "and went away again");
            Assert.Equal(0, show.PlatformsMade + hide.PlatformsMade);
            return 0;
        };

        Assert.Equal(0, Run(first, "--hidden"));
    }

    [Fact]
    public void Starting_the_program_by_hand_again_is_the_same_as_asking_for_the_desk()
    {
        using var first = new FakeHost();
        var overlays = first.Platform.Overlays;
        first.Platform.OnRun = () =>
        {
            using var again = new FakeHost(first);
            Assert.Equal(0, OnAnotherThread(() => Run(again)));
            Assert.True(Eventually(() => overlays.Of(OverlayRole.Desk).Any(o => o.IsVisible), first.Platform.Scheduler.Drain), "the desk came forward");
            Assert.Equal(0, again.PlatformsMade);
            return 0;
        };
        Assert.Equal(0, Run(first, "--hidden"));
    }

    [Fact]
    public void Windows_starting_the_program_a_second_time_at_sign_in_leaves_the_running_desk_alone()
    {
        using var first = new FakeHost();
        var overlays = first.Platform.Overlays;
        first.Platform.OnRun = () =>
        {
            using var again = new FakeHost(first);
            Assert.Equal(0, OnAnotherThread(() => Run(again, "--startup")));
            first.Platform.Scheduler.Drain();
            Assert.False(overlays.Of(OverlayRole.Desk).Any(o => o.IsVisible), "still put away");
            Assert.Equal(0, again.PlatformsMade);
            return 0;
        };
        Assert.Equal(0, Run(first, "--hidden"));
    }

    [Fact]
    public void A_lock_with_nobody_listening_is_reported_as_a_desk_that_does_not_answer()
    {
        using var host = new FakeHost();
        using var held = SingleInstance.TryAcquire(SingleInstance.NameForSession(host.SessionId));
        Assert.NotNull(held);

        var code = OnAnotherThread(() => Run(host, "--show"));

        Assert.Equal(ExitCodes.DeskDidNotAnswer, code);
        var said = Assert.Single(host.Messages);
        Assert.True(said.IsError && said.Dialog, "an error, in a dialog");
        Assert.Contains("--restore-windows", said.Text);
        Assert.Equal(Launcher.Attempts - 1, host.Waits.Count);
        Assert.Equal(0, host.PlatformsMade);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- windows back, without a desk

    private static nint FoldedByTheDesk(FakeHost host)
    {
        var handle = host.Platform.Windows.Add("Notes", new RectI(10, 10, 300, 200), 100, "TestWindow");
        host.Platform.Windows.Minimize(handle);
        Directory.CreateDirectory(host.Paths.CacheRoot);
        var journal = new RecoveryJournal(host.Paths.RecoveryJournalFile);
        journal.Begin(deskVisible: true);
        journal.Update(true, new[] { new JournalEntry(handle, 100, "TestWindow", "Notes", false, DateTimeOffset.UtcNow) });
        return handle;
    }

    [Fact]
    public void Restore_windows_with_no_desk_running_unfolds_what_the_journal_lists_and_starts_no_desk()
    {
        using var host = new FakeHost();
        var handle = FoldedByTheDesk(host);

        Assert.Equal(0, Run(host, "--restore-windows"));

        Assert.False(host.Platform.Windows.Query(handle)!.IsMinimized, "the window is back");
        Assert.Equal(0, host.PlatformsMade);
        var said = Assert.Single(host.Messages);
        Assert.Contains("1 of 1 windows brought back", said.Text);
        Assert.True(RecoveryJournal.TryRead(host.Paths.RecoveryJournalFile)!.CleanExit, "and the journal is settled");
    }

    [Fact]
    public void Restore_windows_with_nothing_to_restore_says_so_plainly()
    {
        using var host = new FakeHost();
        Assert.Equal(0, Run(host, "--restore-windows"));
        Assert.Contains("No windows were waiting", Assert.Single(host.Messages).Text);
    }

    [Fact]
    public void Restore_windows_when_the_desk_is_stuck_does_it_from_the_journal_after_the_desk_stays_silent()
    {
        using var host = new FakeHost();
        var handle = FoldedByTheDesk(host);
        using var held = SingleInstance.TryAcquire(SingleInstance.NameForSession(host.SessionId));

        var code = OnAnotherThread(() => Run(host, "--restore-windows"));

        Assert.Equal(0, code);
        Assert.False(host.Platform.Windows.Query(handle)!.IsMinimized, "the window is back");
        Assert.Equal(1, host.RescuesMade);
    }

    [Fact]
    public void Restore_windows_goes_to_the_running_desk_when_there_is_one()
    {
        using var first = new FakeHost();
        using var second = new FakeHost(first);
        first.Platform.OnRun = () =>
        {
            Assert.Equal(0, OnAnotherThread(() => Run(second, "--restore-windows")));
            first.Platform.Scheduler.Drain();
            return 0;
        };
        Assert.Equal(0, Run(first));
        Assert.Equal(0, second.RescuesMade);
        Assert.Equal(0, second.PlatformsMade);
    }

    [Fact]
    public void A_window_system_that_cannot_be_made_is_reported_when_restoring()
    {
        using var host = new FakeHost { RescueFails = true };
        FoldedByTheDesk(host);
        Assert.Equal(ExitCodes.CouldNotStart, Run(host, "--restore-windows"));
        var said = Assert.Single(host.Messages);
        Assert.True(said.IsError && said.Dialog, "an error, in a dialog");
        Assert.Contains("could not be brought back", said.Text);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- when things break

    [Fact]
    public void A_failure_in_the_loop_ends_the_desk_properly_writes_a_report_and_tells_the_person()
    {
        using var host = new FakeHost();
        host.Platform.OnRun = () => throw new InvalidOperationException("The loop broke.");

        var code = Run(host);

        Assert.Equal(ExitCodes.Crashed, code);
        // the screen is clean: overlays, icon, key chords, Windows itself
        Assert.Empty(host.Platform.Overlays.Alive);
        Assert.False(host.Platform.Tray.Visible, "the icon is gone");
        Assert.Empty(host.Platform.Hotkeys.Registered);
        Assert.True(host.Platform.Disposed, "Windows was let go of");
        // and the person knows, and so does the folder
        var report = Assert.Single(Directory.GetFiles(host.Paths.LogRoot, "crash-*.txt"));
        Assert.Contains("The loop broke.", File.ReadAllText(report));
        var said = Assert.Single(host.Messages);
        Assert.True(said.IsError && said.Dialog, "an error, in a dialog");
        Assert.Contains("unexpected problem", said.Text);
        Assert.Contains(Path.GetFileName(report), said.Text);
        Assert.Contains("program crashed", host.LogText);
        Assert.Equal(1, host.RescuesMade);
        Assert.False(host.Watching, "no longer watching for crashes");
    }

    [Fact]
    public void After_a_failure_a_window_the_journal_still_lists_is_brought_back()
    {
        using var host = new FakeHost();
        nint window = 0;
        host.Platform.OnRun = () =>
        {
            // something the desk folded and could not unfold itself on the way out
            window = FoldedByTheDesk(host);
            throw new InvalidOperationException("The loop broke.");
        };
        Run(host);
        // the desk's own ending rewrote the journal first; the window it had left minimised is the one the rescue is for
        host.Platform.Windows.Minimize(window);
        Assert.Equal(1, host.RescuesMade);
    }

    [Fact]
    public void A_failure_on_another_thread_writes_the_report_and_brings_windows_back_from_the_journal()
    {
        using var host = new FakeHost();
        nint window = 0;
        host.Platform.OnRun = () =>
        {
            window = FoldedByTheDesk(host);
            Assert.NotNull(host.CrashHandler);
            host.CrashHandler!(new InvalidOperationException("A worker broke."));
            return 0;
        };

        Run(host);

        Assert.False(host.Platform.Windows.Query(window)!.IsMinimized, "the window is back");
        var report = Assert.Single(Directory.GetFiles(host.Paths.LogRoot, "crash-*.txt"));
        Assert.Contains("A worker broke.", File.ReadAllText(report));
        Assert.Contains("program unhandled", host.LogText);
    }

    [Fact]
    public void A_rescue_that_itself_fails_does_not_hide_the_original_problem()
    {
        using var host = new FakeHost { RescueFails = true };
        host.Platform.OnRun = () => throw new InvalidOperationException("The loop broke.");

        Assert.Equal(ExitCodes.Crashed, Run(host));

        Assert.Single(Directory.GetFiles(host.Paths.LogRoot, "crash-*.txt"));
        Assert.Contains("step-failed", host.LogText);
        Assert.Contains("unexpected problem", Assert.Single(host.Messages).Text);
    }
}
