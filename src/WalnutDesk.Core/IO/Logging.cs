using System.Collections.Concurrent;
using System.Globalization;
using System.Text;

namespace WalnutDesk.Core.IO;

public enum LogLevel { Debug = 0, Info = 1, Warn = 2, Error = 3 }

/// <summary>One line of the log.</summary>
public sealed record LogEntry(DateTimeOffset Time, LogLevel Level, string Area, string Event, string? Message, IReadOnlyList<KeyValuePair<string, object?>> Fields)
{
    public override string ToString() => LogFormat.Format(this);
}

/// <summary>Where the program says what it did. Lines are structured (an area, an event name, then key=value pairs) so a problem report can be read by a person or a script.</summary>
public interface ILog
{
    bool IsEnabled(LogLevel level);
    void Write(LogEntry entry);
}

public static class LogExtensions
{
    public static void Log(this ILog log, LogLevel level, string area, string name, params (string Key, object? Value)[] fields)
    {
        if (!log.IsEnabled(level)) return;
        log.Write(new LogEntry(DateTimeOffset.UtcNow, level, area, name, null, fields.Select(f => new KeyValuePair<string, object?>(f.Key, f.Value)).ToArray()));
    }

    public static void Debug(this ILog log, string area, string name, params (string Key, object? Value)[] fields) => log.Log(LogLevel.Debug, area, name, fields);
    public static void Info(this ILog log, string area, string name, params (string Key, object? Value)[] fields) => log.Log(LogLevel.Info, area, name, fields);
    public static void Warn(this ILog log, string area, string name, params (string Key, object? Value)[] fields) => log.Log(LogLevel.Warn, area, name, fields);
    public static void Error(this ILog log, string area, string name, params (string Key, object? Value)[] fields) => log.Log(LogLevel.Error, area, name, fields);

    /// <summary>Logs a failure with the exception's type and message (never its stack trace into a field, which would be unreadable; the trace goes in the message).</summary>
    public static void Error(this ILog log, string area, string name, Exception ex, params (string Key, object? Value)[] fields)
    {
        if (!log.IsEnabled(LogLevel.Error)) return;
        var all = fields.Select(f => new KeyValuePair<string, object?>(f.Key, f.Value)).Append(new("exception", ex.GetType().Name)).Append(new("error", ex.Message)).ToArray();
        log.Write(new LogEntry(DateTimeOffset.UtcNow, LogLevel.Error, area, name, ex.StackTrace, all));
    }
}

public static class LogFormat
{
    public static string Format(LogEntry e)
    {
        var sb = new StringBuilder(128);
        sb.Append(e.Time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture)).Append(' ');
        sb.Append(e.Level switch { LogLevel.Debug => "DEBUG", LogLevel.Info => "INFO ", LogLevel.Warn => "WARN ", _ => "ERROR" }).Append(' ');
        sb.Append(e.Area).Append(' ').Append(e.Event);
        foreach (var f in e.Fields) sb.Append(' ').Append(f.Key).Append('=').Append(Value(f.Value));
        if (!string.IsNullOrEmpty(e.Message)) sb.Append(" | ").Append(Clean(e.Message.Replace("\r", string.Empty).Replace("\n", " / ")));
        return sb.ToString();
    }

    private static string Value(object? v)
    {
        var text = v switch
        {
            null => "null",
            string s => s,
            bool b => b ? "true" : "false",
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => v.ToString() ?? string.Empty,
        };
        text = Clean(text);
        return text.Length == 0 || text.Any(c => c is ' ' or '"' or '=') ? "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"" : text;
    }

    private static string Clean(string s)
    {
        if (s.All(c => !char.IsControl(c))) return s;
        var sb = new StringBuilder(s.Length);
        foreach (var c in s) sb.Append(char.IsControl(c) ? ' ' : c);
        return sb.ToString();
    }
}

public sealed class NullLog : ILog
{
    public static readonly NullLog Instance = new();
    public bool IsEnabled(LogLevel level) => false;
    public void Write(LogEntry entry) { }
}

/// <summary>A log that keeps the most recent lines in memory (for tests, and for the diagnostics page).</summary>
public sealed class MemoryLog : ILog
{
    private readonly object _gate = new();
    private readonly Queue<LogEntry> _entries = new();
    private readonly int _capacity;
    private readonly LogLevel _minimum;

    public MemoryLog(int capacity = 2000, LogLevel minimum = LogLevel.Debug)
    {
        _capacity = Math.Max(1, capacity);
        _minimum = minimum;
    }

