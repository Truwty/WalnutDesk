using WalnutDesk.Core;
using WalnutDesk.Core.Windows;

namespace WalnutDesk.Desktop.Desk;

/// <summary>Where the desk is in relation to the person's windows.</summary>
public enum DeskPresence
{
    /// <summary>Put away: no desk and no paper; Windows looks as it always does. The icon, the shortcut keys and the panels still work.</summary>
    Away,
    /// <summary>Behind the windows: the room shows wherever no window covers it, and each window has its paper.</summary>
    Behind,
    /// <summary>In front of everything, to look at the desk and use what is on it.</summary>
    Forward,
}

/// <summary>What the menu of the notification-area icon needs to know.</summary>
public sealed record TrayMenuState(DeskPresence Presence, int Unread, bool CanRestoreWindows, bool StartWithWindows, Func<ShortcutSlot, string?> ChordFor);

/// <summary>The menu of the desk's icon in the notification area: the way back to everything when the desk is out of sight.</summary>
public static class TrayMenus
{
    public static IReadOnlyList<TrayMenuItem> Build(TrayMenuState state)
    {
        string WithChord(string text, ShortcutSlot slot) => state.ChordFor(slot) is { Length: > 0 } chord ? text + "\t" + chord : text;
        var unread = state.Unread > 0 ? $" ({state.Unread} unread)" : string.Empty;

        return new List<TrayMenuItem>
        {
            new(TrayCommand.Show, state.Presence switch
            {
                DeskPresence.Away => "Show the desk",
                DeskPresence.Behind => "Bring the desk forward",
                _ => "Put the desk behind my windows",
            }),
            new(TrayCommand.Hide, "Put the desk away", Enabled: state.Presence != DeskPresence.Away),
            Separator,
            new(TrayCommand.Drawer, WithChord("Drawer", ShortcutSlot.Drawer)),
            new(TrayCommand.Bookshelf, WithChord("Bookshelf", ShortcutSlot.Bookshelf)),
            new(TrayCommand.PostBox, WithChord("Post box" + unread, ShortcutSlot.PostBox)),
            new(TrayCommand.ControlPanel, WithChord("Control panel", ShortcutSlot.ControlPanel)),
            new(TrayCommand.Calendar, "Calendar"),
            new(TrayCommand.Memo, WithChord("Memo pad", ShortcutSlot.Memo)),
            Separator,
            new(TrayCommand.RestoreWindows, "Unfold all my windows", Enabled: state.CanRestoreWindows),
            new(TrayCommand.Settings, "Settings"),
            new(TrayCommand.StartWithWindows, "Start with Windows", Checked: state.StartWithWindows),
            Separator,
            new(TrayCommand.Quit, "Quit " + Branding.ShortName),
        };
    }

    private static TrayMenuItem Separator => new(TrayCommand.Show, string.Empty, Separator: true);

    /// <summary>The words shown when the pointer rests on the icon.</summary>
    public static string Tooltip(DeskPresence presence, int unread)
    {
        var text = Branding.ProductName;
        if (presence == DeskPresence.Away) text += " (put away)";
        if (unread > 0) text += unread == 1 ? ": 1 unread letter" : $": {unread} unread letters";
        return text;
    }

    /// <summary>The desk command a tray command stands for (None for the ones that are not a command of the desk's own).</summary>
    public static DeskCommand CommandFor(TrayCommand command) => command switch
    {
        TrayCommand.Show => DeskCommand.ToggleDesk,
        TrayCommand.Hide => DeskCommand.HideDesk,
        TrayCommand.Drawer => DeskCommand.ToggleDrawer,
        TrayCommand.Bookshelf => DeskCommand.ToggleBookshelf,
        TrayCommand.PostBox => DeskCommand.TogglePostBox,
        TrayCommand.ControlPanel => DeskCommand.ToggleControlPanel,
        TrayCommand.Memo => DeskCommand.ToggleMemo,
        TrayCommand.Calendar => DeskCommand.ToggleCalendar,
        TrayCommand.Settings => DeskCommand.OpenSettings,
        TrayCommand.RestoreWindows => DeskCommand.RestoreWindows,
        TrayCommand.Quit => DeskCommand.Quit,
        _ => DeskCommand.None,
    };
}
