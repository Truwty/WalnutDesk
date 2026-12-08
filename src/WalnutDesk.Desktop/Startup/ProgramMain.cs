using System.Runtime.InteropServices;
using WalnutDesk.Core;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Windows;
using WalnutDesk.Desktop.Desk;
using WalnutDesk.Desktop.Recovery;
using WalnutDesk.Desktop.Room;
using WalnutDesk.Rendering.Text;

namespace WalnutDesk.Desktop.Startup;

/// <summary>What the program's entry point needs from the machine it runs on. The real one (in the program itself) is Windows; a test supplies one with no screen.</summary>
public interface IProgramHost
{
    /// <summary>The folder the program runs from: its own files, the fonts that come with it, the flag that makes it portable.</summary>
    string ProgramFolder { get; }

    /// <summary>The full path of the running program, or null when it cannot be told. Used for the "Start with Windows" command.</summary>
    string? ProcessPath { get; }

    /// <summary>The Windows session number. Two people signed in at once each have their own desk.</summary>
    int SessionId { get; }

    /// <summary>Makes the Windows layer. Throws <see cref="PlatformNotSupportedException"/> when this Windows is too old.</summary>
    IDeskPlatform CreatePlatform(ILog log);

    /// <summary>The smallest piece of the Windows layer: enough to look at windows and unfold them, without a message loop. For when the desk is not (or no longer) in charge.</summary>
    IWindowSystem CreateRescueWindowSystem(ILog log);

    /// <summary>
    /// Says something to the person who started the program: in the console it was started from when there is one, otherwise (when <paramref name="dialogIfNoConsole"/>
    /// is set) in a dialog. Nothing else in the program writes to a console.
    /// </summary>
    void Say(string text, bool isError, bool dialogIfNoConsole);

    /// <summary>Waits a moment (a second copy waits for the first to be ready to listen).</summary>
    void Wait(TimeSpan time);

    /// <summary>Calls <paramref name="onCrash"/> when an exception that nobody handled, on any thread, is about to end the program. Disposing stops listening.</summary>
    IDisposable WatchForCrashes(Action<Exception> onCrash);

    // What follows is for hosts that know better than the machine does (a test says: a small, plain computer). The real host leaves all of it alone.

    /// <summary>What the computer is like. Null: it is read from the machine.</summary>
    MachineProfile? Machine => null;

    /// <summary>Runs slow work (drawing the room, finding programs) away from the interface thread. Null: a thread of its own.</summary>
    Action<Action>? Background => null;

    /// <summary>Whether the wood of the big panels is drawn in advance while the desk is idle.</summary>
    bool WarmUp => true;

    /// <summary>How long a command sent to a desk that is already running waits for it to listen, for each try.</summary>
    TimeSpan SendTimeout => TimeSpan.FromMilliseconds(500);
}

/// <summary>
/// The program's entry point without any of Windows in it: what a start does, from the command line to the exit code. It decides whether this copy is the desk or
/// only a messenger for the desk that is running; brings the desk up; keeps it running; and, whichever way it ends (as asked, a failure, a crash on another thread),
/// leaves the person's windows and the ordinary desktop as they were.
/// </summary>
public static class ProgramMain
{
    private static readonly string NL = Environment.NewLine;

    public static int Run(IReadOnlyList<string> args, IProgramHost host)
    {
        try
        {
            return RunCore(args, host);
        }
        catch (Exception ex)
        {
            // anything not met by a step below (the lock, the folders): the person is told, and nothing is left running
            host.Say(Branding.ProductName + " could not start:" + NL + NL + ex.Message, isError: true, dialogIfNoConsole: true);
            return ExitCodes.CouldNotStart;
        }
    }

