using System.Globalization;
using WalnutDesk.Components.Furniture;
using WalnutDesk.Components.Panels;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Quality;
using WalnutDesk.Core.Scheduling;
using WalnutDesk.Core.Windows;
using WalnutDesk.Desktop.Desk;
using WalnutDesk.Desktop.Room;
using WalnutDesk.Desktop.Startup;
using WalnutDesk.Settings;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Integration.Tests;

/// <summary>
/// The whole desk, wired by the director over a fake Windows: small screens, plain drawing (the cheapest graphics level), no animation, panels that only keep a record,
/// and a clock that moves when a test says so. Nothing here touches the real machine; the files are in a folder made for the test.
///
/// The room is not drawn unless a test asks (<see cref="DrawRooms"/>): drawing is the slow part, and most things the director decides do not depend on a picture.
/// </summary>
internal sealed class DirectorRig : IDisposable
{
    public static readonly SizeI Small = new(480, 300);
    public static readonly SizeI Large = new(960, 600);
    public static readonly RectI Box = new(40, 30, 300, 200);

    private readonly List<Action> _drawing = new();

    public FakePlatform Platform { get; } = new();
    public TempFolder Folder { get; } = new();
    public MemoryLog Log { get; } = new();
    public AppPaths Paths { get; }
    public List<SpyPanel> Spies { get; } = new();
    public List<LogLevel> LogLevels { get; } = new();
    public DateTime Now { get; set; } = new(2026, 11, 25, 9, 30, 0);
    public DeskDirector Director { get; }
    public SizeI Size { get; }

    /// <summary>What the panels were given the first time one was made (so a test can reach what a panel could do).</summary>
    public PanelServices? Services { get; private set; }

    /// <summary>Drawings of the room that were asked for and have not been made yet.</summary>
    public int PendingDrawings => _drawing.Count;

    /// <param name="screens">How many screens (side by side, the first one is the main screen).</param>
    /// <param name="size">The size of each screen.</param>
    /// <param name="settings">Settings the test wants on top of the plain ones (the person's own settings file, written before the desk starts).</param>
    /// <param name="plan">How the command line asked the program to start.</param>
    /// <param name="before">Runs before the desk exists: windows to be there, files left by an earlier run.</param>
    /// <param name="start">Whether to start the desk (a test that wants to look at it before it starts says no).</param>
    /// <param name="realPanels">Use the real panels (slow to draw) instead of panels that only keep a record.</param>
    /// <param name="firstRunDone">Whether the person has been through the welcome page already.</param>
    /// <param name="warmUp">Whether the desk makes the wood of the big panels in advance a few seconds after it starts (off, so that nothing happens that a test did not ask for).</param>
    /// <param name="furniture">Makes the studio that draws the panels' 3D furniture (left out, the panels keep their flat drawings, as in nearly every test).</param>
    public DirectorRig(int screens = 1, SizeI? size = null, Func<DeskSettings, DeskSettings>? settings = null, StartPlan? plan = null, Action<DirectorRig>? before = null,
                       bool start = true, bool realPanels = false, bool firstRunDone = true, bool warmUp = false, Func<IScheduler, ILog, FurnitureStudio>? furniture = null)
    {
        var s = size ?? Small;
        Size = s;
        Platform.Windows.MonitorList.Clear();
        for (var i = 0; i < screens; i++)
        {
            var bounds = new RectI(i * s.Width, 0, s.Width, s.Height);
            Platform.Windows.MonitorList.Add(new MonitorInfo(i + 1, "DISPLAY" + (i + 1), bounds, new RectI(bounds.X, bounds.Y, bounds.Width, bounds.Height - 20), 96, i == 0));
        }

        Paths = AppPaths.ForRoot(Folder.Path);
        Paths.EnsureCreated();
        WriteSettings(settings, firstRunDone);
        before?.Invoke(this);

        Director = new DeskDirector(Platform, new DeskDirectorOptions
        {
            Paths = Paths,
            Fonts = TestFonts.Get(),
            Log = Log,
            SetLogLevel = level => LogLevels.Add(level),
            Plan = plan ?? new StartPlan(StartMode.Run, DeskCommand.None, false, null, null),
            StartupCommand = "\"C:\\Walnut\\WalnutDesk.exe\" --startup",
            Now = () => Now,
            Culture = CultureInfo.InvariantCulture,
            Background = work => _drawing.Add(work),
            Machine = new MachineProfile(4, 8192, false),
            ExportFolder = Folder.File("export"),
            RoomSettle = TimeSpan.FromMilliseconds(20),
            WarmUp = warmUp,
            Furniture = furniture,
            PanelFactory = realPanels ? null : (id, services) =>
            {
                Services ??= services;
                var spy = new SpyPanel(id);
                Spies.Add(spy);
                return spy;
            },
        });
        if (start) Director.Start();
    }

