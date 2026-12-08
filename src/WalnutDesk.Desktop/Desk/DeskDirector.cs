using System.Globalization;
using WalnutDesk.Components.Apps;
using WalnutDesk.Components.Audio;
using WalnutDesk.Components.Furniture;
using WalnutDesk.Components.Panels;
using WalnutDesk.Core;
using WalnutDesk.Core.Animation;
using WalnutDesk.Core.Data;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Quality;
using WalnutDesk.Core.Scheduling;
using WalnutDesk.Core.Windows;
using WalnutDesk.Desktop.Paper;
using WalnutDesk.Desktop.Recovery;
using WalnutDesk.Desktop.Room;
using WalnutDesk.Desktop.Startup;
using WalnutDesk.Desktop.Tracking;
using WalnutDesk.Rendering.Text;
using WalnutDesk.Settings;

namespace WalnutDesk.Desktop.Desk;

/// <summary>What the director is given besides the platform: where things are kept, how the command line asked it to start, and a few things a test replaces.</summary>
public sealed class DeskDirectorOptions
{
    public required AppPaths Paths { get; init; }
    public required FontLibrary Fonts { get; init; }
    public ILog Log { get; init; } = NullLog.Instance;

    /// <summary>Called with the level of detail the person chose for the log file, at start and whenever it changes.</summary>
    public Action<LogLevel>? SetLogLevel { get; init; }

    public StartPlan Plan { get; init; } = new(StartMode.Run, DeskCommand.None, false, null, null);

    /// <summary>The command Windows runs at sign-in when the person chose "Start with Windows" (the quoted path of this program and <c>--startup</c>).</summary>
    public string StartupCommand { get; init; } = string.Empty;

    /// <summary>The local time. A test sets it.</summary>
    public Func<DateTime> Now { get; init; } = () => DateTime.Now;

    public CultureInfo Culture { get; init; } = CultureInfo.CurrentCulture;

    /// <summary>Runs slow work (finding programs, drawing the room) off the interface thread. The default is a thread of its own; a test runs it where it can see it.</summary>
    public Action<Action>? Background { get; init; }

    /// <summary>What the computer is like. Read from the machine unless a test says.</summary>
    public MachineProfile? Machine { get; init; }

    /// <summary>The folder an exported calendar is saved in. The person's Documents folder unless a test says.</summary>
    public string? ExportFolder { get; init; }

    /// <summary>How long a change to a picture already on the screen waits before the room is drawn again.</summary>
    public TimeSpan? RoomSettle { get; init; }

    /// <summary>Makes a panel. The real ones unless a test says.</summary>
    public Func<PanelId, PanelServices, IDeskPanel>? PanelFactory { get; init; }

    /// <summary>Whether the wood of the drawer and the shelf is drawn in advance while the desk is idle.</summary>
    public bool WarmUp { get; init; } = true;

    /// <summary>
    /// Makes the studio that draws the panels' furniture in 3D (the console, the bookcase, the post box, the drawer), a picture at a time on another thread. Left null the
    /// panels keep their flat drawings, which is what a test wants unless it is about the furniture.
    /// </summary>
    public Func<IScheduler, ILog, FurnitureStudio>? Furniture { get; init; }
}

/// <summary>
/// The one place where the pieces of the desk are put together and told how to behave with one another: the person's own data, the windows and their paper, the room
/// on every monitor, the panels, the key chords, the icon in the notification area, the way back to the ordinary desktop. Nothing here draws or reaches Windows
/// directly: it only wires the parts, so the whole can be run against a fake platform in tests.
///
/// It is built, started once, and disposed once. Everything it does happens on the interface thread; <see cref="Post"/> is the one way in from another thread.
/// </summary>
public sealed partial class DeskDirector : IDisposable
{
    private readonly IDeskPlatform _platform;
    private readonly DeskDirectorOptions _o;
    private readonly ILog _log;
    private readonly IScheduler _scheduler;
    private readonly AppPaths _paths;
    private readonly Func<DateTime> _now;
    private readonly Func<DateTimeOffset> _clock;

    // the person's own things
    private readonly SettingsStore _settings;
    private readonly DrawerStore _drawer;
    private readonly CalendarStore _calendar;
    private readonly MemoStore _memo;
    private readonly PostBox _post;
    private readonly ReminderService _reminders;
    private readonly List<(string What, LoadOutcome Outcome)> _loads = new();

