using System.Runtime.InteropServices;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Scheduling;
using WalnutDesk.Core.Windows;
using WalnutDesk.WindowsInterop.Native;

namespace WalnutDesk.WindowsInterop.Win32;

/// <summary>
/// The windows of the session as Windows reports them. Changes arrive as events from Windows' own accessibility event hooks (no polling), and the few commands
/// that are allowed are sent as the messages a person's own clicks would send. Nothing here kills a process, changes a window's styles, or injects anything
/// into another program.
/// </summary>
internal sealed class Win32WindowSystem : IWindowSystem, IDisposable
{
    private readonly ILog _log;
    private readonly IScheduler _scheduler;
    private readonly uint _ownProcess;
    private readonly bool _selfElevated;
    private readonly List<nint> _hooks = new();
    private readonly WinEventProc _callback;                           // held in a field: Windows calls it for as long as the hooks exist
    private readonly HashSet<nint> _pendingMoves = new();
    private readonly Dictionary<uint, (bool? Elevated, double At)> _elevation = new();
    private readonly char[] _text = new char[512];
    private bool _flushScheduled;
    private bool _started;
    private bool _disposed;

    public Win32WindowSystem(IScheduler scheduler, ILog log)
    {
        _scheduler = scheduler;
        _log = log;
        _ownProcess = Kernel32.GetCurrentProcessId();
        _selfElevated = ElevationOfProcess(Kernel32.GetCurrentProcess()) == true;
        _callback = OnWinEvent;
    }

    public event Action<WindowEvent>? Changed;

    public nint Foreground => User32.GetForegroundWindow();

    // ------------------------------------------------------------------------------------------------------------------------------- events

    /// <summary>Starts listening to Windows for changes. Idempotent.</summary>
    public void Start()
    {
        if (_started || _disposed) return;
        _started = true;
        Hook(WinEvent.SystemForeground, WinEvent.SystemForeground);
        Hook(WinEvent.SystemMoveSizeStart, WinEvent.SystemMoveSizeEnd);
        Hook(WinEvent.SystemMinimizeStart, WinEvent.SystemMinimizeEnd);
        Hook(WinEvent.ObjectCreate, WinEvent.ObjectReorder);          // create, destroy, show, hide, reorder
        Hook(WinEvent.ObjectLocationChange, WinEvent.ObjectNameChange);  // location change, name change
        Hook(WinEvent.ObjectCloaked, WinEvent.ObjectUncloaked);
        _log.Info("windows", "hooks-installed", ("count", _hooks.Count));
    }

    private void Hook(uint min, uint max)
    {
        var h = User32.SetWinEventHook(min, max, 0, _callback, 0, 0, WinEvent.OutOfContext | WinEvent.SkipOwnProcess);
        if (h == 0) _log.Warn("windows", "hook-failed", ("min", $"0x{min:X}"), ("max", $"0x{max:X}"), ("error", Marshal.GetLastWin32Error()));
        else _hooks.Add(h);
    }

