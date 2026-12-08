using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Windows;

namespace WalnutDesk.Desktop.Paper;

/// <summary>Keeps one <see cref="PaperFrame"/> for each sheet, and restacks them when the order of the windows changes.</summary>
public sealed class PaperFrames : IDisposable
{
    private readonly PaperFrameServices _s;
    private readonly Dictionary<nint, PaperFrame> _frames = new();
    private nint _foreground;
    private bool _enabled = true;
    private bool _disposed;

    public PaperFrames(PaperFrameServices services)
    {
        _s = services;
        _s.Shell.Changed += OnPaper;
        _s.Registry.OrderChanged += Restack;
        _foreground = _s.Windows.Foreground;
        foreach (var sheet in _s.Shell.Sheets)
        {
            var frame = Ensure(sheet.Handle);
            frame.SetFocused(sheet.Handle == _foreground);
            frame.Update();
        }
    }

    public int Count => _frames.Count;

    /// <summary>How many frames have overlays on the screen now.</summary>
    public int ShownCount => _frames.Values.Count(f => f.IsShown);

    /// <summary>False puts all the paper away (the desk is not shown); true brings it back.</summary>
    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (_enabled == value) return;
            _enabled = value;
            RefreshAll();
        }
    }

    private PaperFrame Ensure(nint handle)
    {
        if (_frames.TryGetValue(handle, out var frame)) return frame;
        frame = new PaperFrame(_s, handle);
        _frames[handle] = frame;
        return frame;
    }

    private void OnPaper(PaperEvent e)
    {
        if (_disposed) return;
        var handle = e.Sheet.Handle;
        switch (e.Kind)
        {
            case PaperEventKind.Added:
                Ensure(handle).SetFocused(handle == _foreground);
                Ensure(handle).Update();
                BringBackIfLost(handle);
                break;
            case PaperEventKind.Removed:
                if (_frames.Remove(handle, out var gone)) gone.Dispose();
                break;
            case PaperEventKind.Focused:
                SetForeground(handle);
                break;
            case PaperEventKind.Reopened:
                Ensure(handle).Update();
                BringBackIfLost(handle);
                break;
            default:
                if (_frames.TryGetValue(handle, out var frame)) frame.Update();
                break;
        }
    }

    /// <summary>The window in front has changed: the sheet that was in front is dimmed and the new one brightened.</summary>
    public void SetForeground(nint handle)
    {
        if (_foreground == handle) return;
        var previous = _foreground;
        _foreground = handle;
        if (_frames.TryGetValue(previous, out var old)) old.SetFocused(false);
        if (_frames.TryGetValue(handle, out var now)) now.SetFocused(true);
        Restack();
    }

    /// <summary>Re-reads settings, lighting and windows for every sheet (after a setting changes, or the screens change).</summary>
    public void RefreshAll()
    {
        foreach (var frame in _frames.Values.ToArray()) frame.Update();
    }

    public void Restack()
    {
        if (_disposed) return;
        foreach (var frame in _frames.Values) frame.Restack();
    }

    /// <summary>A window that came up (or came back) with none of it on any screen is moved back onto one, so no sheet is ever lost off the edge.</summary>
    public void BringBackIfLost(nint handle)
    {
        // while the desk is put away it leaves every window exactly where the person put it
        if (!_s.Enabled()) return;
        var info = _s.Registry.Get(handle);
        var monitors = _s.Monitors();
        if (info is null || info.IsMinimized || info.IsMaximized || info.Flags.HasFlag(WindowFlags.Elevated) || monitors.Count == 0) return;
        var better = PaperLayout.BringBack(info.Bounds, monitors, 48, 32);
        if (better is null) return;
        var result = _s.Windows.SetBounds(handle, better.Value);
        _s.Log.Info("paper", "brought-back", ("title", info.Title), ("from", info.Bounds.ToString()), ("to", better.Value.ToString()), ("outcome", result.Outcome));
    }

    public void BringBackAllLost()
    {
        foreach (var handle in _frames.Keys.ToArray()) BringBackIfLost(handle);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _s.Shell.Changed -= OnPaper;
        _s.Registry.OrderChanged -= Restack;
        foreach (var frame in _frames.Values) frame.Dispose();
        _frames.Clear();
    }
}
