using WalnutDesk.Core.Apps;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Scheduling;
using WalnutDesk.Core.Windows;
using WalnutDesk.Settings;

namespace WalnutDesk.Components.Apps;

/// <summary>
/// The programs in the Start Menu, filed into binders and sorted into the ALL APPS index. Finding them and loading their icons can be slow, so both happen away from
/// the thread that draws and the panels are told when something new has arrived. A list found once stays on show while a new one is being looked for.
/// </summary>
public sealed class AppCatalog : IDisposable
{
    private const int MaxIcons = 800;

    private readonly IAppSource _source;
    private readonly IScheduler _scheduler;
    private readonly Func<BookshelfSettings> _settings;
    private readonly ILog _log;
    private readonly Action<Action> _background;
    private readonly Dictionary<(string Key, int Size), PixelBuffer?> _icons = new();
    private readonly Queue<(string Key, int Size)> _iconOrder = new();
    private readonly HashSet<(string Key, int Size)> _loading = new();
    private IReadOnlyList<AppEntry> _entries = Array.Empty<AppEntry>();
    private AppIndex _index = AppIndex.Empty;
    private IDisposable? _watch;
    private IDisposable? _debounce;
    private bool _iconsDirty;
    private int _refreshing;
    private bool _disposed;

    public AppCatalog(IAppSource source, IScheduler scheduler, Func<BookshelfSettings> settings, ILog? log = null, Action<Action>? background = null)
    {
        _source = source;
        _scheduler = scheduler;
        _settings = settings;
        _log = log ?? NullLog.Instance;
        _background = background ?? (work => System.Threading.Tasks.Task.Run(work));
    }

    public AppIndex Index => _index;
    public bool IsLoading => Volatile.Read(ref _refreshing) > 0;
    /// <summary>The Start Menu has been looked at at least once (even if it could not be read).</summary>
    public bool HasLoaded { get; private set; }
    /// <summary>The last look at the Start Menu failed; the programs shown are from an earlier look, or none.</summary>
    public bool Failed { get; private set; }

    /// <summary>The list of programs changed.</summary>
    public event Action? Changed;
    /// <summary>One or more icons arrived.</summary>
    public event Action? IconsChanged;

    private AppIndex Build(IEnumerable<AppEntry> entries)
    {
        var s = _settings();
        return new AppIndex(entries, new AppCategorizer(s.CategoryOverrides, s.CategoryKeywords));
    }

    /// <summary>Looks for programs again. The old list stays until the new one is ready.</summary>
    public void Refresh()
    {
        if (_disposed) return;
        if (Interlocked.Increment(ref _refreshing) > 1) { Interlocked.Decrement(ref _refreshing); return; }
        _background(() =>
        {
            IReadOnlyList<AppEntry> found;
            try { found = _source.Discover(); }
            catch (Exception ex)
            {
                _log.Warn("Apps", "discover.failed", ("error", ex.Message));
                _scheduler.Post(() =>
                {
                    Interlocked.Decrement(ref _refreshing);
                    if (_disposed) return;
                    Failed = true;
                    HasLoaded = true;
                    Changed?.Invoke();
                });
                return;
            }
            _scheduler.Post(() =>
            {
                Interlocked.Decrement(ref _refreshing);
                if (_disposed) return;
                _entries = found;
                _index = Build(found);
                HasLoaded = true;
                Failed = false;
                _log.Info("Apps", "discovered", ("count", found.Count));
                Changed?.Invoke();
            });
        });
    }

    /// <summary>Files the programs again after the person changed how binders are filled (no new search).</summary>
    public void Refile()
    {
        _index = Build(_entries);
        Changed?.Invoke();
    }

    /// <summary>Starts or stops watching the Start Menu for new and removed programs.</summary>
    public void Watch(bool on)
    {
        if (on && _watch is null)
            _watch = _source.Watch(() => _scheduler.Post(() =>
            {
                _debounce?.Dispose();
                _debounce = _scheduler.After(TimeSpan.FromSeconds(2), Refresh);
            }));
        else if (!on && _watch is not null)
        {
            _watch.Dispose();
            _watch = null;
        }
    }

    /// <summary>The icon for a program at a size, or null while it is being loaded (or when it has none). <see cref="IconsChanged"/> is raised when it arrives.</summary>
    public PixelBuffer? Icon(AppEntry? app, int size)
    {
        if (app is null || size <= 0) return null;
        var key = (app.Key, size);
        if (_icons.TryGetValue(key, out var icon)) return icon;
        if (_disposed || !_loading.Add(key)) return null;
        _background(() =>
        {
            PixelBuffer? loaded = null;
            try { loaded = _source.LoadIcon(app, size); }
            catch (Exception ex) { _log.Debug("Apps", "icon.failed", ("app", app.Name), ("error", ex.Message)); }
            _scheduler.Post(() =>
            {
                _loading.Remove(key);
                if (_disposed) return;
                _icons[key] = loaded;
                _iconOrder.Enqueue(key);
                while (_iconOrder.Count > MaxIcons) _icons.Remove(_iconOrder.Dequeue());
                if (loaded is null || _iconsDirty) return;
                // many icons arrive together: tell the panels once, a moment later
                _iconsDirty = true;
                _scheduler.After(TimeSpan.FromMilliseconds(60), () => { _iconsDirty = false; IconsChanged?.Invoke(); });
            });
        });
        return null;
    }

    public void Dispose()
    {
        _disposed = true;
        _watch?.Dispose();
        _debounce?.Dispose();
    }
}
