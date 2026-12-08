using WalnutDesk.Core.Geometry;

namespace WalnutDesk.Core.Windows;

[Flags]
public enum WindowFlags
{
    None = 0,
    Visible = 1,
    Minimized = 2,
    Maximized = 4,
    Cloaked = 8,
    ToolWindow = 16,
    NoActivate = 32,
    TopMost = 64,
    Owned = 128,
    Disabled = 256,
    HasCaption = 512,
    Resizable = 1024,
    Child = 2048,
    Fullscreen = 4096,
    LayeredTransparent = 8192,
    /// <summary>The window belongs to a program with more rights than this one (or one that cannot be examined). Windows does not let this program move, minimise or close such a window, so it is left alone.</summary>
    Elevated = 16384,
}

/// <summary>What the program knows about one top-level window at one moment. Handles are reused by Windows, so a record is only ever a picture of the past.</summary>
public sealed record WindowInfo(
    nint Handle,
    uint ProcessId,
    uint ThreadId,
    string Title,
    string ClassName,
    RectI Bounds,
    WindowFlags Flags,
    nint Owner,
    uint Dpi,
    nint Monitor)
{
    public bool IsVisible => Flags.HasFlag(WindowFlags.Visible);
    public bool IsMinimized => Flags.HasFlag(WindowFlags.Minimized);
    public bool IsMaximized => Flags.HasFlag(WindowFlags.Maximized);
    public bool IsCloaked => Flags.HasFlag(WindowFlags.Cloaked);
    public bool IsToolWindow => Flags.HasFlag(WindowFlags.ToolWindow);
    public bool IsTopMost => Flags.HasFlag(WindowFlags.TopMost);
}

public enum CommandOutcome
{
    Ok,
    /// <summary>The window no longer exists (it was closed, or its handle now names nothing).</summary>
    Gone,
    /// <summary>Windows would not allow it (a window of a program with more rights than this one, for example).</summary>
    Refused,
    Failed,
    NotSupported,
}

public readonly record struct CommandResult(CommandOutcome Outcome, int ErrorCode = 0)
{
    public static readonly CommandResult Ok = new(CommandOutcome.Ok);
    public bool IsOk => Outcome == CommandOutcome.Ok;
    public static CommandResult Gone => new(CommandOutcome.Gone);
    public static CommandResult Refused(int code = 5) => new(CommandOutcome.Refused, code);
    public static CommandResult Failed(int code = 0) => new(CommandOutcome.Failed, code);
    public static readonly CommandResult NotSupported = new(CommandOutcome.NotSupported);
}

public enum WindowEventKind
{
    Created,
    Destroyed,
    Shown,
    Hidden,
    Moved,
    Minimized,
    Restored,
    Focused,
    TitleChanged,
    Reordered,
    MoveStarted,
    MoveEnded,
    Cloaked,
    Uncloaked,
}

public readonly record struct WindowEvent(WindowEventKind Kind, nint Handle);

/// <summary>Where on a window's frame a drag begins (the values Windows itself uses for hit testing).</summary>
public enum FrameEdge
{
    Caption = 2,
    Left = 10,
    Right = 11,
    Top = 12,
    TopLeft = 13,
    TopRight = 14,
    Bottom = 15,
    BottomLeft = 16,
    BottomRight = 17,
}

/// <summary>
/// The program's view of the windows of the session, and the few things it may do to them: ask one to minimise, restore, maximise or close, move it, and
/// start the system's own move or resize on it. It never kills a process and never changes another program's window styles.
/// </summary>
public interface IWindowSystem
{
    /// <summary>The top-level windows, topmost first.</summary>
    IReadOnlyList<WindowInfo> Enumerate();
    WindowInfo? Query(nint handle);
    nint Foreground { get; }
    IReadOnlyList<MonitorInfo> Monitors { get; }

    CommandResult Minimize(nint handle);
    CommandResult Restore(nint handle);
    CommandResult Maximize(nint handle);
    /// <summary>Asks the program to close the window (as the close button does). The program may refuse, and ask the person about unsaved work.</summary>
    CommandResult RequestClose(nint handle);
    CommandResult Activate(nint handle);
    CommandResult SetBounds(nint handle, RectI bounds);
    CommandResult BeginFrameDrag(nint handle, FrameEdge edge, int screenX, int screenY);

    /// <summary>
    /// The file name (without a folder) of the program a process runs, such as "game.exe", or null when it cannot be told (a program with more rights, one that has
    /// just ended). Used only to match the person's own list of programs that get no paper.
    /// </summary>
    string? ProcessName(uint processId) => null;

    event Action<WindowEvent>? Changed;
}

public enum DeskCommand
{
    None = 0,
    ShowDesk,
    HideDesk,
    ToggleDesk,
    ToggleDrawer,
    ToggleBookshelf,
    TogglePostBox,
    ToggleControlPanel,
    ToggleMemo,
    ToggleCalendar,
    OpenSettings,
    RestoreWindows,
    Quit,
}

public static class DeskCommands
{
    /// <summary>The command a command-line word stands for (without its dashes), or None.</summary>
    public static DeskCommand FromSwitch(string name) => name.Trim().ToLowerInvariant() switch
    {
        "show" => DeskCommand.ShowDesk,
        "hide" => DeskCommand.HideDesk,
        "toggle" => DeskCommand.ToggleDesk,
        "drawer" => DeskCommand.ToggleDrawer,
        "bookshelf" or "bookcase" or "apps" => DeskCommand.ToggleBookshelf,
        "post" or "postbox" => DeskCommand.TogglePostBox,
        "panel" or "controlpanel" => DeskCommand.ToggleControlPanel,
        "memo" => DeskCommand.ToggleMemo,
        "calendar" => DeskCommand.ToggleCalendar,
        "settings" => DeskCommand.OpenSettings,
        "restore-windows" => DeskCommand.RestoreWindows,
        "quit" or "exit" => DeskCommand.Quit,
        _ => DeskCommand.None,
    };

    /// <summary>The command-line word for a command (the one that <see cref="FromSwitch"/> turns back into it).</summary>
    public static string ToSwitch(DeskCommand command) => command switch
    {
        DeskCommand.ShowDesk => "show",
        DeskCommand.HideDesk => "hide",
        DeskCommand.ToggleDesk => "toggle",
        DeskCommand.ToggleDrawer => "drawer",
        DeskCommand.ToggleBookshelf => "bookshelf",
        DeskCommand.TogglePostBox => "post",
        DeskCommand.ToggleControlPanel => "panel",
        DeskCommand.ToggleMemo => "memo",
        DeskCommand.ToggleCalendar => "calendar",
        DeskCommand.OpenSettings => "settings",
        DeskCommand.RestoreWindows => "restore-windows",
        DeskCommand.Quit => "quit",
        _ => string.Empty,
    };
}