    private void OnWinEvent(nint hook, uint eventType, nint hwnd, int idObject, int idChild, uint eventThread, uint eventTime)
    {
        try
        {
            if (idObject != WinEvent.ObjIdWindow || idChild != 0 || hwnd == 0) return;

            WindowEventKind kind;
            switch (eventType)
            {
                case WinEvent.ObjectCreate: kind = WindowEventKind.Created; break;
                case WinEvent.ObjectDestroy: kind = WindowEventKind.Destroyed; break;
                case WinEvent.ObjectShow: kind = WindowEventKind.Shown; break;
                case WinEvent.ObjectHide: kind = WindowEventKind.Hidden; break;
                case WinEvent.ObjectReorder: kind = WindowEventKind.Reordered; break;
                case WinEvent.ObjectNameChange: kind = WindowEventKind.TitleChanged; break;
                case WinEvent.ObjectCloaked: kind = WindowEventKind.Cloaked; break;
                case WinEvent.ObjectUncloaked: kind = WindowEventKind.Uncloaked; break;
                case WinEvent.SystemForeground: kind = WindowEventKind.Focused; break;
                case WinEvent.SystemMinimizeStart: kind = WindowEventKind.Minimized; break;
                case WinEvent.SystemMinimizeEnd: kind = WindowEventKind.Restored; break;
                case WinEvent.SystemMoveSizeStart: kind = WindowEventKind.MoveStarted; break;
                case WinEvent.SystemMoveSizeEnd: kind = WindowEventKind.MoveEnded; break;
                case WinEvent.ObjectLocationChange:
                    if (IsTopLevel(hwnd)) QueueMove(hwnd);
                    return;
                default: return;
            }

            // the same events come from windows inside other windows (buttons, panes); only the top-level ones matter here.
            // A destroyed window cannot be asked anything, so its event is passed on and whoever knows the handle decides.
            if (kind != WindowEventKind.Destroyed && kind != WindowEventKind.Reordered && !IsTopLevel(hwnd)) return;
            Changed?.Invoke(new WindowEvent(kind, hwnd));
        }
        catch (Exception ex)
        {
            _log.Error("windows", "event-failed", ex, ("event", $"0x{eventType:X}"));
        }
    }

    private static bool IsTopLevel(nint hwnd)
    {
        var parent = User32.GetAncestor(hwnd, Gw.GaParent);
        return parent == 0 || parent == User32.GetDesktopWindow();
    }

    /// <summary>A window being dragged reports every pixel it moves. They are gathered and passed on a few milliseconds later, once per window.</summary>
    private void QueueMove(nint hwnd)
    {
        _pendingMoves.Add(hwnd);
        if (_flushScheduled) return;
        _flushScheduled = true;
        _scheduler.After(TimeSpan.FromMilliseconds(8), FlushMoves);
    }

    private void FlushMoves()
    {
        _flushScheduled = false;
        if (_pendingMoves.Count == 0) return;
        var moved = _pendingMoves.ToArray();
        _pendingMoves.Clear();
        foreach (var h in moved) Changed?.Invoke(new WindowEvent(WindowEventKind.Moved, h));
    }

    // ------------------------------------------------------------------------------------------------------------------------------- looking

    public IReadOnlyList<WindowInfo> Enumerate()
    {
        var list = new List<WindowInfo>(64);
        User32.EnumWindows((h, _) =>
        {
            try
            {
                var info = Describe(h);
                if (info is not null) list.Add(info);
            }
            catch (Exception ex) { _log.Error("windows", "describe-failed", ex, ("handle", h)); }
            return true;
        }, 0);
        return list;
    }

    public WindowInfo? Query(nint handle) => handle == 0 ? null : Describe(handle);

