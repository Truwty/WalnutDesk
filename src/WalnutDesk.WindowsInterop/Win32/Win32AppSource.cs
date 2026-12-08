using System.Runtime.InteropServices;
using System.Text;
using WalnutDesk.Core.Apps;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Scheduling;
using WalnutDesk.Core.Windows;
using WalnutDesk.WindowsInterop.Native;

namespace WalnutDesk.WindowsInterop.Win32;

/// <summary>Starting things through the Windows shell, the way a double click does. Never with a verb that asks for more rights ("runas" is not used here).</summary>
internal static class Shell
{
    public static LaunchResult Execute(string target, string? workingDirectory = null)
    {
        var info = new SHELLEXECUTEINFOW
        {
            CbSize = (uint)Marshal.SizeOf<SHELLEXECUTEINFOW>(),
            FMask = Shell32.SeeMaskFlagNoUi | Shell32.SeeMaskUnicode,
            LpFile = target,
            LpDirectory = workingDirectory,
            NShow = Sw.ShowNormal,
        };
        if (Shell32.ShellExecuteExW(ref info)) return new LaunchResult(LaunchOutcome.Started);
        var error = Marshal.GetLastWin32Error();
        return error switch
        {
            2 or 3 => new LaunchResult(LaunchOutcome.NotFound, $"Windows could not find it (error {error})."),
            5 or 1223 => new LaunchResult(LaunchOutcome.Refused, error == 1223 ? "It was cancelled." : "Windows did not allow it."),
            _ => new LaunchResult(LaunchOutcome.Failed, $"Windows could not start it (error {error})."),
        };
    }

    public static bool Open(string address) => Execute(address).IsOk;
}

/// <summary>
/// Where programs come from: the two Start Menu folders (the machine's and the person's own) and the list of packaged (Store) apps that Windows keeps for the
/// Start Menu. That is all that is read: the disk is never searched for programs. A program is only started from something found there, never from a name.
/// </summary>
internal sealed class Win32AppSource : IAppSource
{
    private const string PackagedPrefix = @"shell:AppsFolder\";
    private const int FileLimit = 6000;

    private static readonly HashSet<string> ProgramExtensions = new(StringComparer.OrdinalIgnoreCase)
    { ".exe", ".com", ".bat", ".cmd", ".msc", ".cpl", ".lnk", ".appref-ms", ".url", ".msi" };

    private static readonly HashSet<string> StartableExtensions = new(StringComparer.OrdinalIgnoreCase)
    { ".exe", ".lnk", ".url", ".bat", ".cmd", ".msc", ".cpl", ".appref-ms" };

    private readonly ILog _log;
    private readonly IScheduler _scheduler;

    public Win32AppSource(IScheduler scheduler, ILog log)
    {
        _scheduler = scheduler;
        _log = log;
    }

    private static IEnumerable<string> Roots()
    {
        var common = Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms);
        var user = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
        if (!string.IsNullOrEmpty(user)) yield return user;
        if (!string.IsNullOrEmpty(common) && !string.Equals(common, user, StringComparison.OrdinalIgnoreCase)) yield return common;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- discovery

    public IReadOnlyList<AppEntry> Discover()
    {
        IReadOnlyList<AppEntry>? found = null;
        // the shell's objects are made for a thread of their own kind (a single-threaded apartment); this one is made for the job and ends with it
        var thread = new Thread(() =>
        {
            try { found = DiscoverHere(); }
            catch (Exception ex) { _log.Error("apps", "discovery-failed", ex); }
        })
        { IsBackground = true, Name = "app-discovery" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return found ?? Array.Empty<AppEntry>();
    }

    private IReadOnlyList<AppEntry> DiscoverHere()
    {
        var entries = new List<AppEntry>(256);
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint, ReturnSpecialDirectories = false };
        var link = (IShellLinkW)new ShellLinkCom();
        var file = (IPersistFile)link;
        var seen = 0;
        try
        {
            foreach (var root in Roots())
            {
                if (!Directory.Exists(root)) continue;
                foreach (var path in Directory.EnumerateFiles(root, "*", options))
                {
                    if (++seen > FileLimit) break;
                    var extension = Path.GetExtension(path);
                    AppEntry? entry = extension.ToLowerInvariant() switch
                    {
                        ".lnk" => FromShortcut(link, file, root, path),
                        ".url" => FromInternetShortcut(root, path),
                        _ => null,
                    };
                    if (entry is not null) entries.Add(entry);
                }
            }
        }
        finally
        {
            Marshal.ReleaseComObject(link);
        }

        var shortcutCount = entries.Count;
        try { AddPackaged(entries); }
        catch (Exception ex) { _log.Warn("apps", "packaged-failed", ("error", ex.Message)); }

        var result = Deduplicate(entries);
        _log.Info("apps", "discovered", ("shortcuts", shortcutCount), ("packaged", entries.Count - shortcutCount), ("listed", result.Count));
        return result;
    }

