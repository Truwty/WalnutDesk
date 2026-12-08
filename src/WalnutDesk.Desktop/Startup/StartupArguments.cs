using WalnutDesk.Core;
using WalnutDesk.Core.Windows;

namespace WalnutDesk.Desktop.Startup;

public enum StartMode
{
    /// <summary>Run the desk (or, when one is already running, pass the command to it).</summary>
    Run,
    /// <summary>Bring back windows the desk folded, from the journal, and end. Works when the desk itself will not start.</summary>
    RestoreWindows,
    Help,
    Version,
}

/// <summary>What a command line asks for. A command line is untrusted input: it can only name one of the desk's own commands, and nothing in it is run.</summary>
public sealed record StartPlan(StartMode Mode, DeskCommand Command, bool StartHidden, string? DataFolder, string? Problem)
{
    public bool IsValid => Problem is null;

    /// <summary>
    /// Windows started the desk when the person signed in (the command the "Start with Windows" choice stores carries <c>--startup</c>). Then the desk goes behind the
    /// windows quietly instead of coming to the front and taking the keyboard.
    /// </summary>
    public bool AtSignIn { get; init; }
}

public static class StartupArguments
{
    public static StartPlan Parse(IReadOnlyList<string> args)
    {
        var mode = StartMode.Run;
        var command = DeskCommand.None;
        var hidden = false;
        var atSignIn = false;
        string? data = null;
        string? problem = null;

        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            if (arg is "-h" or "--help" or "/?" or "-?") { mode = StartMode.Help; continue; }
            if (arg is "--version" or "-v") { mode = StartMode.Version; continue; }
            if (arg is "--hidden") { hidden = true; continue; }
            if (arg is "--startup") { atSignIn = true; continue; }
            if (arg is "--data")
            {
                if (i + 1 >= args.Count) { problem = "--data needs a folder."; continue; }
                data = args[++i];
                continue;
            }
            if (arg.StartsWith("--data=", StringComparison.Ordinal)) { data = arg["--data=".Length..]; continue; }

            if (arg.StartsWith("--", StringComparison.Ordinal) || arg.StartsWith('/'))
            {
                var found = DeskCommands.FromSwitch(arg.TrimStart('-', '/'));
                if (found == DeskCommand.None) { problem = $"Unknown option {arg}."; continue; }
                if (found == DeskCommand.RestoreWindows) mode = StartMode.RestoreWindows;
                else command = found;
                continue;
            }
            problem = $"Unexpected argument {arg}.";
        }

        if (data is not null && string.IsNullOrWhiteSpace(data)) { problem ??= "--data needs a folder."; data = null; }
        return new StartPlan(mode, command, hidden, data, problem) { AtSignIn = atSignIn };
    }

    public static string Usage { get; } = string.Join(Environment.NewLine,
        $"Usage: {Branding.ExeName} [options]",
        "",
        "  --show, --hide, --toggle   bring the desk forward, put it away, or switch between in front of the windows and behind them",
        "  --drawer, --bookshelf, --post, --panel, --memo, --calendar, --settings",
        "                             open (or close) that piece of furniture",
        "  --restore-windows          bring back windows the desk folded, and exit",
        "  --quit                     end a running desk",
        "  --hidden                   start with the desk put away",
        "  --startup                  what Windows passes at sign-in: the desk goes behind the windows without taking the keyboard",
        "  --data <folder>            keep all settings, notes and logs in this folder (portable use)",
        "  --version, --help",
        "",
        "When a desk is already running, a command is passed to it and this program ends.");
}
