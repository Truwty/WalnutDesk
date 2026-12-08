using System.Text.Json;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Windows;

namespace WalnutDesk.Desktop.Recovery;

/// <summary>A window the desk folded (minimised). Enough is kept to tell the same window again later, and never to confuse it with another one that got its number.</summary>
public sealed record JournalEntry(long Handle, uint ProcessId, string ClassName, string Title, bool WasMaximized, DateTimeOffset FoldedAt);

public sealed class JournalState
{
    public int Version { get; init; } = 1;
    public string RunId { get; init; } = string.Empty;
    public DateTimeOffset Started { get; init; }
    public bool DeskVisible { get; init; }
    /// <summary>The program ended the way it means to (it wrote this itself on the way out). A journal without it is from a run that crashed or was ended from outside.</summary>
    public bool CleanExit { get; init; }
    public List<JournalEntry> Folded { get; init; } = new();
}

/// <summary>
/// A small file that says what the desk has done to the person's windows, so that a crash never leaves anything stuck. Windows the desk folded are only
/// minimised, so they are always still in the taskbar; the journal lets the next start (or <c>--restore-windows</c>) bring them back in one step. It is written
/// as a whole each time (a crash leaves the old file or the new one), and a damaged file is set aside and ignored.
/// </summary>
public sealed class RecoveryJournal
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private readonly string _path;
    private readonly ILog _log;
    private readonly Func<DateTimeOffset> _clock;
    private JournalState? _current;
    private string _lastWritten = string.Empty;

    public RecoveryJournal(string path, ILog? log = null, Func<DateTimeOffset>? clock = null)
    {
        _path = path;
        _log = log ?? NullLog.Instance;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    /// <summary>What an earlier run left, as found when this one began (null when there was nothing, or it could not be read).</summary>
    public JournalState? Previous { get; private set; }

    public bool PreviousEndedBadly => Previous is { CleanExit: false };

    public IReadOnlyList<JournalEntry> FoldedNow => _current?.Folded ?? (IReadOnlyList<JournalEntry>)Array.Empty<JournalEntry>();

    /// <summary>Reads what was left by the last run, then starts a journal for this one.</summary>
    public void Begin(bool deskVisible)
    {
        Previous = TryRead(_path, _log);
        _current = new JournalState { RunId = Guid.NewGuid().ToString("N"), Started = _clock(), DeskVisible = deskVisible, CleanExit = false };
        Write();
    }

    /// <summary>Records what is folded now (writes only when something changed).</summary>
    public void Update(bool deskVisible, IEnumerable<JournalEntry> folded)
    {
        if (_current is null) return;
        _current = new JournalState
        {
            RunId = _current.RunId,
            Started = _current.Started,
            DeskVisible = deskVisible,
            CleanExit = false,
            Folded = folded.OrderBy(e => e.FoldedAt).ThenBy(e => e.Handle).ToList(),
        };
        Write();
    }

    /// <summary>Marks the end of this run as intended.</summary>
    public void EndCleanly(IEnumerable<JournalEntry>? stillFolded = null)
    {
        if (_current is null) return;
        _current = new JournalState
        {
            RunId = _current.RunId,
            Started = _current.Started,
            DeskVisible = false,
            CleanExit = true,
            Folded = (stillFolded ?? _current.Folded).ToList(),
        };
        Write(force: true);
    }

    private void Write(bool force = false)
    {
        if (_current is null) return;
        try
        {
            var text = JsonSerializer.Serialize(_current, Json);
            if (!force && text == _lastWritten) return;
            AtomicFile.WriteAllText(_path, text);
            _lastWritten = text;
        }
        catch (Exception ex)
        {
            // a journal that cannot be written must never get in the way: the windows are only minimised, and the taskbar has them
            _log.Warn("recovery", "write-failed", ("error", ex.Message));
        }
    }

    /// <summary>
    /// Rewrites a journal that was read as an ordinary clean ending with nothing folded: its windows have been dealt with, and must not be brought back a second time
    /// (a window the person minimised themselves afterwards is none of the journal's business).
    /// </summary>
    public static void WriteCleared(string path, JournalState from)
    {
        var cleared = new JournalState { RunId = from.RunId, Started = from.Started, DeskVisible = false, CleanExit = true, Folded = new() };
        AtomicFile.WriteAllText(path, JsonSerializer.Serialize(cleared, Json));
    }

    /// <summary>Reads a journal; a file that is damaged is renamed and treated as absent.</summary>
    public static JournalState? TryRead(string path, ILog? log = null)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var state = JsonSerializer.Deserialize<JournalState>(File.ReadAllText(path), Json);
            if (state is null || state.Version != 1) throw new JsonException("Unknown journal.");
            return state;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            log?.Warn("recovery", "journal-unreadable", ("error", ex.Message));
            try { File.Move(path, path + ".bad", overwrite: true); } catch (Exception) { /* leave it */ }
            return null;
        }
    }
}

public sealed record RestoreReport(int Considered, int Restored, int Gone, int Refused, int Skipped)
{
    public override string ToString() => $"{Restored} of {Considered} windows brought back ({Gone} already closed, {Refused} not allowed, {Skipped} left alone).";
}

/// <summary>Brings back windows that were folded. A window is only touched if it is still the same one: the same program and the same kind of window, still minimised.</summary>
public static class NativeRestorer
{
    public static RestoreReport Restore(IWindowSystem windows, IEnumerable<JournalEntry> entries, ILog? log = null)
    {
        int considered = 0, restored = 0, gone = 0, refused = 0, skipped = 0;
        foreach (var entry in entries)
        {
            considered++;
            var handle = (nint)entry.Handle;
            var info = windows.Query(handle);
            if (info is null) { gone++; continue; }
            // the number may now belong to a window of some other program: that one is none of this program's business
            if (info.ProcessId != entry.ProcessId || !string.Equals(info.ClassName, entry.ClassName, StringComparison.Ordinal)) { skipped++; continue; }
            if (!info.IsMinimized) { skipped++; continue; }
            var result = windows.Restore(handle);
            if (result.IsOk) restored++;
            else if (result.Outcome == CommandOutcome.Gone) gone++;
            else refused++;
        }
        var report = new RestoreReport(considered, restored, gone, refused, skipped);
        log?.Info("recovery", "restored", ("considered", considered), ("restored", restored), ("gone", gone), ("refused", refused), ("skipped", skipped));
        return report;
    }

    /// <summary>
    /// For when the desk itself is not there to do it (it ended badly, or it hangs and the person asked for the windows back): reads the journal file, brings back what
    /// it lists, and rewrites it as an ordinary clean ending with nothing folded. Null when there is no journal that can be read.
    /// </summary>
    public static RestoreReport? RestoreFromFile(IWindowSystem windows, string journalPath, ILog? log = null)
    {
        var state = RecoveryJournal.TryRead(journalPath, log);
        if (state is null) return null;
        var report = Restore(windows, state.Folded, log);
        try { RecoveryJournal.WriteCleared(journalPath, state); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // the windows are back all the same; the next start would only find them no longer minimised and leave them alone
            log?.Warn("recovery", "journal-not-cleared", ("error", ex.Message));
        }
        return report;
    }
}