    private static AppEntry? FromShortcut(IShellLinkW link, IPersistFile file, string root, string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        if (IsNoise(name)) return null;
        if (file.Load(path, 0) < 0) return null;
        var target = new StringBuilder(1024);
        string resolved = string.Empty;
        if (link.GetPath(target, target.Capacity, out _, 0) == ComIds.SOk) resolved = target.ToString();

        if (resolved.Length > 0)
        {
            var ext = Path.GetExtension(resolved);
            if (ext.Length > 0 && !ProgramExtensions.Contains(ext)) return null;                  // a document, a help file, a web page
            if (ext.Length == 0 && Directory.Exists(resolved)) return null;                         // a folder
            var targetName = Path.GetFileNameWithoutExtension(resolved);
            if (targetName.StartsWith("unins", StringComparison.OrdinalIgnoreCase) || targetName.StartsWith("uninst", StringComparison.OrdinalIgnoreCase)) return null;
        }
        return new AppEntry(path, name, resolved.Length > 0 ? resolved : path, AppKind.Shortcut, FolderOf(root, path), path);
    }

    internal static AppEntry? FromInternetShortcut(string root, string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        if (IsNoise(name)) return null;
        string? url = null;
        try
        {
            foreach (var line in File.ReadLines(path).Take(40))
                if (line.StartsWith("URL=", StringComparison.OrdinalIgnoreCase)) { url = line[4..].Trim(); break; }
        }
        catch (Exception) { return null; }
        if (string.IsNullOrEmpty(url)) return null;
        // a link to a web page is not a program; a link another program handles (steam://run/...) is a way to start one
        if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return null;
        return new AppEntry(path, name, url, AppKind.Url, FolderOf(root, path), path);
    }

    internal static string FolderOf(string root, string path)
    {
        var dir = Path.GetDirectoryName(path) ?? string.Empty;
        var relative = Path.GetRelativePath(root, dir);
        return relative == "." ? string.Empty : relative;
    }

