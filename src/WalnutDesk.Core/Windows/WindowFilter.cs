namespace WalnutDesk.Core.Windows;

/// <summary>
/// Which windows get a sheet of paper. A paper frame is for a program's main window the person works in; it is never for the taskbar, the desktop, a
/// tool tip, a menu, a dialog that belongs to another window, a window that is not really on screen, or anything of this program's own.
/// </summary>
public static class WindowFilter
{
    private static readonly HashSet<string> ShellClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland",
        "XamlExplorerHostIslandWindow", "Windows.UI.Core.CoreWindow", "SysShadow", "tooltips_class32", "#32768", "#32770x", "IME", "MSCTFIME UI",
        "Button", "ForegroundStaging", "MultitaskingViewFrame", "TaskListThumbnailWnd", "TaskListOverlayWnd", "Shell_InputSwitchTopLevelWindow",
        "ApplicationManager_ImmersiveShellWindow", "SearchApp", "StartMenuExperienceHost", "LockScreenBackstopFrame", "Windows.UI.Input.InputSite.WindowClass",
    };

    /// <summary>The reason a window is not wanted, or null when it is.</summary>
    public static string? Reject(WindowInfo w, uint ownProcessId, Func<nint, bool>? isOwnWindow = null)
    {
        if (w.Handle == 0) return "no-handle";
        if (isOwnWindow?.Invoke(w.Handle) == true || (ownProcessId != 0 && w.ProcessId == ownProcessId)) return "own";
        if (ShellClasses.Contains(w.ClassName)) return "shell";
        if (w.Flags.HasFlag(WindowFlags.Child)) return "child";
        if (w.Flags.HasFlag(WindowFlags.Elevated)) return "elevated";
        if (w.IsToolWindow && !w.Flags.HasFlag(WindowFlags.HasCaption)) return "tool";
        if (w.IsToolWindow) return "tool";
        if (w.Flags.HasFlag(WindowFlags.NoActivate)) return "noactivate";
        if (w.Owner != 0) return "owned";
        if (w.IsCloaked) return "cloaked";
        if (w.Flags.HasFlag(WindowFlags.LayeredTransparent)) return "click-through";
        if (!w.IsVisible && !w.IsMinimized) return "hidden";
        if (!w.Flags.HasFlag(WindowFlags.HasCaption)) return "no-caption";
        if (!w.IsMinimized && (w.Bounds.Width < 120 || w.Bounds.Height < 60)) return "tiny";
        if (string.IsNullOrWhiteSpace(w.Title)) return "untitled";
        if (w.Flags.HasFlag(WindowFlags.Fullscreen)) return "fullscreen";
        return null;
    }

    public static bool WantsPaper(WindowInfo w, uint ownProcessId, Func<nint, bool>? isOwnWindow = null) => Reject(w, ownProcessId, isOwnWindow) is null;
}
