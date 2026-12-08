namespace WalnutDesk.Core.IO;

/// <summary>
/// Where the program keeps things. Settings and the person's own data (notes, calendar, drawer, post) live together in one folder, caches and the recovery
/// journal in another, so deleting the cache never costs the person anything. A file called <c>portable.flag</c> next to the program makes it keep everything
/// beside itself instead (for a copy on a USB stick).
/// </summary>
public sealed class AppPaths
{
    private AppPaths(string dataRoot, string cacheRoot, string logRoot, bool portable)
    {
        DataRoot = dataRoot;
        CacheRoot = cacheRoot;
        LogRoot = logRoot;
        IsPortable = portable;
    }

    public string DataRoot { get; }
    public string CacheRoot { get; }
    public string LogRoot { get; }
    public bool IsPortable { get; }

    public string SettingsFile => Path.Combine(DataRoot, "settings.json");
    public string DrawerFile => Path.Combine(DataRoot, "drawer.json");
    public string MemoFile => Path.Combine(DataRoot, "memo.json");
    public string CalendarFile => Path.Combine(DataRoot, "calendar.json");
    public string PostFile => Path.Combine(DataRoot, "post.json");
    public string LogFile => Path.Combine(LogRoot, Branding.ExeName + ".log");
    public string RecoveryJournalFile => Path.Combine(CacheRoot, "session.journal.json");
    public string RoomCacheFolder => Path.Combine(CacheRoot, "room");
    public string AppIndexCacheFile => Path.Combine(CacheRoot, "apps.json");

    public static AppPaths ForRoot(string root) => new(Path.Combine(root, "data"), Path.Combine(root, "cache"), Path.Combine(root, "logs"), portable: true);

    public static AppPaths ForCurrentUser()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrEmpty(local)) local = Path.Combine(Path.GetTempPath(), "walnut-desk-user");
        var root = Path.Combine(local, Branding.DataFolderName);
        return new AppPaths(Path.Combine(root, "data"), Path.Combine(root, "cache"), Path.Combine(root, "logs"), portable: false);
    }

    public static AppPaths Detect(string programFolder)
    {
        if (!string.IsNullOrEmpty(programFolder) && File.Exists(Path.Combine(programFolder, "portable.flag"))) return ForRoot(Path.Combine(programFolder, "WalnutDeskData"));
        return ForCurrentUser();
    }

    public void EnsureCreated()
    {
        Directory.CreateDirectory(DataRoot);
        Directory.CreateDirectory(CacheRoot);
        Directory.CreateDirectory(LogRoot);
    }
}
