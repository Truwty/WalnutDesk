using WalnutDesk.Core.Apps;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Scheduling;

namespace WalnutDesk.Core.Data;

/// <summary>A program the person pinned in the drawer. It names a program the Start Menu listed; it is only ever started if the Start Menu still lists it.</summary>
public sealed record PinnedApp(string Id, string Name, string Target, AppKind Kind)
{
    public string Key => KeyOf(Name, Target);

    public static string KeyOf(string name, string target) => (name.Trim() + "|" + target.Trim()).ToLowerInvariant();
}

public sealed class DrawerFileData
{
    public int Version { get; set; } = 1;
    public List<PinnedApp> Pinned { get; set; } = new();
}

/// <summary>The programs pinned in the drawer, in the order the person put them. Kept on disk; changes are written a moment later.</summary>
public sealed class DrawerStore : IDisposable
{
    public const int MaxPinned = 60;

    private readonly DataFile<DrawerFileData> _file;
    private readonly IScheduler _scheduler;
    private readonly TimeSpan _delay;
    private IReadOnlyList<PinnedApp> _pinned = Array.Empty<PinnedApp>();
    private IDisposable? _pending;
    private bool _dirty;

    public DrawerStore(string path, IScheduler scheduler, ILog? log = null, TimeSpan? saveDelay = null)
    {
        _file = new DataFile<DrawerFileData>(path, log);
        _scheduler = scheduler;
        _delay = saveDelay ?? TimeSpan.FromMilliseconds(300);
    }

    public IReadOnlyList<PinnedApp> Pinned => _pinned;

    public event Action? Changed;

    public LoadOutcome Load()
    {
        var data = _file.Load(out var outcome);
        _pinned = Sanitise(data?.Pinned);
        return outcome;
    }

    private static List<PinnedApp> Sanitise(IEnumerable<PinnedApp>? pins)
    {
        var list = new List<PinnedApp>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in pins ?? Array.Empty<PinnedApp>())
        {
            if (p is null) continue;
            var name = Clean.Line(p.Name, 120);
            var target = Clean.Line(p.Target, 1024);
            if (name.Length == 0 || target.Length == 0 || !Enum.IsDefined(p.Kind)) continue;
            var clean = new PinnedApp(Clean.Line(p.Id, 1024), name, target, p.Kind);
            if (seen.Add(clean.Key)) list.Add(clean);
            if (list.Count >= MaxPinned) break;
        }
        return list;
    }

    public bool IsPinned(AppEntry app) => _pinned.Any(p => p.Key == PinnedApp.KeyOf(app.Name, app.Target));

    /// <summary>Pins a program at the end of the drawer. False when it is already there or the drawer is full.</summary>
    public bool Pin(AppEntry app)
    {
        if (IsPinned(app) || _pinned.Count >= MaxPinned) return false;
        var pin = new PinnedApp(app.Id, Clean.Line(app.Name, 120), Clean.Line(app.Target, 1024), app.Kind);
        if (pin.Name.Length == 0 || pin.Target.Length == 0) return false;
        Set(_pinned.Append(pin).ToList());
        return true;
    }

    public bool Unpin(PinnedApp pin)
    {
        var list = _pinned.ToList();
        var i = list.FindIndex(p => p.Key == pin.Key);
        if (i < 0) return false;
        list.RemoveAt(i);
        Set(list);
        return true;
    }

    public bool Unpin(AppEntry app) => _pinned.FirstOrDefault(p => p.Key == PinnedApp.KeyOf(app.Name, app.Target)) is { } pin && Unpin(pin);

    /// <summary>Moves a pinned program to another place in the drawer.</summary>
    public bool Move(int from, int to)
    {
        if (from < 0 || from >= _pinned.Count || to < 0 || to >= _pinned.Count || from == to) return false;
        var list = _pinned.ToList();
        var item = list[from];
        list.RemoveAt(from);
        list.Insert(to, item);
        Set(list);
        return true;
    }

    /// <summary>The Start Menu entry a pin stands for, or null when the program is no longer there (it was uninstalled): then it is not started.</summary>
    public static AppEntry? Resolve(PinnedApp pin, AppIndex index) => index.All.FirstOrDefault(a => a.Key == pin.Key);

    private void Set(IReadOnlyList<PinnedApp> pinned)
    {
        _pinned = pinned;
        _dirty = true;
        _pending?.Dispose();
        _pending = _scheduler.After(_delay, Flush);
        Changed?.Invoke();
    }

    public void Flush()
    {
        _pending?.Dispose();
        _pending = null;
        if (!_dirty) return;
        if (_file.TrySave(new DrawerFileData { Pinned = _pinned.ToList() })) _dirty = false;
        else _pending = _scheduler.After(TimeSpan.FromSeconds(10), Flush);       // the disk refused; the pins stay in memory and are tried again
    }

    public void Dispose() => Flush();
}
