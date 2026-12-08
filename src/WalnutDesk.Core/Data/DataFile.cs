using System.Text.Json;
using System.Text.Json.Serialization;
using WalnutDesk.Core.IO;

namespace WalnutDesk.Core.Data;

public enum LoadOutcome
{
    /// <summary>There was no file yet: a fresh, empty one is used.</summary>
    Missing,
    Loaded,
    /// <summary>The file was damaged; it was kept aside and the copy made at the previous save was used instead.</summary>
    RecoveredFromBackup,
    /// <summary>The file was damaged and so was the backup (or there was none); it was kept aside and an empty one is used.</summary>
    StartedFresh,
}

/// <summary>
/// One piece of the person's own data on disk, as JSON. A save writes a temporary file and swaps it in (and keeps the previous version as a backup), so a crash
/// or a power cut never leaves half a file. A file that cannot be read is never deleted or overwritten blindly: it is kept aside under another name first, and the
/// person's last good copy is used if there is one.
/// </summary>
public sealed class DataFile<T> where T : class
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        MaxDepth = 16,
        Converters = { new JsonStringEnumConverter() },
    };

    private const int KeepAside = 5;
    private readonly string _path;
    private readonly ILog _log;
    private readonly string _name;

    public DataFile(string path, ILog? log = null)
    {
        _path = path;
        _log = log ?? NullLog.Instance;
        _name = Path.GetFileName(path);
    }

    public string FilePath => _path;

    /// <summary>Reads the file. <paramref name="validate"/> may reject what was read (return null) so a file that is valid JSON of the wrong shape is treated as damaged too.</summary>
    public T? Load(out LoadOutcome outcome, Func<T, T?>? validate = null)
    {
        if (!File.Exists(_path))
        {
            // a file lost between saves may still have its backup
            var onlyBackup = ReadOrNull(AtomicFile.BackupPath(_path), validate);
            if (onlyBackup is not null) { outcome = LoadOutcome.RecoveredFromBackup; _log.Warn("Data", "restored.from.backup", ("file", _name)); return onlyBackup; }
            outcome = LoadOutcome.Missing;
            return null;
        }

        var value = ReadOrNull(_path, validate);
        if (value is not null) { outcome = LoadOutcome.Loaded; return value; }

        SetAside(_path);
        var backup = ReadOrNull(AtomicFile.BackupPath(_path), validate);
        if (backup is not null)
        {
            outcome = LoadOutcome.RecoveredFromBackup;
            _log.Warn("Data", "recovered.from.backup", ("file", _name));
            return backup;
        }
        outcome = LoadOutcome.StartedFresh;
        _log.Warn("Data", "started.fresh", ("file", _name));
        return null;
    }

    private T? ReadOrNull(string path, Func<T, T?>? validate)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var info = new FileInfo(path);
            if (info.Length > 64L * 1024 * 1024) return null;           // far larger than anything this program writes
            var value = JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options);
            if (value is null) return null;
            return validate is null ? value : validate(value);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException or ArgumentException)
        {
            _log.Warn("Data", "read.failed", ("file", System.IO.Path.GetFileName(path)), ("error", ex.Message));
            return null;
        }
    }

    private void SetAside(string path)
    {
        try
        {
            var dir = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))!;
            var aside = path + ".bad-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff");
            File.Move(path, aside, overwrite: true);
            _log.Warn("Data", "kept.aside", ("file", System.IO.Path.GetFileName(aside)));
            var old = Directory.GetFiles(dir, System.IO.Path.GetFileName(path) + ".bad-*").OrderByDescending(f => f, StringComparer.Ordinal).Skip(KeepAside);
            foreach (var f in old)
            {
                try { File.Delete(f); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Warn("Data", "keep.aside.failed", ("file", _name), ("error", ex.Message));
        }
    }

    /// <summary>Writes the file. Returns false (and says so in the log) when the disk refused; the caller keeps its data and tries again later.</summary>
    public bool TrySave(T value)
    {
        try
        {
            AtomicFile.WriteAllText(_path, JsonSerializer.Serialize(value, Options), keepBackup: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _log.Warn("Data", "write.failed", ("file", _name), ("error", ex.Message));
            return false;
        }
    }
}

/// <summary>Cleaning text that came from a file or from the person before it is kept or shown.</summary>
public static class Clean
{
    /// <summary>Control characters removed, white space at the ends trimmed, and cut to a length without splitting a character.</summary>
    public static string Line(string? text, int maxLength)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var sb = new System.Text.StringBuilder(Math.Min(text.Length, maxLength));
        foreach (var c in text)
        {
            if (sb.Length >= maxLength) break;
            sb.Append(char.IsControl(c) || c == (char)0x2028 || c == (char)0x2029 ? ' ' : c);
        }
        var s = sb.ToString().Trim();
        if (s.Length > 0 && char.IsHighSurrogate(s[^1])) s = s[..^1];
        return s;
    }

    /// <summary>Like <see cref="Line"/> but keeps new-lines and tabs (for notes).</summary>
    public static string Block(string? text, int maxLength)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var sb = new System.Text.StringBuilder(Math.Min(text.Length, maxLength));
        for (var i = 0; i < text.Length && sb.Length < maxLength; i++)
        {
            var c = text[i];
            if (c == '\r') { if (i + 1 < text.Length && text[i + 1] == '\n') continue; c = '\n'; }
            if (c == '\n' || c == '\t') { sb.Append(c); continue; }
            if (char.IsControl(c) || c == (char)0x2028 || c == (char)0x2029) continue;
            sb.Append(c);
        }
        var s = sb.ToString();
        if (s.Length > 0 && char.IsHighSurrogate(s[^1])) s = s[..^1];
        return s;
    }

    public static string NewId() => Guid.NewGuid().ToString("N")[..16];
}