    internal static bool IsNoise(string name) =>
        name.StartsWith("Uninstall", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Remove ", StringComparison.OrdinalIgnoreCase)
        || name.Contains("Uninstall", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Readme", StringComparison.OrdinalIgnoreCase) || name.Equals("Read Me", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Help", StringComparison.OrdinalIgnoreCase) || name.Equals("License", StringComparison.OrdinalIgnoreCase)
        || name.Equals("Release Notes", StringComparison.OrdinalIgnoreCase) || name.Equals("desktop", StringComparison.OrdinalIgnoreCase);

    /// <summary>The packaged apps Windows lists for the Start Menu (the Store's and the system's own, such as Calculator).</summary>
    private void AddPackaged(List<AppEntry> into)
    {
        if (!ComHelpers.TryCreateShellItem("shell:AppsFolder", out var folder) || folder is null) return;
        var handler = ComIds.BhidEnumItems;
        var iid = ComIds.IidEnumShellItems;
        if (folder.BindToHandler(0, ref handler, ref iid, out var enumObject) != ComIds.SOk || enumObject is not IEnumShellItems items) return;
        while (items.Next(1, out var item, out var fetched) == ComIds.SOk && fetched == 1)
        {
            try
            {
                var parsing = ComHelpers.DisplayName(item, ComIds.SigdnParentRelativeParsing);
                var name = ComHelpers.DisplayName(item, ComIds.SigdnNormalDisplay);
                // a packaged app is named "<package family>!<app>"; a program from a classic shortcut is a path or a folder id and is found in the Start Menu already
                if (string.IsNullOrEmpty(parsing) || string.IsNullOrWhiteSpace(name) || !parsing.Contains('!') || parsing.IndexOfAny(new[] { '\\', '/', ':' }) >= 0) continue;
                if (IsNoise(name)) continue;
                into.Add(new AppEntry(PackagedPrefix + parsing, name, parsing, AppKind.Packaged, string.Empty, PackagedPrefix + parsing));
            }
            finally { Marshal.ReleaseComObject(item); }
        }
    }

    internal static List<AppEntry> Deduplicate(List<AppEntry> entries)
    {
        var byKey = new Dictionary<string, AppEntry>(StringComparer.Ordinal);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in entries.Where(e => e.Kind != AppKind.Packaged).OrderBy(e => e.Id, StringComparer.OrdinalIgnoreCase))
        {
            if (byKey.TryAdd(e.Key, e)) names.Add(e.Name);
        }
        // a packaged app whose name a shortcut already has (Edge, for one) is the same program
        foreach (var e in entries.Where(e => e.Kind == AppKind.Packaged))
            if (names.Add(e.Name)) byKey.TryAdd(e.Key, e);
        return byKey.Values.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    // ------------------------------------------------------------------------------------------------------------------------------- starting

    public LaunchResult Launch(AppEntry app)
    {
        try
        {
            if (app.Kind == AppKind.Packaged)
            {
                // only the form that discovery makes; a name from a settings file or a cache is not enough to start anything
                if (!app.Id.StartsWith(PackagedPrefix, StringComparison.Ordinal) || app.Id.IndexOfAny(new[] { '\r', '\n' }) >= 0) return new LaunchResult(LaunchOutcome.Refused, "Not a packaged app Windows lists.");
                return Shell.Execute(app.Id);
            }
            if (!IsInStartMenu(app.Id)) return new LaunchResult(LaunchOutcome.Refused, "Only programs listed in the Start Menu are started from the bookshelf.");
            if (!File.Exists(app.Id)) return new LaunchResult(LaunchOutcome.NotFound, "The shortcut is not in the Start Menu any more.");
            return Shell.Execute(app.Id, Path.GetDirectoryName(app.Id));
        }
        catch (Exception ex)
        {
            _log.Error("apps", "launch-failed", ex, ("name", app.Name));
            return new LaunchResult(LaunchOutcome.Failed, ex.Message);
        }
    }

    public LaunchResult LaunchPath(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path)) return new LaunchResult(LaunchOutcome.Refused, "A full path is needed.");
            if (!StartableExtensions.Contains(Path.GetExtension(path))) return new LaunchResult(LaunchOutcome.Refused, "Only programs and shortcuts are started from here.");
            if (!File.Exists(path)) return new LaunchResult(LaunchOutcome.NotFound, "The file is not there.");
            return Shell.Execute(path, Path.GetDirectoryName(path));
        }
        catch (Exception ex)
        {
            _log.Error("apps", "launch-path-failed", ex);
            return new LaunchResult(LaunchOutcome.Failed, ex.Message);
        }
    }

    public LaunchResult OpenFolder(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path)) return new LaunchResult(LaunchOutcome.Refused, "A full path is needed.");
            if (File.Exists(path)) return new LaunchResult(LaunchOutcome.Refused, "That is a file, not a folder.");
            if (!Directory.Exists(path)) return new LaunchResult(LaunchOutcome.NotFound, "The folder is not there.");
            return Shell.Execute(path);
        }
        catch (Exception ex)
        {
            _log.Error("apps", "open-folder-failed", ex);
            return new LaunchResult(LaunchOutcome.Failed, ex.Message);
        }
    }

    internal static bool IsInStartMenu(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path)) return false;
        string full;
        try { full = Path.GetFullPath(path); }
        catch (Exception) { return false; }
        foreach (var root in Roots())
        {
            var prefix = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- icons

    public PixelBuffer? LoadIcon(AppEntry app, int size)
    {
        size = Math.Clamp(size, 16, 256);
        try
        {
            var parsing = app.Kind == AppKind.Packaged ? app.Id : app.Id;
            if (app.Kind != AppKind.Packaged && !File.Exists(parsing)) return null;
            var iid = ComIds.IidShellItemImageFactory;
            if (Shell32.SHCreateItemFromParsingName(parsing, 0, ref iid, out var created) < 0 || created is not IShellItemImageFactory factory) return null;
            try
            {
                if (factory.GetImage(new SIZE(size, size), ComIds.SiigbfIconOnly | ComIds.SiigbfBiggerSizeOk, out var bitmap) != ComIds.SOk || bitmap == 0) return null;
                try { return FromBitmap(bitmap, size); }
                finally { Gdi32.DeleteObject(bitmap); }
            }
            finally { Marshal.ReleaseComObject(factory); }
        }
        catch (Exception ex)
        {
            _log.Debug("apps", "icon-failed", ("name", app.Name), ("error", ex.Message));
            return null;
        }
    }

    private static PixelBuffer? FromBitmap(nint bitmap, int size)
    {
        if (Gdi32.GetObjectW(bitmap, Marshal.SizeOf<BITMAP>(), out var info) == 0 || info.BmWidth <= 0 || info.BmHeight <= 0) return null;
        var w = info.BmWidth;
        var h = info.BmHeight;
        var header = new BITMAPINFO { Header = new BITMAPINFOHEADER { BiSize = 40, BiWidth = w, BiHeight = -h, BiPlanes = 1, BiBitCount = 32, BiCompression = 0 } };
        var pixels = new uint[w * h];
        var dc = User32.GetDC(0);
        try
        {
            var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
            try
            {
                if (Gdi32.GetDIBits(dc, bitmap, 0, (uint)h, handle.AddrOfPinnedObject(), ref header, 0) == 0) return null;
            }
            finally { handle.Free(); }
        }
        finally { User32.ReleaseDC(0, dc); }

        // Windows hands back colour that is already multiplied by opacity; a picture with no opacity at all (alpha 0 everywhere) is an opaque one
        var anyAlpha = false;
        var straight = false;
        foreach (var p in pixels)
        {
            var a = (int)(p >> 24);
            if (a != 0) anyAlpha = true;
            if (((p >> 16) & 255) > a || ((p >> 8) & 255) > a || (p & 255) > a) { straight = true; break; }
        }
        var picture = new PixelBuffer(w, h);
        for (var i = 0; i < pixels.Length; i++)
        {
            var p = pixels[i];
            if (!anyAlpha) { picture.Pixels[i] = p | 0xFF000000u; continue; }
            if (!straight) { picture.Pixels[i] = p; continue; }
            var a = (int)(p >> 24);
            picture.Pixels[i] = ((uint)a << 24) | (uint)(((int)((p >> 16) & 255) * a / 255) << 16) | (uint)(((int)((p >> 8) & 255) * a / 255) << 8) | (uint)((int)(p & 255) * a / 255);
        }
        return w == size && h == size ? picture : picture.Resize(size, size);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- watching

    public IDisposable Watch(Action changed)
    {
        var watcher = new StartMenuWatcher(_scheduler, changed, _log);
        foreach (var root in Roots()) watcher.Add(root);
        return watcher;
    }

    private sealed class StartMenuWatcher : IDisposable
    {
        private readonly IScheduler _scheduler;
        private readonly Action _changed;
        private readonly ILog _log;
        private readonly List<FileSystemWatcher> _watchers = new();
        private readonly Timer _debounce;
        private bool _disposed;

        public StartMenuWatcher(IScheduler scheduler, Action changed, ILog log)
        {
            _scheduler = scheduler;
            _changed = changed;
            _log = log;
            _debounce = new Timer(_ => { if (!_disposed) _scheduler.Post(_changed); });
        }

        public void Add(string root)
        {
            if (!Directory.Exists(root)) return;
            try
            {
                var w = new FileSystemWatcher(root)
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName,
                };
                FileSystemEventHandler onChange = (_, _) => Kick();
                w.Created += onChange;
                w.Deleted += onChange;
                w.Renamed += (_, _) => Kick();
                w.EnableRaisingEvents = true;
                _watchers.Add(w);
            }
            catch (Exception ex) { _log.Warn("apps", "watch-failed", ("root", root), ("error", ex.Message)); }
        }

        // an installer writes many shortcuts in a few seconds; the list is read again once, when it has been quiet for a moment
        private void Kick() { if (!_disposed) _debounce.Change(1500, Timeout.Infinite); }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var w in _watchers) { w.EnableRaisingEvents = false; w.Dispose(); }
            _watchers.Clear();
            _debounce.Dispose();
        }
    }
}
