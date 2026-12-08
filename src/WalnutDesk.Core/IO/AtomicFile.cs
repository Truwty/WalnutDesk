using System.Text;

namespace WalnutDesk.Core.IO;

/// <summary>
/// Writing a file so that a crash or a power cut leaves either the old file or the new one, never half of each: the text goes to a temporary file in the
/// same folder, which then replaces the real one.
/// </summary>
public static class AtomicFile
{
    private static readonly UTF8Encoding Utf8NoBom = new(false);

    public static void WriteAllText(string path, string text, bool keepBackup = false) => WriteAllBytes(path, Utf8NoBom.GetBytes(text), keepBackup);

    /// <summary>The name of the copy of the previous contents that is kept beside a file written with <c>keepBackup</c>.</summary>
    public static string BackupPath(string path) => path + ".bak";

    public static void WriteAllBytes(string path, byte[] bytes, bool keepBackup = false)
    {
        var full = Path.GetFullPath(path);
        var dir = Path.GetDirectoryName(full)!;
        Directory.CreateDirectory(dir);
        var temp = Path.Combine(dir, $".{Path.GetFileName(full)}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                fs.Write(bytes, 0, bytes.Length);
                fs.Flush(true);
            }
            if (File.Exists(full)) File.Replace(temp, full, keepBackup ? BackupPath(full) : null, ignoreMetadataErrors: true);
            else File.Move(temp, full);
        }
        catch
        {
            try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            throw;
        }
    }

    /// <summary>Removes temporary files an interrupted write left behind in a folder.</summary>
    public static int SweepLeftovers(string folder)
    {
        var removed = 0;
        if (!Directory.Exists(folder)) return 0;
        foreach (var f in Directory.EnumerateFiles(folder, ".*.tmp"))
        {
            try { File.Delete(f); removed++; } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        return removed;
    }
}