    private void WriteSettings(Func<DeskSettings, DeskSettings>? extra, bool firstRunDone)
    {
        using var store = SettingsStore.ForFile(Paths.SettingsFile, new FakeScheduler(), NullLog.Instance);
        store.Load();
        store.Update(current =>
        {
            var plain = current with
            {
                Startup = current.Startup with { FirstRunCompleted = firstRunDone },
                Performance = current.Performance with { Quality = QualityMode.Compatibility, CacheRoom = false },
                Motion = current.Motion with { Enabled = false },
            };
            return extra is null ? plain : extra(plain);
        });
        store.Flush();
    }

    // ------------------------------------------------------------------------------------------------------------------------------- what can be seen

    public IEnumerable<FakeOverlay> Desks => Platform.Overlays.Of(OverlayRole.Desk);
    public FakeOverlay Desk(int screen = 1) => Desks.Single(d => d.Bounds.X == (screen - 1) * Size.Width);
    public IEnumerable<FakeOverlay> PanelLayers => Platform.Overlays.Of(OverlayRole.Object);
    public IEnumerable<FakeOverlay> SlipLayers => Platform.Overlays.Of(OverlayRole.Toast);

    /// <summary>The sheets of paper around windows (not the little corners that lift).</summary>
    public IEnumerable<FakeOverlay> Papers => Platform.Overlays.Of(OverlayRole.Paper).Where(o => o.Name.StartsWith("Paper - ", StringComparison.Ordinal));

    public IEnumerable<FakeOverlay> ShownPapers => Papers.Where(o => o.IsVisible);
    public DeskSurface Surface(int screen = 1) => Director.Surfaces.Single(s => s.Slot == "DISPLAY" + screen);
    public SpyPanel? SpyFor(PanelId id) => Spies.LastOrDefault(s => s.Id == id);

    /// <summary>The state of the key chords by slot name.</summary>
    public ShortcutStatus Shortcut(ShortcutSlot slot) => Director.Shortcuts.Single(s => s.Slot == slot);

    // ------------------------------------------------------------------------------------------------------------------------------- what can be done

    /// <summary>Makes the drawings of the room that were asked for (the real drawing, here on the test's own thread), and lets the pictures arrive.</summary>
    public void DrawRooms()
    {
        for (var round = 0; round < 8 && _drawing.Count > 0; round++)
        {
            var work = _drawing.ToArray();
            _drawing.Clear();
            foreach (var w in work) w();
            Platform.Scheduler.Drain();
        }
    }

    /// <summary>Clicks a thing on the desk where the person would see it (the room has to have been drawn).</summary>
    public void ClickOn(DeskTarget target, int screen = 1)
    {
        var surface = Surface(screen);
        var frame = surface.Frame ?? throw new InvalidOperationException("The room has not been drawn yet.");
        var centre = DeskTargets.Bounds(frame, target).Center;
        Desk(screen).Click((int)MathF.Round(centre.X), (int)MathF.Round(centre.Y));
    }

    /// <summary>Lets short waits pass and posted work run.</summary>
    public void Settle(double milliseconds = 200)
    {
        Platform.Scheduler.Drain();
        Platform.Scheduler.Advance(milliseconds);
    }

    /// <summary>A window of the person's, as it would be opened by some program (it takes the keyboard, as a new window does).</summary>
    public nint Window(string title = "Notes", RectI? bounds = null, uint processId = 100) => Platform.Windows.Add(title, bounds ?? Box, processId);

    /// <summary>Puts a window on another screen.</summary>
    public void MoveToScreen(nint window, int screen) =>
        Platform.Windows.Modify(window, w => w with { Monitor = screen }, WindowEventKind.Moved);

    public int LettersTitled(string contains) => Director.PostBox.Letters.Count(l => l.Title.Contains(contains, StringComparison.OrdinalIgnoreCase));

    public Core.Data.Letter? LetterTitled(string contains) => Director.PostBox.Letters.FirstOrDefault(l => l.Title.Contains(contains, StringComparison.OrdinalIgnoreCase));

    /// <summary>The commands the program gave to Windows, in order.</summary>
    public IReadOnlyList<string> Commands => Platform.Windows.Commands;

    public static string Activated(nint window) => $"activate {window:X}";

    public void Dispose()
    {
        Director.Dispose();
        Folder.Dispose();
    }
}
