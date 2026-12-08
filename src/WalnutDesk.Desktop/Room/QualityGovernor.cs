using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Quality;
using WalnutDesk.Settings;

namespace WalnutDesk.Desktop.Room;

/// <summary>What the computer is like, as far as drawing the room is concerned.</summary>
public readonly record struct MachineProfile(int Processors, long MemoryMb, bool RemoteSession)
{
    /// <summary>Reads this computer. The memory is what the runtime may use, which is the computer's own memory unless a limit has been set.</summary>
    public static MachineProfile Detect(bool remoteSession) =>
        new(Math.Max(1, Environment.ProcessorCount), Math.Max(0, GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / (1024 * 1024)), remoteSession);
}

/// <summary>
/// Decides how much care the desk takes over the room. When the person has chosen a level it is that level, always. When they left it on Auto the desk chooses from the
/// computer (the processors, the memory, the size of the biggest screen, a remote connection) and then <em>watches itself</em>: a picture that takes far too long to
/// draw means the choice was too ambitious, so the desk steps down one level and says so. It never steps below Low by itself (Compatibility is for remote connections,
/// or the person's own choice), and it never steps up again by itself in the same run.
/// </summary>
public sealed class QualityGovernor
{
    /// <summary>A real (not draft, not read from disk) picture that takes longer than this was too much for this computer at that level.</summary>
    public static readonly TimeSpan SlowRender = TimeSpan.FromSeconds(8);

    private readonly Func<PerformanceSettings> _settings;
    private readonly MachineProfile _machine;
    private readonly ILog _log;
    private QualityMode _auto = QualityMode.High;
    private QualityMode? _cap;
    private string _note = string.Empty;

    public QualityGovernor(Func<PerformanceSettings> settings, MachineProfile machine, ILog? log = null)
    {
        _settings = settings;
        _machine = machine;
        _log = log ?? NullLog.Instance;
    }

    /// <summary>The desk stepped down: the profile now in use, and the reason in plain words.</summary>
    public event Action<QualityProfile, string>? SteppedDown;

    /// <summary>The level in use now (what a picture is asked for).</summary>
    public QualityProfile Current { get; private set; } = QualityProfile.For(QualityMode.High);

    /// <summary>A sentence for the diagnostics page: what was chosen and why.</summary>
    public string Description
    {
        get
        {
            var chosen = _settings().Quality;
            if (chosen != QualityMode.Auto) return $"{Name(chosen)} (your choice)";
            return string.IsNullOrEmpty(_note) ? $"Auto: {Name(Current.Mode)}" : $"Auto: {Name(Current.Mode)} ({_note})";
        }
    }

    /// <summary>The words for a level.</summary>
    public static string Name(QualityMode mode) => mode == QualityMode.Auto ? "Auto" : mode.ToString();

    /// <summary>
    /// Works out the level for the screens there are now. Called when the settings or the monitors change. Choosing another level than Auto lifts any step-down
    /// that was made, and so does going back to Auto.
    /// </summary>
    public QualityProfile Resolve(IReadOnlyList<MonitorInfo> monitors)
    {
        var wanted = _settings().Quality;
        if (wanted != QualityMode.Auto)
        {
            _cap = null;
            _note = string.Empty;
            return Current = QualityProfile.For(wanted);
        }

        var pixels = monitors.Count == 0 ? 1920L * 1080 : monitors.Max(m => (long)Math.Max(1, m.Bounds.Width) * Math.Max(1, m.Bounds.Height));
        _auto = QualityProfile.Choose(_machine.Processors, _machine.MemoryMb, pixels, _machine.RemoteSession);
        var mode = _cap is { } cap && Rank(_auto) < Rank(cap) ? cap : _auto;
        if (_cap is null)
            _note = _machine.RemoteSession ? "chosen because the desk is shown through a remote connection"
                : $"chosen for {_machine.Processors} processors and {Math.Max(1, _machine.MemoryMb / 1024)} GB of memory";
        return Current = QualityProfile.For(mode);
    }

    /// <summary>
    /// Tells the governor how long a picture took. Returns the level to ask for instead when the picture was too slow for Auto's choice, otherwise null. Drafts and
    /// pictures read from disk say nothing about how fast the computer draws, and are ignored.
    /// </summary>
    public QualityProfile? Report(RoomFrame frame) => Report(frame.Spec.Quality.Mode, frame.RenderTime, frame.IsDraft, frame.FromCache);

    /// <summary>The same, for a picture that took <paramref name="renderTime"/> at level <paramref name="used"/>.</summary>
    public QualityProfile? Report(QualityMode used, TimeSpan renderTime, bool isDraft = false, bool fromCache = false)
    {
        if (isDraft || fromCache) return null;
        if (_settings().Quality != QualityMode.Auto) return null;
        if (renderTime < SlowRender) return null;

        var lower = Lower(used);
        if (lower is null) return null;          // already as low as Auto goes
        _cap = lower;
        var seconds = Math.Max(1, (int)Math.Round(renderTime.TotalSeconds));
        _note = $"stepped down from {Name(used)}: a picture took {seconds} seconds";
        Current = QualityProfile.For(lower.Value);
        _log.Warn("Quality", "stepped-down", ("from", used.ToString()), ("to", lower.Value.ToString()), ("seconds", seconds));
        SteppedDown?.Invoke(Current, $"Drawing the room took about {seconds} seconds on this computer at {Name(used)} detail, so the desk now draws it at {Name(lower.Value)} detail.");
        return Current;
    }

    /// <summary>Higher means less care.</summary>
    private static int Rank(QualityMode mode) => mode switch
    {
        QualityMode.Ultra => 0,
        QualityMode.High => 1,
        QualityMode.Medium => 2,
        QualityMode.Low => 3,
        QualityMode.Compatibility => 4,
        _ => 1,
    };

    /// <summary>The next level down that Auto may choose, or null when there is none (Low is the last; Compatibility is never chosen for slowness).</summary>
    private static QualityMode? Lower(QualityMode mode) => mode switch
    {
        QualityMode.Ultra => QualityMode.High,
        QualityMode.High => QualityMode.Medium,
        QualityMode.Medium => QualityMode.Low,
        _ => null,
    };
}