    // how things look and move
    private readonly Animator _animator;
    private readonly AnimationDriver _driver;
    private readonly ThemeSource _themes;
    private readonly DeskSounds _sounds;
    private readonly AppCatalog _apps;
    private readonly RoomService _room;
    private readonly QualityGovernor _quality;
    private readonly FurnitureStudio? _furniture;
    private readonly ConsoleTicker _ticker;
    private PaperStyle _style;

    // windows and their paper
    private readonly WindowRegistry _registry;
    private readonly PaperShell _shell;
    private readonly PaperFrames _frames;
    private readonly FoldedWindowsAdapter _folded;
    private readonly RecoveryJournal _journal;

    // the desk and what opens from it
    private readonly DeskSurfaceServices _surfaceServices;
    private readonly Dictionary<string, DeskSurface> _surfaces = new(StringComparer.Ordinal);
    private readonly PanelHost _panels;
    private readonly ShortcutBindings _shortcuts;
    private readonly LetterSlips _slips;

    private DeskPresence _presence = DeskPresence.Away;
    private VolumeState _volume;
    private bool _started;
    private bool _exitPrepared;
    private bool _quitting;
    private bool _disposed;
    private bool _sessionLocked;

    public DeskDirector(IDeskPlatform platform, DeskDirectorOptions options)
    {
        _platform = platform;
        _o = options;
        _log = options.Log;
        _scheduler = platform.Scheduler;
        _paths = options.Paths;
        _now = options.Now;
        _clock = () => new DateTimeOffset(_now());

        // the settings come first: everything else reads them
        _settings = SettingsStore.ForFile(_paths.SettingsFile, _scheduler, _log);
        SettingsReport = _settings.Load();
        _settings.EnsureFile();
        options.SetLogLevel?.Invoke(_settings.Current.Performance.LogLevel);

        // the person's own things
        _drawer = new DrawerStore(_paths.DrawerFile, _scheduler, _log);
        _loads.Add(("pinned programs", _drawer.Load()));
        _calendar = new CalendarStore(_paths.CalendarFile, _scheduler, _log);
        _loads.Add(("calendar", _calendar.Load()));
        _memo = new MemoStore(_paths.MemoFile, _scheduler, _log, _clock);
        _loads.Add(("memo pad", _memo.Load()));
        _post = new PostBox(_paths.PostFile, _scheduler, _log, _clock);
        _loads.Add(("post box", _post.Load()));
        ApplyDataSettings(_settings.Current);
        _reminders = new ReminderService(_calendar, _post, _scheduler, _now, _log);

        // how things move and look
        _animator = new Animator();
        _driver = new AnimationDriver(_scheduler, _animator);
        _themes = new ThemeSource(options.Fonts);
        _sounds = new DeskSounds(platform.Sound, () => _settings.Current.Audio, () => (long)_scheduler.NowMs, _log);
        _apps = new AppCatalog(platform.Apps, _scheduler, () => _settings.Current.Bookshelf, _log, options.Background);
        _room = new RoomService(_scheduler, options.Fonts, _paths.RoomCacheFolder, _log, options.Background, options.RoomSettle)
        {
            CacheEnabled = _settings.Current.Performance.CacheRoom,
        };
        _quality = new QualityGovernor(() => _settings.Current.Performance, options.Machine ?? MachineProfile.Detect(platform.IsRemoteSession), _log);
        _volume = SafeVolume();
        _ticker = new ConsoleTicker(_scheduler, _now, () => _settings.Current.Time, () => options.Culture, () => _volume, () => _animator.ReducedMotion, PublishConsole);
        _style = MakeStyle(_settings.Current);
        ApplyMotion();
        ApplyTheme();

        // windows and their paper (nothing is drawn until the desk is shown)
        _registry = new WindowRegistry(platform.Windows, platform.ProcessId, IsExcludedProgram, _log);
        _shell = new PaperShell(platform.Windows, _registry, _scheduler, _clock, _log);
        _folded = new FoldedWindowsAdapter(_shell);
        _journal = new RecoveryJournal(_paths.RecoveryJournalFile, _log, _clock);
        _frames = new PaperFrames(new PaperFrameServices
        {
            Overlays = platform.Overlays,
            Windows = platform.Windows,
            Registry = _registry,
            Shell = _shell,
            Scheduler = _scheduler,
            Animator = _animator,
            Settings = () => _settings.Current,
            Style = () => _style,
            Fonts = () => options.Fonts,
            Enabled = () => _presence != DeskPresence.Away && !_disposed,
            Monitors = () => platform.Windows.Monitors,
            Log = _log,
        });

        // the desk and what opens from it
        _surfaceServices = new DeskSurfaceServices
        {
            Overlays = platform.Overlays,
            Scheduler = _scheduler,
            Animator = _animator,
            Settings = () => _settings.Current,
            Style = () => _style,
            Fonts = options.Fonts,
            Log = _log,
            MaxFramesPerSecond = () => _quality.Current.MaxFramesPerSecond,
        };
        _furniture = options.Furniture?.Invoke(_scheduler, _log);
        // compatibility mode (slow machines, remote sessions) keeps the flat drawings
        if (_furniture is not null) _furniture.Allowed = () => _quality.Current.Mode != QualityMode.Compatibility;
        var panelServices = new PanelServices
        {
            Furniture = _furniture,
            Themes = _themes,
            Clipboard = platform.Clipboard,
            Scheduler = _scheduler,
            Animator = _animator,
            Settings = _settings,
            Apps = _apps,
            Drawer = _drawer,
            Calendar = _calendar,
            Memo = _memo,
            Post = _post,
            Folded = _folded,
            System = platform.System,
            Actions = new DeskActions(this),
            Log = _log,
            Now = _now,
            Culture = options.Culture,
        };
        _panels = new PanelHost(new PanelHostServices
        {
            Overlays = platform.Overlays,
            Panels = panelServices,
            Log = _log,
            MaxFramesPerSecond = () => _quality.Current.MaxFramesPerSecond,
            Factory = options.PanelFactory ?? PanelFactory.Create,
        });
        _shortcuts = new ShortcutBindings(platform.Hotkeys, _log);
        _slips = new LetterSlips(new LetterSlipServices
        {
            Overlays = platform.Overlays,
            Scheduler = _scheduler,
            Animator = _animator,
            Style = () => _style,
            Fonts = options.Fonts,
            TextScale = () => (float)_settings.Current.Accessibility.TextScale,
            Monitors = () => platform.Windows.Monitors,
            Where = MonitorForCommand,
            Log = _log,
        });
        _slips.Clicked += OnSlipClicked;

        Connect();
    }

