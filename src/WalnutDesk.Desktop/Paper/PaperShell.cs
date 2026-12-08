using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Scheduling;
using WalnutDesk.Core.Windows;
using WalnutDesk.Desktop.Tracking;

namespace WalnutDesk.Desktop.Paper;

/// <summary>A window as a sheet of paper is in one of two places: out on the desk (open), or folded up (the window is minimised and lies on the desk as a card).</summary>
public enum PaperPhase { Open, Folded }

/// <summary>One program's window as the desk sees it.</summary>
public sealed class PaperSheet
{
    internal PaperSheet(WindowInfo info, DateTimeOffset now)
    {
        Info = info;
        Phase = info.IsMinimized ? PaperPhase.Folded : PaperPhase.Open;
        FoldedAt = info.IsMinimized ? now : null;
        NormalBounds = info.IsMaximized ? RectI.Empty : info.Bounds;
        UnfoldedBounds = info.IsMaximized ? info.Bounds : RectI.Empty;
        WasMaximizedWhenFolded = info.IsMinimized && info.IsMaximized;
    }

    public nint Handle => Info.Handle;
    public WindowInfo Info { get; internal set; }
    public string Title => Info.Title;
    public PaperPhase Phase { get; internal set; }
    public bool IsMaximized => Info.IsMaximized;
    public RectI Bounds => Info.Bounds;

    /// <summary>Where the sheet lies when it is neither opened out nor folded. Kept apart from <see cref="UnfoldedBounds"/>, so that folding or opening out never loses either.</summary>
    public RectI NormalBounds { get; internal set; }

    /// <summary>Where the sheet lies when opened out to fill the desk.</summary>
    public RectI UnfoldedBounds { get; internal set; }

    /// <summary>The program has been asked to close this window and has not yet answered.</summary>
    public bool Discarding { get; internal set; }

    public DateTimeOffset? FoldedAt { get; internal set; }

    /// <summary>The window was opened out when it was folded; reopening it brings it back opened out (Windows remembers this).</summary>
    public bool WasMaximizedWhenFolded { get; internal set; }

    /// <summary>The desk itself folded this window (as opposed to the person minimising it some other way).</summary>
    public bool FoldedByDesk { get; internal set; }
}

public enum PaperEventKind
{
    Added,
    Removed,
    Folded,
    Reopened,
    OpenedOut,
    Refolded,
    Moved,
    Retitled,
    Focused,
    DiscardStarted,
    DiscardCancelled,
    Refused,
}

public readonly record struct PaperEvent(PaperEventKind Kind, PaperSheet Sheet, CommandResult? Result = null);

/// <summary>
/// What can be done to a sheet of paper, and what it is at any moment. Fold is minimise; opening out and refolding are maximise and restore (each keeps its own
/// size and place); discard is the polite request to close that the window's own close button makes. The shell asks Windows to do these things and then learns
/// that they happened the same way it learns of everything else: from the window's own events. A window that refuses (a program with more rights, one that
/// is not answering) simply does not change, and the person is told.
/// </summary>
public sealed class PaperShell
{
    /// <summary>How long a program is given to answer a request to close before the sheet stops looking discarded (it may be asking about unsaved work).</summary>
    public static readonly TimeSpan DiscardPatience = TimeSpan.FromSeconds(4);

    private readonly IWindowSystem _windows;
    private readonly WindowRegistry _registry;
    private readonly IScheduler _scheduler;
    private readonly Func<DateTimeOffset> _clock;
    private readonly ILog _log;
    private readonly Dictionary<nint, PaperSheet> _sheets = new();
    private readonly Dictionary<nint, IDisposable> _discardTimers = new();

    public PaperShell(IWindowSystem windows, WindowRegistry registry, IScheduler scheduler, Func<DateTimeOffset>? clock = null, ILog? log = null)
    {
        _windows = windows;
        _registry = registry;
        _scheduler = scheduler;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        _log = log ?? NullLog.Instance;
        registry.Added += OnAdded;
        registry.Changed += OnChanged;
        registry.Removed += OnRemoved;
        foreach (var info in registry.Windows) OnAdded(info);
    }

