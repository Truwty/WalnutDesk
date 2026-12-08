using System.Runtime.InteropServices;
using System.Text;
using WalnutDesk.Core;
using WalnutDesk.Core.IO;

namespace WalnutDesk.Desktop.Recovery;

/// <summary>
/// What is written when the desk stops because of a failure nobody planned for: a small text file in the log folder, so that there is something to read and to attach to
/// a report. It is written on this computer only and is never sent anywhere. Only the newest few are kept.
/// </summary>
public static class CrashReport
{
    public const int Keep = 5;
    public const string Prefix = "crash-";

    public static string Compose(Exception exception, DateTimeOffset when)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"{Branding.ProductName} {Branding.Version} stopped because of an unexpected failure.");
        sb.AppendLine($"Time:     {when:yyyy-MM-dd HH:mm:ss zzz}");
        sb.AppendLine($"System:   {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})");
        sb.AppendLine($"Runtime:  {RuntimeInformation.FrameworkDescription}");
        sb.AppendLine();
        sb.AppendLine("This file is kept on this computer only and is not sent anywhere. An error message can contain file names, so read it before you share it.");
        sb.AppendLine("Windows the desk had folded were brought back when it stopped; the log next to this file says what the desk was doing.");
        sb.AppendLine();
        sb.AppendLine(exception.ToString());
        return sb.ToString();
    }

    /// <summary>Writes a report into a folder and returns its path. Never throws for a full or locked disk: it returns null instead.</summary>
    public static string? TryWrite(string folder, Exception exception, DateTimeOffset when)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var stem = $"{Prefix}{when:yyyyMMdd-HHmmss}";
            var path = Path.Combine(folder, stem + ".txt");
            for (var n = 2; File.Exists(path) && n < 100; n++) path = Path.Combine(folder, $"{stem}-{n}.txt");
            AtomicFile.WriteAllText(path, Compose(exception, when));
            Prune(folder);
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Deletes all but the newest reports. Returns how many were deleted.</summary>
    public static int Prune(string folder, int keep = Keep)
    {
        var removed = 0;
        try
        {
            if (!Directory.Exists(folder)) return 0;
            // the names start with the time, so the newest sort last
            var all = Directory.EnumerateFiles(folder, Prefix + "*.txt").OrderBy(f => Path.GetFileName(f), StringComparer.Ordinal).ToList();
            foreach (var old in all.Take(Math.Max(0, all.Count - Math.Max(0, keep))))
            {
                try { File.Delete(old); removed++; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* held open: leave it */ }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* the folder cannot be read: nothing to prune */ }
        return removed;
    }
}