    // ------------------------------------------------------------------------------------------------------------------------------- what can be looked at

    public DeskPresence Presence => _presence;
    public SettingsStore Settings => _settings;
    public SettingsReport SettingsReport { get; }
    public PostBox PostBox => _post;
    public MemoStore Memo => _memo;
    public CalendarStore Calendar => _calendar;
    public DrawerStore Drawer => _drawer;
    public AppCatalog Apps => _apps;
    public PaperShell Shell => _shell;
    public WindowRegistry Registry => _registry;
    public PaperFrames Frames => _frames;
    public RecoveryJournal Journal => _journal;
    public PanelHost Panels => _panels;
    public RoomService Room => _room;
    public QualityGovernor Quality => _quality;
    public Animator Animator => _animator;
    public ThemeSource Themes => _themes;
    public IReadOnlyList<ShortcutStatus> Shortcuts => _shortcuts.Status;
    public IReadOnlyCollection<DeskSurface> Surfaces => _surfaces.Values;
    public LetterSlips Slips => _slips;
    public bool IsQuitting => _quitting;

    // ------------------------------------------------------------------------------------------------------------------------------- starting

    /// <summary>
    /// Brings the desk up. First it puts right whatever a run that ended badly left (windows still folded), then it looks at the windows and screens there are, puts the
    /// key chords and the icon in place, and shows the desk the way the person asked for (put away, behind the windows, or in front). Called once.
    /// </summary>
    public void Start()
    {
        if (_started || _disposed) return;
        _started = true;
        var plan = _o.Plan;
        var settings = _settings.Current;
        _log.Info("Desk", "starting", ("version", Branding.Version), ("portable", _paths.IsPortable), ("atSignIn", plan.AtSignIn), ("hidden", plan.StartHidden || settings.Startup.StartHidden));

        // 1. what the last run left behind
        _journal.Begin(deskVisible: false);
        RecoverFromLastRun();

        // 2. the windows and the screens there are
        var monitors = _platform.Windows.Monitors;
        _quality.Resolve(monitors);
        EnsureSurfaces(monitors);
        _registry.Refresh();
        SyncStartupChoice();

        // 3. the data the panels show, found in the background
        _apps.Refresh();
        _apps.Watch(settings.Bookshelf.WatchStartMenu);
        _reminders.Start();

        // 4. the ways in: the key chords and the icon
        ApplyShortcuts();
        ApplyTrayIcon();

        // 5. the desk itself
        var wanted = plan.StartHidden || settings.Startup.StartHidden ? DeskPresence.Away : plan.AtSignIn ? DeskPresence.Behind : DeskPresence.Forward;
        SetPresence(wanted);
        RequestRooms();

        // 6. what the person asked for on the command line, and the welcome page the first time
        TellAboutStart();
        if (plan.Command != DeskCommand.None) Execute(plan.Command);
        if (!_settings.Current.Startup.FirstRunCompleted) _scheduler.After(TimeSpan.FromMilliseconds(500), OpenFirstRun);
        if (_o.WarmUp) _scheduler.After(TimeSpan.FromSeconds(3), WarmUpWood);
    }