    private WindowInfo? Describe(nint hwnd)
    {
        if (!User32.IsWindow(hwnd)) return null;

        var style = (uint)User32.GetWindowLongPtr(hwnd, Gwl.Style);
        var ex = (uint)User32.GetWindowLongPtr(hwnd, Gwl.ExStyle);
        var flags = WindowFlags.None;
        if (User32.IsWindowVisible(hwnd)) flags |= WindowFlags.Visible;
        var minimized = User32.IsIconic(hwnd);
        var maximized = User32.IsZoomed(hwnd);
        if (minimized) flags |= WindowFlags.Minimized;
        if (maximized) flags |= WindowFlags.Maximized;
        if ((style & Ws.Caption) == Ws.Caption) flags |= WindowFlags.HasCaption;
        if ((style & Ws.ThickFrame) != 0) flags |= WindowFlags.Resizable;
        if ((style & Ws.Child) != 0) flags |= WindowFlags.Child;
        if ((style & Ws.Disabled) != 0) flags |= WindowFlags.Disabled;
        if ((ex & Ws.ExToolWindow) != 0) flags |= WindowFlags.ToolWindow;
        if ((ex & Ws.ExNoActivate) != 0) flags |= WindowFlags.NoActivate;
        if ((ex & Ws.ExTopMost) != 0) flags |= WindowFlags.TopMost;
        if ((ex & Ws.ExLayered) != 0 && (ex & Ws.ExTransparent) != 0) flags |= WindowFlags.LayeredTransparent;
        var owner = User32.GetWindow(hwnd, Gw.Owner);
        if (owner != 0) flags |= WindowFlags.Owned;
        if (DwmApi.DwmGetWindowAttribute(hwnd, Dwm.Cloaked, out int cloaked, sizeof(int)) == 0 && cloaked != 0) flags |= WindowFlags.Cloaked;

        var thread = User32.GetWindowThreadProcessId(hwnd, out var pid);
        if (pid != _ownProcess && !_selfElevated && IsElevated(pid)) flags |= WindowFlags.Elevated;

        var monitor = User32.MonitorFromWindow(hwnd, 2);   // MONITOR_DEFAULTTONEAREST
        var bounds = BoundsOf(hwnd, minimized);
        if (!minimized && !maximized && IsFullScreen(bounds, monitor, flags)) flags |= WindowFlags.Fullscreen;
        var dpi = User32.GetDpiForWindow(hwnd);

        return new WindowInfo(hwnd, pid, thread, TitleOf(hwnd), ZOrder.ClassOf(hwnd), bounds, flags, owner, dpi == 0 ? Dpi.Reference : dpi, monitor);
    }

    private string TitleOf(nint hwnd)
    {
        var n = User32.GetWindowTextW(hwnd, _text, _text.Length);
        return n > 0 ? new string(_text, 0, n) : string.Empty;
    }

    /// <summary>
    /// The rectangle a person sees. A window's own rectangle includes an invisible border of a few pixels on the sides and the bottom (the grip for resizing), so
    /// the one the desktop window manager reports for the visible frame is used. A minimised window has no place on screen; where it will come back to is used.
    /// </summary>
    private static RectI BoundsOf(nint hwnd, bool minimized)
    {
        if (minimized)
        {
            var placement = new WINDOWPLACEMENT { Length = (uint)Marshal.SizeOf<WINDOWPLACEMENT>() };
            if (User32.GetWindowPlacement(hwnd, ref placement))
            {
                var r = placement.RcNormalPosition;
                return RectI.FromLtrb(r.Left, r.Top, r.Right, r.Bottom);
            }
            return RectI.Empty;
        }
        if (DwmApi.DwmGetWindowAttribute(hwnd, Dwm.ExtendedFrameBounds, out RECT frame, Marshal.SizeOf<RECT>()) == 0 && frame.Width > 0)
            return RectI.FromLtrb(frame.Left, frame.Top, frame.Right, frame.Bottom);
        return User32.GetWindowRect(hwnd, out var w) ? RectI.FromLtrb(w.Left, w.Top, w.Right, w.Bottom) : RectI.Empty;
    }