    public bool IsEnabled(LogLevel level) => level >= _minimum;

    public void Write(LogEntry entry)
    {
        if (entry.Level < _minimum) return;
        lock (_gate)
        {
            _entries.Enqueue(entry);
            while (_entries.Count > _capacity) _entries.Dequeue();
        }
    }

    public IReadOnlyList<LogEntry> Snapshot()
    {
        lock (_gate) return _entries.ToArray();
    }

    public bool Has(string area, string name) => Snapshot().Any(e => e.Area == area && e.Event == name);
}

/// <summary>
/// The log file: lines are queued and written by a background thread (so logging never waits on the disk), the file rolls over at a size, and only a few
/// old files are kept. Nothing is sent anywhere.
/// </summary>
public sealed class FileLog : ILog, IDisposable
{
    private readonly string _path;
    private int _minimum;
    private readonly long _maxBytes;
    private readonly int _keep;
    private readonly BlockingCollection<string> _queue = new(boundedCapacity: 5000);
    private readonly Thread _thread;
    private int _dropped;
    private int _pending;

    public FileLog(string path, LogLevel minimum = LogLevel.Info, long maxBytes = 1_000_000, int keep = 3)
    {
        _path = path;
        _minimum = (int)minimum;
        _maxBytes = Math.Max(10_000, maxBytes);
        _keep = Math.Max(0, keep);
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        _thread = new Thread(Pump) { IsBackground = true, Name = "WalnutDesk log" };
        _thread.Start();
    }

    /// <summary>The least important kind of line that is written. The person can change this while the desk runs (Settings, Diagnostics).</summary>
    public LogLevel Minimum
    {
        get => (LogLevel)Volatile.Read(ref _minimum);
        set => Volatile.Write(ref _minimum, (int)value);
    }

    public bool IsEnabled(LogLevel level) => level >= Minimum;

    public void Write(LogEntry entry)
    {
        if (entry.Level < Minimum) return;
        var line = LogFormat.Format(entry);
        Interlocked.Increment(ref _pending);
        try
        {
            if (!_queue.TryAdd(line))
            {
                Interlocked.Decrement(ref _pending);
                Interlocked.Increment(ref _dropped);
            }
        }
        catch (InvalidOperationException)
        {
            // the log has been closed (the program is ending): a line that comes late is not worth failing for
            Interlocked.Decrement(ref _pending);
        }
    }

    /// <summary>Waits until every line written so far is on the disk (or the time is up). For the moment before a program that is failing ends.</summary>
    public bool Flush(TimeSpan timeout)
    {
        var until = DateTime.UtcNow + timeout;
        while (Volatile.Read(ref _pending) > 0)
        {
            if (DateTime.UtcNow >= until || !_thread.IsAlive) return false;
            Thread.Sleep(2);
        }
        return true;
    }

    private void Pump()
    {
        StreamWriter? writer = null;
        try
        {
            foreach (var line in _queue.GetConsumingEnumerable())
            {
                try
                {
                    writer ??= Open();
                    var dropped = Interlocked.Exchange(ref _dropped, 0);
                    if (dropped > 0) writer.WriteLine($"{DateTimeOffset.UtcNow:yyyy-MM-dd'T'HH:mm:ss.fff'Z'} WARN  Log dropped count={dropped}");
                    writer.WriteLine(line);
                    if (_queue.Count == 0) writer.Flush();
                    if (writer.BaseStream.Length > _maxBytes)
                    {
                        writer.Dispose();
                        writer = null;
                        Roll();
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    writer?.Dispose();
                    writer = null;           // the disk is full or the file is held: the log is a convenience, so drop the line and try again at the next one
                }
                finally
                {
                    Interlocked.Decrement(ref _pending);
                }
            }
        }
        finally
        {
            writer?.Dispose();
        }
    }

    private StreamWriter Open() => new(new FileStream(_path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete), new UTF8Encoding(false));

    private void Roll()
    {
        if (_keep == 0) { File.Delete(_path); return; }
        var last = $"{_path}.{_keep}";
        if (File.Exists(last)) File.Delete(last);
        for (var i = _keep - 1; i >= 1; i--)
            if (File.Exists($"{_path}.{i}")) File.Move($"{_path}.{i}", $"{_path}.{i + 1}");
        File.Move(_path, $"{_path}.1");
    }

    /// <summary>Writes out what is queued and stops the background thread.</summary>
    public void Dispose()
    {
        if (_queue.IsAddingCompleted) return;
        _queue.CompleteAdding();
        _thread.Join(TimeSpan.FromSeconds(3));
    }
}