    private void OpenFirstRun()
    {
        if (_disposed || _quitting || _settings.Current.Startup.FirstRunCompleted || _panels.IsOpen) return;
        OpenPanel(PanelId.FirstRun, PrimaryMonitor());
    }

    /// <summary>
    /// Makes the wood of the drawer, the shelf, the post box and the Control Panel (and starts their 3D furniture drawing) in advance, one at a time, a few seconds after start
    /// and only on a computer that can afford it, so that the first opening is quick. It waits while a panel is open or something is moving; the person is never kept waiting for it.
    /// </summary>
    private void WarmUpWood()
    {
        if (_disposed || _quitting) return;
        if (_quality.Current.Mode is QualityMode.Low or QualityMode.Compatibility) return;
        var queue = new Queue<PanelId>(new[] { PanelId.Drawer, PanelId.Bookshelf, PanelId.Post, PanelId.Control });

        void Next()
        {
            if (_disposed || _quitting || queue.Count == 0) return;
            if (_panels.IsOpen || _animator.IsAnimating)
            {
                _scheduler.After(TimeSpan.FromSeconds(2), Next);
                return;
            }
            if (PrimaryMonitor() is { } monitor) _panels.WarmUp(queue.Dequeue(), monitor);
            else queue.Clear();
            _scheduler.After(TimeSpan.FromMilliseconds(400), Next);
        }

        Next();
    }

    // ------------------------------------------------------------------------------------------------------------------------------- commands

    /// <summary>Carries out a command of the desk. Safe to call from any thread: the work is done on the interface thread.</summary>
    public void Post(DeskCommand command)
    {
        if (_disposed || command == DeskCommand.None) return;
        _scheduler.Post(() => Execute(command));
    }

