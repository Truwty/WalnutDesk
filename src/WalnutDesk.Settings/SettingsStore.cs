using WalnutDesk.Core.IO;
using WalnutDesk.Core.Scheduling;

namespace WalnutDesk.Settings;

/// <summary>
/// The settings on disk and in memory. <see cref="Current"/> is always valid. Changes are applied at once and written a moment later (so dragging a slider
/// writes once); <see cref="Flush"/> writes now. A file that could not be read is kept aside under another name before the defaults are written over it.
/// </summary>
public sealed class SettingsStore : IDisposable
{
    private readonly string _path;
    private readonly IScheduler _scheduler;
    private readonly ILog _log;
    private readonly TimeSpan _delay;
    private readonly object _gate = new();
    private IDisposable? _pending;
    private DeskSettings _current = DeskSettings.Defaults;
    private bool _dirty;
    private bool _disposed;

    private SettingsStore(string path, IScheduler scheduler, ILog log, TimeSpan delay)
    {
        _path = path;
        _scheduler = scheduler;
        _log = log;
        _delay = delay;
    }

    public static SettingsStore ForFile(string path, IScheduler scheduler, ILog? log = null, TimeSpan? saveDelay = null) =>
        new(path, scheduler, log ?? NullLog.Instance, saveDelay ?? TimeSpan.FromMilliseconds(400));

    public DeskSettings Current => Volatile.Read(ref _current);

    public SettingsReport Report { get; private set; } = SettingsReport.Clean;

    /// <summary>Raised on the thread that made the change with the old and the new settings.</summary>
    public event Action<DeskSettings, DeskSettings>? Changed;

    public SettingsReport Load()
    {
        if (!File.Exists(_path))
        {
            Report = new SettingsReport(false, false, Array.Empty<SettingsProblem>());
            Volatile.Write(ref _current, DeskSettings.Defaults);
            return Report;
        }

        string text;
        try { text = File.ReadAllText(_path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Warn("Settings", "read.failed", ("error", ex.Message));
            Report = new SettingsReport(true, true, new[] { new SettingsProblem("$", "The settings file could not be read: " + ex.Message) });
            Volatile.Write(ref _current, DeskSettings.Defaults);
            return Report;
        }

        var settings = SettingsSerializer.Read(text, out var report);
        Report = report;
        Volatile.Write(ref _current, settings);
        if (report.FileUnreadable) KeepAside();
        else if (report.Problems.Count > 0) _log.Warn("Settings", "read.adjusted", ("problems", report.Problems.Count));
        return report;
    }

    /// <summary>
    /// Writes the settings now if there is no settings file yet, so that the first start leaves a file in the folder for the person to find (and so that a file which is
    /// later damaged has an earlier version to be told apart from). Does nothing when a file is there, readable or not.
    /// </summary>
    public void EnsureFile()
    {
        lock (_gate)
        {
            if (File.Exists(_path)) return;
            _dirty = true;
        }
        Flush();
    }

    private void KeepAside()
    {
        try
        {
            var aside = _path + ".bad-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
            File.Copy(_path, aside, overwrite: true);
            _log.Warn("Settings", "kept.aside", ("file", Path.GetFileName(aside)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Warn("Settings", "keep.aside.failed", ("error", ex.Message));
        }
    }

    /// <summary>Applies a change. The result of <paramref name="edit"/> is brought into range first, so what is stored is always valid.</summary>
    public void Update(Func<DeskSettings, DeskSettings> edit)
    {
        DeskSettings before, after;
        lock (_gate)
        {
            before = _current;
            after = SettingsValidator.Normalize(edit(before)).Settings;
            if (after == before) return;
            Volatile.Write(ref _current, after);
            _dirty = true;
            _pending?.Dispose();
            if (!_disposed) _pending = _scheduler.After(_delay, Flush);
        }
        Changed?.Invoke(before, after);
    }

    /// <summary>Puts every setting back to its default (the first-run setup is not forgotten).</summary>
    public void ResetToDefaults() => Update(s => DeskSettings.Defaults with { Startup = DeskSettings.Defaults.Startup with { FirstRunCompleted = s.Startup.FirstRunCompleted } });

    public void Flush()
    {
        string text;
        lock (_gate)
        {
            _pending?.Dispose();
            _pending = null;
            if (!_dirty) return;
            text = SettingsSerializer.Write(_current);
            _dirty = false;
        }
        try { AtomicFile.WriteAllText(_path, text); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            lock (_gate) _dirty = true;
            _log.Warn("Settings", "write.failed", ("error", ex.Message));
        }
    }

    public void Dispose()
    {
        lock (_gate) { _disposed = true; }
        Flush();
    }
}