    private static bool IsFullScreen(RectI bounds, nint monitor, WindowFlags flags)
    {
        if (monitor == 0 || bounds.IsEmpty) return false;
        var info = new MONITORINFOEXW { CbSize = (uint)Marshal.SizeOf<MONITORINFOEXW>() };
        if (!User32.GetMonitorInfoW(monitor, ref info)) return false;
        var m = RectI.FromLtrb(info.RcMonitor.Left, info.RcMonitor.Top, info.RcMonitor.Right, info.RcMonitor.Bottom);
        return bounds.Contains(m);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- rights

    /// <summary>Whether a program runs with more rights than this one. The answer is kept for a minute (a program does not change its rights while it runs).</summary>
    private bool IsElevated(uint pid)
    {
        var now = _scheduler.NowMs;
        if (_elevation.TryGetValue(pid, out var known) && now - known.At < 60_000) return known.Elevated != false;
        bool? result = null;
        var process = Kernel32.OpenProcess(Kernel32.ProcessQueryLimitedInformation, false, pid);
        if (process != 0)
        {
            try { result = ElevationOfProcess(process); }
            finally { Kernel32.CloseHandle(process); }
        }
        if (_elevation.Count > 512) _elevation.Clear();
        _elevation[pid] = (result, now);
        // a program whose rights cannot be read at all is treated like an elevated one: it cannot be controlled from here either
        return result != false;
    }

    private static bool? ElevationOfProcess(nint process)
    {
        if (!AdvApi32.OpenProcessToken(process, AdvApi32.TokenQuery, out var token)) return null;
        try
        {
            return AdvApi32.GetTokenInformation(token, AdvApi32.TokenElevationClass, out var elevation, Marshal.SizeOf<TOKEN_ELEVATION>(), out _) ? elevation.TokenIsElevated != 0 : null;
        }
        finally { Kernel32.CloseHandle(token); }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- program names

    private readonly Dictionary<uint, (string? Name, double At)> _names = new();

    /// <summary>The file name of the program a process runs. Kept for a minute: a window's program does not change, and the same one is asked about for every window it has.</summary>
    public string? ProcessName(uint processId)
    {
        if (processId == 0) return null;
        var now = _scheduler.NowMs;
        if (_names.TryGetValue(processId, out var known) && now - known.At < 60_000) return known.Name;
        string? name = null;
        var process = Kernel32.OpenProcess(Kernel32.ProcessQueryLimitedInformation, false, processId);
        if (process != 0)
        {
            try
            {
                var buffer = new char[1024];
                var size = (uint)buffer.Length;
                if (Kernel32.QueryFullProcessImageNameW(process, 0, buffer, ref size) && size > 0)
                {
                    var full = new string(buffer, 0, (int)size);
                    var cut = full.LastIndexOf('\\');
                    name = cut >= 0 ? full[(cut + 1)..] : full;
                }
            }
            finally { Kernel32.CloseHandle(process); }
        }
        if (_names.Count > 512) _names.Clear();
        _names[processId] = (name, now);
        return name;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- monitors

    public IReadOnlyList<MonitorInfo> Monitors
    {
        get
        {
            var list = new List<MonitorInfo>(4);
            User32.EnumDisplayMonitors(0, 0, (nint monitor, nint hdc, ref RECT rect, nint lParam) =>
            {
                var info = new MONITORINFOEXW { CbSize = (uint)Marshal.SizeOf<MONITORINFOEXW>() };
                if (!User32.GetMonitorInfoW(monitor, ref info)) return true;
                uint dpi = Dpi.Reference;
                if (ShCore.GetDpiForMonitor(monitor, 0, out var dx, out _) == 0 && dx != 0) dpi = dx;   // MDT_EFFECTIVE_DPI
                list.Add(new MonitorInfo(
                    monitor,
                    info.SzDevice ?? string.Empty,
                    RectI.FromLtrb(info.RcMonitor.Left, info.RcMonitor.Top, info.RcMonitor.Right, info.RcMonitor.Bottom),
                    RectI.FromLtrb(info.RcWork.Left, info.RcWork.Top, info.RcWork.Right, info.RcWork.Bottom),
                    dpi,
                    (info.DwFlags & 1) != 0));    // MONITORINFOF_PRIMARY
                return true;
            }, 0);
            list.Sort((a, b) => b.IsPrimary.CompareTo(a.IsPrimary));
            return list;
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- commands

    private static CommandResult Classify(int error) => error switch
    {
        ErrorCodes.AccessDenied => CommandResult.Refused(error),
        ErrorCodes.InvalidWindowHandle => CommandResult.Gone,
        _ => CommandResult.Failed(error),
    };

    private CommandResult SysCommand(nint handle, uint command)
    {
        if (handle == 0 || !User32.IsWindow(handle)) return CommandResult.Gone;
        // posted, not sent: a program that is not answering must not hold this one up
        if (User32.PostMessageW(handle, Wm.SysCommand, command, 0)) return CommandResult.Ok;
        var result = Classify(Marshal.GetLastWin32Error());
        _log.Debug("windows", "command-not-sent", ("handle", handle), ("command", $"0x{command:X}"), ("outcome", result.Outcome));
        return result;
    }

    public CommandResult Minimize(nint handle) => SysCommand(handle, Sc.Minimize);
    public CommandResult Restore(nint handle) => SysCommand(handle, Sc.Restore);
    public CommandResult Maximize(nint handle) => SysCommand(handle, Sc.Maximize);

    public CommandResult RequestClose(nint handle)
    {
        if (handle == 0 || !User32.IsWindow(handle)) return CommandResult.Gone;
        // the same polite request the close button makes; the program may ask the person about unsaved work, or decline
        if (User32.PostMessageW(handle, Wm.Close, 0, 0)) return CommandResult.Ok;
        return Classify(Marshal.GetLastWin32Error());
    }

    public CommandResult Activate(nint handle)
    {
        if (handle == 0 || !User32.IsWindow(handle)) return CommandResult.Gone;
        if (User32.IsIconic(handle)) User32.ShowWindowAsync(handle, Sw.Restore);
        if (User32.SetForegroundWindow(handle)) return CommandResult.Ok;
        // Windows allows only the program the person is working in to take the front; when it says no, the window is at least raised
        User32.BringWindowToTop(handle);
        return CommandResult.Refused(Marshal.GetLastWin32Error());
    }

    public CommandResult SetBounds(nint handle, RectI bounds)
    {
        if (handle == 0 || !User32.IsWindow(handle)) return CommandResult.Gone;
        if (User32.IsIconic(handle) || User32.IsZoomed(handle)) return CommandResult.NotSupported;
        if (!User32.GetWindowRect(handle, out var window)) return Classify(Marshal.GetLastWin32Error());
        var visible = window;
        if (DwmApi.DwmGetWindowAttribute(handle, Dwm.ExtendedFrameBounds, out RECT frame, Marshal.SizeOf<RECT>()) == 0 && frame.Width > 0) visible = frame;
        // the rectangle asked for is the visible one; the window's own is a little larger on the sides and the bottom
        var left = bounds.X - (visible.Left - window.Left);
        var top = bounds.Y - (visible.Top - window.Top);
        var width = bounds.Width + (visible.Left - window.Left) + (window.Right - visible.Right);
        var height = bounds.Height + (visible.Top - window.Top) + (window.Bottom - visible.Bottom);
        // asynchronous: the program is told in its own time
        if (User32.SetWindowPos(handle, 0, left, top, width, height, Swp.NoZOrder | Swp.NoActivate | Swp.AsyncWindowPos)) return CommandResult.Ok;
        return Classify(Marshal.GetLastWin32Error());
    }

    public CommandResult BeginFrameDrag(nint handle, FrameEdge edge, int screenX, int screenY)
    {
        if (handle == 0 || !User32.IsWindow(handle)) return CommandResult.Gone;
        if (User32.IsIconic(handle) || User32.IsZoomed(handle)) return CommandResult.NotSupported;
        // the pointer is held by the desk's own window; letting go of it lets the program's window take it for the system's move or resize
        User32.ReleaseCapture();
        User32.SetForegroundWindow(handle);
        var lParam = (nint)((((uint)(short)screenY & 0xFFFF) << 16) | ((uint)(short)screenX & 0xFFFF));
        if (User32.PostMessageW(handle, Wm.NcLButtonDown, (nuint)(int)edge, lParam)) return CommandResult.Ok;
        return Classify(Marshal.GetLastWin32Error());
    }

    // ------------------------------------------------------------------------------------------------------------------------------- end

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var h in _hooks) User32.UnhookWinEvent(h);
        _hooks.Clear();
        _pendingMoves.Clear();
    }
}