    /// <summary>Carries out a command of the desk (on the interface thread). A command that fails is logged and the desk carries on.</summary>
    public void Execute(DeskCommand command)
    {
        if (_disposed || _quitting && command != DeskCommand.Quit || command == DeskCommand.None) return;
        try
        {
            switch (command)
            {
                case DeskCommand.ShowDesk: SetPresence(DeskPresence.Forward); break;
                case DeskCommand.HideDesk: SetPresence(DeskPresence.Away); break;
                case DeskCommand.ToggleDesk: SetPresence(_presence == DeskPresence.Forward ? DeskPresence.Behind : DeskPresence.Forward); break;
                case DeskCommand.ToggleDrawer: TogglePanel(PanelId.Drawer); break;
                case DeskCommand.ToggleBookshelf: TogglePanel(PanelId.Bookshelf); break;
                case DeskCommand.TogglePostBox: TogglePanel(PanelId.Post); break;
                case DeskCommand.ToggleControlPanel: TogglePanel(PanelId.Control); break;
                case DeskCommand.ToggleMemo: TogglePanel(PanelId.Memo); break;
                case DeskCommand.ToggleCalendar: TogglePanel(PanelId.Calendar); break;
                case DeskCommand.OpenSettings: TogglePanel(PanelId.Settings); break;
                case DeskCommand.RestoreWindows: UnfoldAll(); break;
                case DeskCommand.Quit: Quit(); break;
            }
        }
        catch (Exception ex)
        {
            _log.Error("Desk", "command.failed", ex, ("command", command.ToString()));
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- leaving

    /// <summary>
    /// Ends the desk the way the person asked: windows the desk folded are unfolded first (unless they chose to leave them), the journal is marked as a clean ending, and the
    /// message loop is told to stop. The ordinary desktop is exactly as it was before the desk started.
    /// </summary>
    public void Quit()
    {
        if (_quitting) return;
        _quitting = true;
        _log.Info("Desk", "quitting");
        PrepareExit();
        _platform.Quit(0);
    }

    /// <summary>What must happen before the desk goes, whether it is asked to or the message loop simply ended. Done once.</summary>
    private void PrepareExit()
    {
        if (_exitPrepared) return;
        _exitPrepared = true;
        IReadOnlyList<JournalEntry> stillFolded = Array.Empty<JournalEntry>();
        try
        {
            if (_settings.Current.Startup.RestoreFoldedWindowsOnExit)
            {
                var asked = _shell.ReopenFoldedByDesk();
                _log.Info("Desk", "unfolded.on.exit", ("windows", asked));
            }
            else
            {
                // the person chose to leave them folded: the journal keeps them so that "--restore-windows" can bring them back later
                stillFolded = CurrentJournalEntries().ToList();
            }
        }
        catch (Exception ex)
        {
            _log.Error("Desk", "unfold.failed", ex);
        }

        try { _journal.EndCleanly(stillFolded); }
        catch (Exception ex) { _log.Error("Desk", "journal.failed", ex); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        PrepareExit();
        _disposed = true;
        _quitting = true;

        Disconnect();
        _ticker.Dispose();
        _slips.Dispose();
        _panels.Dispose();
        Guarded(() => _furniture?.Dispose());
        foreach (var surface in _surfaces.Values) Guarded(surface.Dispose);
        _surfaces.Clear();
        Guarded(_frames.Dispose);
        _folded.Dispose();
        _shortcuts.Dispose();
        Guarded(() => _platform.Tray.Hide());
        _room.Dispose();
        _driver.Dispose();
        _reminders.Dispose();
        _apps.Dispose();

        // the person's own things are written last, and always
        Guarded(_post.Flush);
        Guarded(_memo.Flush);
        Guarded(_calendar.Flush);
        Guarded(_drawer.Flush);
        Guarded(_settings.Flush);
        _log.Info("Desk", "stopped");
    }

    private void Guarded(Action action)
    {
        try { action(); }
        catch (Exception ex) { _log.Warn("Desk", "dispose.step.failed", ("error", ex.Message)); }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- small helpers

    private MonitorInfo? PrimaryMonitor()
    {
        var monitors = _platform.Windows.Monitors;
        return monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors.FirstOrDefault();
    }

    /// <summary>The screen a command opens its panel on: the one the window in front is on, or the main one.</summary>
    private MonitorInfo? MonitorForCommand()
    {
        var monitors = _platform.Windows.Monitors;
        if (monitors.Count == 0) return null;
        var foreground = _platform.Windows.Foreground;
        if (foreground != 0)
        {
            // the desk's own layer in front is on the screen it covers; any other window is on the screen it is on
            if (_surfaces.Values.FirstOrDefault(s => s.OverlayHandle == foreground) is { } surface) return surface.Monitor;
            if (_platform.Windows.Query(foreground) is { } window && monitors.FirstOrDefault(m => m.Handle == window.Monitor) is { } found) return found;
        }
        return PrimaryMonitor();
    }

    private VolumeState SafeVolume()
    {
        try { return _platform.System.GetVolume(); }
        catch (Exception ex)
        {
            _log.Warn("Desk", "volume.read.failed", ("error", ex.Message));
            return new VolumeState(false, 0f, false);
        }
    }
}