    public event Action<PaperEvent>? Changed;

    public PaperSheet? Get(nint handle) => _sheets.TryGetValue(handle, out var s) ? s : null;

    /// <summary>Every sheet, topmost first.</summary>
    public IReadOnlyList<PaperSheet> Sheets => _registry.Order.Where(_sheets.ContainsKey).Select(h => _sheets[h]).ToList();

    public IReadOnlyList<PaperSheet> OpenSheets => Sheets.Where(s => s.Phase == PaperPhase.Open).ToList();

    /// <summary>The folded sheets, the one folded longest ago first.</summary>
    public IReadOnlyList<PaperSheet> FoldedSheets => _sheets.Values.Where(s => s.Phase == PaperPhase.Folded).OrderBy(s => s.FoldedAt).ThenBy(s => (long)s.Handle).ToList();

    // ------------------------------------------------------------------------------------------------------------------------------- what is known

    private void OnAdded(WindowInfo info)
    {
        var sheet = new PaperSheet(info, _clock());
        _sheets[info.Handle] = sheet;
        Raise(PaperEventKind.Added, sheet);
    }

    private void OnChanged(WindowInfo old, WindowInfo now)
    {
        if (!_sheets.TryGetValue(now.Handle, out var sheet)) return;
        sheet.Info = now;
        // the two sizes are kept apart: a window opened out and then refolded goes back to where it was, and the other way round
        if (!now.IsMinimized && !now.IsMaximized) sheet.NormalBounds = now.Bounds;
        if (!now.IsMinimized && now.IsMaximized) sheet.UnfoldedBounds = now.Bounds;

        if (!old.IsMinimized && now.IsMinimized)
        {
            sheet.Phase = PaperPhase.Folded;
            sheet.FoldedAt = _clock();
            sheet.WasMaximizedWhenFolded = old.IsMaximized || now.IsMaximized;
            Raise(PaperEventKind.Folded, sheet);
        }
        else if (old.IsMinimized && !now.IsMinimized)
        {
            sheet.Phase = PaperPhase.Open;
            sheet.FoldedAt = null;
            sheet.FoldedByDesk = false;
            Raise(PaperEventKind.Reopened, sheet);
        }
        else if (!now.IsMinimized)
        {
            if (!old.IsMaximized && now.IsMaximized) Raise(PaperEventKind.OpenedOut, sheet);
            else if (old.IsMaximized && !now.IsMaximized) Raise(PaperEventKind.Refolded, sheet);
            if (old.Bounds != now.Bounds) Raise(PaperEventKind.Moved, sheet);
        }
        if (!string.Equals(old.Title, now.Title, StringComparison.Ordinal)) Raise(PaperEventKind.Retitled, sheet);
    }

    private void OnRemoved(WindowInfo last)
    {
        if (!_sheets.Remove(last.Handle, out var sheet)) return;
        if (_discardTimers.Remove(last.Handle, out var timer)) timer.Dispose();
        sheet.Discarding = false;
        Raise(PaperEventKind.Removed, sheet);
    }

    /// <summary>The window in front has changed (told by the window system). The sheet that is in front is the one the person is using.</summary>
    public void NoteForeground(nint handle)
    {
        if (_sheets.TryGetValue(handle, out var sheet)) Raise(PaperEventKind.Focused, sheet);
    }

