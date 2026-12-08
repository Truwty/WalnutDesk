using WalnutDesk.Core;
using WalnutDesk.Core.Windows;

namespace WalnutDesk.Desktop.Startup;

/// <summary>The numbers the program ends with, so that a script which starts it can tell what happened.</summary>
public static class ExitCodes
{
    public const int Ok = 0;

    /// <summary>The desk stopped because of a failure it did not expect. The windows it had folded were brought back first.</summary>
    public const int Crashed = 1;

    /// <summary>The command line was not understood. Nothing was started.</summary>
    public const int BadCommandLine = 2;

    /// <summary>This Windows is older than the desk can run on.</summary>
    public const int WindowsTooOld = 3;

    /// <summary>A desk is running, but it did not answer the command that was sent to it.</summary>
    public const int DeskDidNotAnswer = 4;

    /// <summary>The folder for settings, notes and the log could not be made or written to.</summary>
    public const int DataFolderUnusable = 5;

    /// <summary>The desk could not be brought up (the Windows layer or the desk itself failed while starting).</summary>
    public const int CouldNotStart = 6;
}

/// <summary>What this copy of the program is to do.</summary>
public enum LaunchAction
{
    /// <summary>This copy becomes the desk.</summary>
    RunDesk,

    /// <summary>The command was handed to the desk that is already running; this copy ends.</summary>
    PassedToRunningDesk,

    /// <summary>There is nothing for this copy to do, and nothing went wrong.</summary>
    NothingToDo,

    /// <summary>Bring back the windows the journal lists, here, in this copy (no desk is running, or the one that is does not answer), and end.</summary>
    RestoreWindowsHere,

    /// <summary>Say something (help, the version, what is wrong with the command line) and end.</summary>
    ShowText,

    /// <summary>A desk is running but did not answer.</summary>
    RunningDeskDidNotAnswer,
}

/// <param name="Action">What to do.</param>
/// <param name="ExitCode">What the program ends with.</param>
/// <param name="Text">Something to tell the person, or null.</param>
/// <param name="Command">For <see cref="LaunchAction.RunDesk"/>: the command the desk carries out once it is up; for a hand-over, the command that was passed.</param>
public sealed record LaunchDecision(LaunchAction Action, int ExitCode, string? Text = null, DeskCommand Command = DeskCommand.None)
{
    public bool IsError => ExitCode != ExitCodes.Ok;
}

/// <summary>
/// Decides, from the command line and from whether a desk is already running, what a copy of the program does. It is only a decision: nothing is started, opened or run
/// here, and nothing in a command line can name anything but one of the desk's own commands.
/// </summary>
public static class Launcher
{
    /// <summary>How many times a command is sent to the running desk before the running desk is given up on.</summary>
    public const int Attempts = 6;

    /// <summary>How long to wait between two attempts (the desk that started a moment ago may not be listening yet).</summary>
    public static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(250);

    /// <param name="plan">What the command line asked for.</param>
    /// <param name="anotherDeskRuns">Whether this Windows session already has a desk.</param>
    /// <param name="send">Hands a command to the desk that is running; false when it could not be delivered.</param>
    /// <param name="wait">Waits between attempts (a test passes one that does not wait).</param>
    public static LaunchDecision Decide(StartPlan plan, bool anotherDeskRuns, Func<DeskCommand, bool> send, Action<TimeSpan>? wait = null)
    {
        if (!plan.IsValid)
            return new LaunchDecision(LaunchAction.ShowText, ExitCodes.BadCommandLine, plan.Problem + Environment.NewLine + Environment.NewLine + StartupArguments.Usage);
        if (plan.Mode == StartMode.Help) return new LaunchDecision(LaunchAction.ShowText, ExitCodes.Ok, StartupArguments.Usage);
        if (plan.Mode == StartMode.Version) return new LaunchDecision(LaunchAction.ShowText, ExitCodes.Ok, $"{Branding.ProductName} {Branding.Version}");

        if (plan.Mode == StartMode.RestoreWindows)
        {
            // asked of a running desk first, because it knows exactly which windows it holds; when it does not answer (it may be stuck, which is when this is wanted
            // most) the journal is used here, and only windows that are still the same minimised window are touched
            if (anotherDeskRuns && Deliver(DeskCommand.RestoreWindows, send, wait)) return Passed(DeskCommand.RestoreWindows);
            return new LaunchDecision(LaunchAction.RestoreWindowsHere, ExitCodes.Ok);
        }

        if (!anotherDeskRuns)
        {
            return plan.Command switch
            {
                DeskCommand.Quit => new LaunchDecision(LaunchAction.NothingToDo, ExitCodes.Ok, "No desk is running."),
                DeskCommand.HideDesk => new LaunchDecision(LaunchAction.NothingToDo, ExitCodes.Ok, "No desk is running, so there is nothing to put away."),
                _ => new LaunchDecision(LaunchAction.RunDesk, ExitCodes.Ok, Command: plan.Command),
            };
        }

        var command = plan.Command;
        if (command == DeskCommand.None)
        {
            // Windows starting the program again at sign-in, or "start hidden", must not pull a desk that is already there to the front;
            // a person starting it by hand (the shortcut, the Start menu) is asking to see it
            if (plan.AtSignIn || plan.StartHidden) return new LaunchDecision(LaunchAction.NothingToDo, ExitCodes.Ok, "The desk is already running.");
            command = DeskCommand.ShowDesk;
        }

        if (Deliver(command, send, wait)) return Passed(command);
        return new LaunchDecision(
            LaunchAction.RunningDeskDidNotAnswer, ExitCodes.DeskDidNotAnswer,
            "A desk is running but it did not answer." + Environment.NewLine + Environment.NewLine +
            "If it has stopped responding, end it in Task Manager. Windows it had folded are still in the taskbar, and \"" + Branding.ExeName + " --restore-windows\" brings them back.",
            command);
    }

    private static LaunchDecision Passed(DeskCommand command) => new(LaunchAction.PassedToRunningDesk, ExitCodes.Ok, Command: command);

    private static bool Deliver(DeskCommand command, Func<DeskCommand, bool> send, Action<TimeSpan>? wait)
    {
        for (var attempt = 1; attempt <= Attempts; attempt++)
        {
            if (send(command)) return true;
            if (attempt == Attempts) break;
            if (wait is null) Thread.Sleep(Pause);
            else wait(Pause);
        }
        return false;
    }
}
