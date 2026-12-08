using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Windows;

namespace WalnutDesk.TestSupport;

/// <summary>A window system with windows a test makes up. Every command is recorded, and it answers the way Windows does: by changing the window and telling everyone.</summary>
public sealed class FakeWindowSystem : IWindowSystem
{
    private readonly Dictionary<nint, WindowInfo> _windows = new();
    private readonly List<nint> _z = new();   // front first
    private readonly Dictionary<nint, RectI> _restoreBounds = new();
    private nint _next = 0x1000;

    public const WindowFlags Normal = WindowFlags.Visible | WindowFlags.HasCaption | WindowFlags.Resizable;

    public List<MonitorInfo> MonitorList { get; } = new()
    {
        new MonitorInfo(1, "DISPLAY1", new RectI(0, 0, 1920, 1080), new RectI(0, 0, 1920, 1040), 96, true),
    };

    public List<string> Commands { get; } = new();

    /// <summary>Windows that refuse every command (a program with more rights, say).</summary>
    public HashSet<nint> Refusing { get; } = new();

    /// <summary>Whether a window agrees to close when asked. A program that asks "save changes?" does not.</summary>
    public bool ClosesWhenAsked { get; set; } = true;

    /// <summary>The program file names a test gives to process ids ("game.exe" for 200, say).</summary>
    public Dictionary<uint, string> ProcessNames { get; } = new();

    public string? ProcessName(uint processId) => ProcessNames.TryGetValue(processId, out var name) ? name : null;

    public nint Foreground { get; private set; }

    /// <summary>Raised whenever another window gets the keyboard (a window of a program, or an overlay of the desk).</summary>
    public event Action<nint>? ForegroundChanged;

    private void Take(nint handle)
    {
        Foreground = handle;
        ForegroundChanged?.Invoke(handle);
    }

    /// <summary>The keyboard went to a window that is not in the list (one of the desk's own).</summary>
    public void KeyboardTo(nint handle)
    {
        if (Foreground == handle) return;
        Take(handle);
        Raise(WindowEventKind.Focused, handle);
    }

    public IReadOnlyList<MonitorInfo> Monitors => MonitorList;

    public event Action<WindowEvent>? Changed;

    public nint Add(string title, RectI bounds, uint processId = 100, string className = "TestWindow", WindowFlags flags = Normal, uint dpi = 96)
    {
        var h = _next;
        _next += 0x10;
        _windows[h] = new WindowInfo(h, processId, processId + 1, title, className, bounds, flags, 0, dpi, 1);
        _z.Insert(0, h);
        Take(h);
        Raise(WindowEventKind.Created, h);
        Raise(WindowEventKind.Focused, h);
        return h;
    }

    public void Remove(nint handle)
    {
        if (!_windows.Remove(handle)) return;
        _z.Remove(handle);
        if (Foreground == handle) Take(_z.Count > 0 ? _z[0] : 0);
        Raise(WindowEventKind.Destroyed, handle);
    }

    /// <summary>A new window gets this number (after it was removed), to test that a number reused by another program is not taken for the old window.</summary>
    public nint AddWithHandle(nint handle, string title, RectI bounds, uint processId, string className = "TestWindow")
    {
        _windows[handle] = new WindowInfo(handle, processId, processId + 1, title, className, bounds, Normal, 0, 96, 1);
        _z.Insert(0, handle);
        Take(handle);
        Raise(WindowEventKind.Created, handle);
        return handle;
    }

    public void Modify(nint handle, Func<WindowInfo, WindowInfo> edit, WindowEventKind kind)
    {
        if (!_windows.TryGetValue(handle, out var w)) return;
        _windows[handle] = edit(w);
        Raise(kind, handle);
    }

    public void MoveTo(nint handle, RectI bounds) => Modify(handle, w => w with { Bounds = bounds }, WindowEventKind.Moved);

    public void Retitle(nint handle, string title) => Modify(handle, w => w with { Title = title }, WindowEventKind.TitleChanged);

    public void Raise(WindowEventKind kind, nint handle) => Changed?.Invoke(new WindowEvent(kind, handle));

    public IReadOnlyList<WindowInfo> Enumerate() => _z.Select(h => _windows[h]).ToList();

    public IReadOnlyList<nint> ZOrder => _z;

    public WindowInfo? Query(nint handle) => _windows.TryGetValue(handle, out var w) ? w : null;

    private CommandResult Do(string name, nint handle, Func<WindowInfo, WindowInfo> edit, WindowEventKind kind)
    {
        Commands.Add($"{name} {handle:X}");
        if (!_windows.TryGetValue(handle, out var w)) return CommandResult.Gone;
        if (Refusing.Contains(handle)) return CommandResult.Refused();
        _windows[handle] = edit(w);
        Raise(kind, handle);
        return CommandResult.Ok;
    }

    public CommandResult Minimize(nint handle) => Do("minimize", handle, w => w with { Flags = w.Flags | WindowFlags.Minimized }, WindowEventKind.Minimized);

    /// <summary>Like SW_RESTORE: a minimised window comes back as it was (opened out if it was); one that is opened out goes back to its own size.</summary>
    public CommandResult Restore(nint handle)
    {
        var wasMinimized = _windows.TryGetValue(handle, out var before) && before.IsMinimized;
        return Do("restore", handle, w =>
        {
            if (w.IsMinimized) return w with { Flags = w.Flags & ~WindowFlags.Minimized };
            var bounds = _restoreBounds.TryGetValue(handle, out var r) ? r : w.Bounds;
            return w with { Flags = w.Flags & ~WindowFlags.Maximized, Bounds = bounds };
        }, wasMinimized ? WindowEventKind.Restored : WindowEventKind.Moved);
    }

    public CommandResult Maximize(nint handle) => Do("maximize", handle, w =>
    {
        if (!w.IsMaximized) _restoreBounds[handle] = w.Bounds;
        return w with { Flags = (w.Flags & ~WindowFlags.Minimized) | WindowFlags.Maximized, Bounds = MonitorList[0].WorkArea };
    }, WindowEventKind.Moved);

    public CommandResult RequestClose(nint handle)
    {
        Commands.Add($"close {handle:X}");
        if (!_windows.ContainsKey(handle)) return CommandResult.Gone;
        if (Refusing.Contains(handle)) return CommandResult.Refused();
        if (ClosesWhenAsked) Remove(handle);
        return CommandResult.Ok;
    }

    public CommandResult Activate(nint handle)
    {
        Commands.Add($"activate {handle:X}");
        if (!_windows.ContainsKey(handle)) return CommandResult.Gone;
        if (Refusing.Contains(handle)) return CommandResult.Refused();
        _z.Remove(handle);
        _z.Insert(0, handle);
        Take(handle);
        Raise(WindowEventKind.Focused, handle);
        return CommandResult.Ok;
    }

    public CommandResult SetBounds(nint handle, RectI bounds) => Do("setbounds " + bounds, handle, w => w with { Bounds = bounds }, WindowEventKind.Moved);

    public CommandResult BeginFrameDrag(nint handle, FrameEdge edge, int screenX, int screenY)
    {
        Commands.Add($"drag {handle:X} {edge}");
        return _windows.ContainsKey(handle) ? (Refusing.Contains(handle) ? CommandResult.Refused() : CommandResult.Ok) : CommandResult.Gone;
    }
}