    private void Raise(PaperEventKind kind, PaperSheet sheet, CommandResult? result = null)
    {
        try { Changed?.Invoke(new PaperEvent(kind, sheet, result)); }
        catch (Exception ex) { _log.Error("paper", "handler-failed", ex, ("kind", kind)); }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- doing

    private CommandResult Finish(PaperSheet sheet, CommandResult result, string what)
    {
        if (result.IsOk) return result;
        _log.Info("paper", "command-not-done", ("what", what), ("title", sheet.Title), ("outcome", result.Outcome), ("error", result.ErrorCode));
        if (result.Outcome != CommandOutcome.Gone) Raise(PaperEventKind.Refused, sheet, result);
        return result;
    }

    /// <summary>Folds a sheet up (minimises the window). It is shown as folded when Windows reports that it is.</summary>
    public CommandResult Fold(nint handle)
    {
        if (!_sheets.TryGetValue(handle, out var sheet)) return CommandResult.Gone;
        if (sheet.Phase == PaperPhase.Folded) return CommandResult.Ok;
        // marked before the command goes out: Windows can tell everyone the window is folded before the call returns, and whoever hears must already know it was the desk
        sheet.FoldedByDesk = true;
        var result = _windows.Minimize(handle);
        if (!result.IsOk) sheet.FoldedByDesk = false;
        return Finish(sheet, result, "fold");
    }

    /// <summary>Brings a folded sheet back and puts it in front (restores the window, as it was: opened out if it was).</summary>
    public CommandResult Reopen(nint handle)
    {
        if (!_sheets.TryGetValue(handle, out var sheet)) return CommandResult.Gone;
        var result = sheet.Phase == PaperPhase.Folded ? _windows.Restore(handle) : CommandResult.Ok;
        if (!result.IsOk) return Finish(sheet, result, "reopen");
        return Finish(sheet, _windows.Activate(handle), "activate");
    }

    /// <summary>Opens a sheet out to fill the desk, or refolds one that is opened out to the size it had.</summary>
    public CommandResult ToggleOpenOut(nint handle)
    {
        if (!_sheets.TryGetValue(handle, out var sheet)) return CommandResult.Gone;
        if (sheet.Phase == PaperPhase.Folded) return Reopen(handle);
        var result = sheet.IsMaximized ? _windows.Restore(handle) : _windows.Maximize(handle);
        return Finish(sheet, result, sheet.IsMaximized ? "refold" : "open-out");
    }

    /// <summary>
    /// Discards a sheet: asks the program to close the window. The program may close it, or keep it (it may ask about unsaved work first). If the window is
    /// still there after a few seconds the sheet stops looking discarded. Nothing is killed.
    /// </summary>
    public CommandResult Discard(nint handle)
    {
        if (!_sheets.TryGetValue(handle, out var sheet)) return CommandResult.Gone;
        var result = _windows.RequestClose(handle);
        if (!result.IsOk) return Finish(sheet, result, "discard");

        sheet.Discarding = true;
        if (_discardTimers.Remove(handle, out var old)) old.Dispose();
        _discardTimers[handle] = _scheduler.After(DiscardPatience, () =>
        {
            _discardTimers.Remove(handle);
            if (_sheets.TryGetValue(handle, out var still) && still.Discarding)
            {
                still.Discarding = false;
                Raise(PaperEventKind.DiscardCancelled, still);
            }
        });
        Raise(PaperEventKind.DiscardStarted, sheet);
        return result;
    }

    /// <summary>Brings a sheet to the front and gives it the keyboard.</summary>
    public CommandResult Activate(nint handle)
    {
        if (!_sheets.TryGetValue(handle, out var sheet)) return CommandResult.Gone;
        return Finish(sheet, _windows.Activate(handle), "activate");
    }

    /// <summary>Starts the system's own move or resize of the window (the person is holding the sheet's edge or header).</summary>
    public CommandResult BeginDrag(nint handle, FrameEdge edge, int screenX, int screenY)
    {
        if (!_sheets.TryGetValue(handle, out var sheet)) return CommandResult.Gone;
        return Finish(sheet, _windows.BeginFrameDrag(handle, edge, screenX, screenY), "drag");
    }

    /// <summary>Folds every open sheet (clearing the desk). Returns how many were asked.</summary>
    public int FoldAll()
    {
        var n = 0;
        foreach (var sheet in OpenSheets)
            if (Fold(sheet.Handle).IsOk) n++;
        return n;
    }

    /// <summary>
    /// Brings back the windows the desk folded (not the ones the person minimised some other way). Used when the desk is put away and when a person asks to
    /// get their windows back. Returns how many were asked.
    /// </summary>
    public int ReopenFoldedByDesk()
    {
        var n = 0;
        foreach (var sheet in FoldedSheets.Where(s => s.FoldedByDesk).ToList())
            if (_windows.Restore(sheet.Handle).IsOk) n++;
        return n;
    }
}