    private static int RunCore(IReadOnlyList<string> args, IProgramHost host)
    {
        var plan = StartupArguments.Parse(args);
        string? explicitRoot = null;
        if (plan.IsValid && plan.DataFolder is { } given)
        {
            try { explicitRoot = Path.GetFullPath(given); }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                plan = plan with { Problem = $"The folder given with --data is not usable: {given}" };
            }
        }
        var paths = explicitRoot is not null ? AppPaths.ForRoot(explicitRoot) : AppPaths.Detect(host.ProgramFolder);

        var instanceName = SingleInstance.NameForSession(host.SessionId);
        var pipeName = CommandPipe.NameFor(instanceName);
        // Asking for help or the version, or a command line that is wrong, has no use for the lock. Anything else does: the first copy keeps it for as long as it
        // runs; a copy that cannot get it knows there is a desk to talk to.
        var needsLock = plan.IsValid && plan.Mode is StartMode.Run or StartMode.RestoreWindows;
        using var instance = needsLock ? SingleInstance.TryAcquire(instanceName) : null;
        var anotherRuns = needsLock && instance is null;

        var decision = Launcher.Decide(plan, anotherRuns, command => CommandPipe.TrySend(pipeName, command, host.SendTimeout), host.Wait);
        switch (decision.Action)
        {
            case LaunchAction.ShowText:
            case LaunchAction.RunningDeskDidNotAnswer:
                host.Say(decision.Text ?? string.Empty, decision.IsError, dialogIfNoConsole: true);
                return decision.ExitCode;

            case LaunchAction.NothingToDo:
                if (decision.Text is { Length: > 0 } note) host.Say(note, isError: false, dialogIfNoConsole: false);
                return decision.ExitCode;

            case LaunchAction.PassedToRunningDesk:
                return decision.ExitCode;

            case LaunchAction.RestoreWindowsHere:
                return RestoreHere(paths, host);

            default:
                return RunDesk(plan, explicitRoot, paths, pipeName, host);
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- bringing windows back

    private static int RestoreHere(AppPaths paths, IProgramHost host)
    {
        // a small log of its own use: the desk is not running, so nothing else is writing to it
        using var log = OpenLog(paths);
        try
        {
            var report = NativeRestorer.RestoreFromFile(host.CreateRescueWindowSystem(log), paths.RecoveryJournalFile, log);
            host.Say(report is null || report.Considered == 0 ? "No windows were waiting to be brought back." : report.ToString(), isError: false, dialogIfNoConsole: false);
            return ExitCodes.Ok;
        }
        catch (Exception ex)
        {
            log.Error("program", "restore-failed", ex);
            host.Say("The windows could not be brought back: " + ex.Message, isError: true, dialogIfNoConsole: true);
            return ExitCodes.CouldNotStart;
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the desk

    private static int RunDesk(StartPlan plan, string? explicitRoot, AppPaths paths, string pipeName, IProgramHost host)
    {
        try
        {
            paths.EnsureCreated();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            host.Say(
                "The folder for the settings, notes and log could not be used:" + NL + paths.DataRoot + NL + NL + ex.Message + NL + NL +
                "Start the program with --data <folder> to keep them somewhere else.",
                isError: true, dialogIfNoConsole: true);
            return ExitCodes.DataFolderUnusable;
        }

        using var log = OpenLog(paths);
        log.Info("program", "starting",
            ("version", Branding.Version), ("os", RuntimeInformation.OSDescription), ("runtime", RuntimeInformation.FrameworkDescription),
            ("session", host.SessionId), ("portable", paths.IsPortable), ("atSignIn", plan.AtSignIn));

        IDeskPlatform platform;
        try
        {
            platform = host.CreatePlatform(log);
        }
        catch (PlatformNotSupportedException ex)
        {
            log.Error("program", "windows-too-old", ex);
            host.Say(Branding.ProductName + " needs Windows 10 version 1809 or newer (it is made for Windows 11)." + NL + NL + ex.Message, isError: true, dialogIfNoConsole: true);
            return ExitCodes.WindowsTooOld;
        }
        catch (Exception ex)
        {
            log.Error("program", "platform-failed", ex);
            host.Say(Branding.ProductName + " could not connect to Windows:" + NL + NL + ex.Message + NL + NL + "The log is in " + paths.LogRoot, isError: true, dialogIfNoConsole: true);
            return ExitCodes.CouldNotStart;
        }

        var code = ExitCodes.Ok;
        string? crashReport = null;
        var crashed = false;
        DeskDirector? director = null;
        CommandPipe.Server? server = null;
        using var watch = host.WatchForCrashes(ex => OnCrashElsewhere(ex, paths, log, host));
        try
        {
            var fonts = new FontLibrary(FontLibrary.DefaultFolders(host.ProgramFolder), log);
            director = new DeskDirector(platform, new DeskDirectorOptions
            {
                Paths = paths,
                Fonts = fonts,
                Log = log,
                SetLogLevel = level => log.Minimum = level,
                Plan = plan,
                StartupCommand = StartupCommandBuilder.Build(host.ProcessPath, explicitRoot),
                Machine = host.Machine,
                Background = host.Background,
                WarmUp = host.WarmUp,
                Furniture = (scheduler, flog) => new WalnutDesk.Components.Furniture.FurnitureStudio(scheduler, flog),
            });
            var running = director;
            server = new CommandPipe.Server(pipeName, command => running.Post(command), log);
            server.Start();
            director.Start();
            code = platform.Run();
            log.Info("program", "loop-ended", ("code", code));
        }
        catch (Exception ex)
        {
            crashed = true;
            code = ExitCodes.Crashed;
            log.Error("program", "crashed", ex);
            crashReport = CrashReport.TryWrite(paths.LogRoot, ex, DateTimeOffset.Now);
        }
        finally
        {
            // the pipe first (no more commands), then the desk (windows unfolded, the person's files written, overlays and the icon gone), then Windows
            Guard(log, "pipe", () => server?.Dispose());
            Guard(log, "desk", () => director?.Dispose());
            Guard(log, "platform", platform.Dispose);
        }

        if (crashed)
        {
            // whatever the desk could not put right itself, the journal can: windows it folded are only minimised, and are brought back from the file
            Guard(log, "rescue", () => NativeRestorer.RestoreFromFile(host.CreateRescueWindowSystem(log), paths.RecoveryJournalFile, log));
            log.Flush(TimeSpan.FromSeconds(2));
            host.Say(
                Branding.ProductName + " stopped because of an unexpected problem." + NL + NL +
                "Windows it had folded were brought back, and nothing you wrote was lost." + NL +
                (crashReport is null ? "The log is in " + paths.LogRoot : "Details were written to " + crashReport),
                isError: true, dialogIfNoConsole: true);
        }
        else
        {
            log.Info("program", "ended", ("code", code));
        }
        return code;
    }

    /// <summary>A failure on a thread other than the one that runs the desk. The program ends after this; what can be put right is put right first.</summary>
    private static void OnCrashElsewhere(Exception exception, AppPaths paths, FileLog log, IProgramHost host)
    {
        Guard(log, "crash-log", () => log.Error("program", "unhandled", exception));
        Guard(log, "crash-report", () => CrashReport.TryWrite(paths.LogRoot, exception, DateTimeOffset.Now));
        Guard(log, "crash-rescue", () => NativeRestorer.RestoreFromFile(host.CreateRescueWindowSystem(log), paths.RecoveryJournalFile, log));
        log.Flush(TimeSpan.FromSeconds(2));
    }

    private static FileLog OpenLog(AppPaths paths) => new(paths.LogFile);

    /// <summary>One step of ending must never stop the steps after it.</summary>
    private static void Guard(ILog log, string step, Action action)
    {
        try { action(); }
        catch (Exception ex) { log.Warn("program", "step-failed", ("step", step), ("error", ex.Message)); }
    }
}
