using WalnutDesk.Core.IO;
using WalnutDesk.Core.Windows;

namespace WalnutDesk.Desktop.Tracking;

/// <summary>
/// The windows that get paper, kept up to date. It is told of changes by events (one window is looked at again each time) and can be made to look at everything
/// again (<see cref="Refresh"/>): at the start, after the monitors change, and after the computer wakes. Windows reuses handles, so a handle that comes back with
/// another program or thread behind it is a new window: the old one is reported as gone first.
/// </summary>
public sealed class WindowRegistry
{
    private readonly IWindowSystem _windows;
    private readonly uint _ownProcess;
    private readonly Func<WindowInfo, bool>? _excluded;
    private readonly ILog _log;
    private readonly Dictionary<nint, WindowInfo> _known = new();
    private List<nint> _order = new();

    public WindowRegistry(IWindowSystem windows, uint ownProcessId, Func<WindowInfo, bool>? excluded = null, ILog? log = null)
    {
        _windows = windows;
        _ownProcess = ownProcessId;
        _excluded = excluded;
        _log = log ?? NullLog.Instance;
    }

    /// <summary>A window got paper (or was minimised and now has a card).</summary>
    public event Action<WindowInfo>? Added;
    /// <summary>Something about a window changed: the old and the new picture of it.</summary>
    public event Action<WindowInfo, WindowInfo>? Changed;
    /// <summary>A window is gone, or no longer one that gets paper: its last picture.</summary>
    public event Action<WindowInfo>? Removed;
    /// <summary>The stacking order of the windows changed.</summary>
    public event Action? OrderChanged;

    public int Count => _known.Count;

    /// <summary>The handles, topmost first.</summary>
    public IReadOnlyList<nint> Order => _order;

    public IReadOnlyList<WindowInfo> Windows => _order.Where(_known.ContainsKey).Select(h => _known[h]).ToList();

    public WindowInfo? Get(nint handle) => _known.TryGetValue(handle, out var info) ? info : null;

    public bool Contains(nint handle) => _known.ContainsKey(handle);

    private bool IsWanted(WindowInfo info) => WindowFilter.WantsPaper(info, _ownProcess) && _excluded?.Invoke(info) != true;

    /// <summary>Looks at every window again.</summary>
    public void Refresh()
    {
        var wanted = new List<WindowInfo>();
        foreach (var window in _windows.Enumerate())
            if (IsWanted(window)) wanted.Add(window);

        var seen = new HashSet<nint>();
        foreach (var window in wanted)
        {
            seen.Add(window.Handle);
            Upsert(window);
        }
        foreach (var handle in _known.Keys.Where(h => !seen.Contains(h)).ToList()) Remove(handle);

        var order = wanted.Select(w => w.Handle).ToList();
        if (!order.SequenceEqual(_order))
        {
            _order = order;
            OrderChanged?.Invoke();
        }
    }

    /// <summary>Takes in one event from the window system.</summary>
    public void Apply(WindowEvent e)
    {
        if (e.Handle == 0) return;
        if (e.Kind == WindowEventKind.Destroyed)
        {
            Remove(e.Handle);
            return;
        }

        var info = _windows.Query(e.Handle);
        if (info is null || !IsWanted(info))
        {
            Remove(e.Handle);       // hidden, cloaked, turned into something else: it no longer has paper
            return;
        }

        var isNew = !_known.ContainsKey(e.Handle) || IsAnotherWindow(_known[e.Handle], info);
        Upsert(info);
        if (isNew && !_order.Contains(e.Handle))
        {
            _order.Insert(0, e.Handle);        // a new window opens on top
            OrderChanged?.Invoke();
        }
        else if (e.Kind == WindowEventKind.Focused && _order.Count > 0 && _order[0] != e.Handle)
        {
            _order.Remove(e.Handle);
            _order.Insert(0, e.Handle);        // the window that is used comes to the top
            OrderChanged?.Invoke();
        }
    }

    /// <summary>The same handle, but a different program or thread behind it: Windows has made a new window with an old number.</summary>
    private static bool IsAnotherWindow(WindowInfo old, WindowInfo now) => old.ProcessId != now.ProcessId || old.ThreadId != now.ThreadId;

    private void Upsert(WindowInfo info)
    {
        if (_known.TryGetValue(info.Handle, out var old))
        {
            if (IsAnotherWindow(old, info))
            {
                _log.Debug("tracking", "handle-reused", ("handle", info.Handle), ("oldProcess", old.ProcessId), ("newProcess", info.ProcessId));
                Remove(info.Handle);
            }
            else
            {
                if (old == info) return;
                _known[info.Handle] = info;
                Changed?.Invoke(old, info);
                return;
            }
        }
        _known[info.Handle] = info;
        Added?.Invoke(info);
    }

    private void Remove(nint handle)
    {
        if (!_known.Remove(handle, out var old)) return;
        _order.Remove(handle);
        Removed?.Invoke(old);
    }
}
