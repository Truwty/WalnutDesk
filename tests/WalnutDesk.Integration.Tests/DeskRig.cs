using System.Numerics;
using WalnutDesk.Core.Animation;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Windows;
using WalnutDesk.Desktop.Paper;
using WalnutDesk.Desktop.Tracking;
using WalnutDesk.Settings;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Integration.Tests;

/// <summary>The window tracking and paper logic wired together over fakes, the way the desk wires them over Windows.</summary>
internal sealed class DeskRig : IDisposable
{
    public FakeWindowSystem Windows { get; } = new();
    public FakeScheduler Scheduler { get; } = new();
    public FakeOverlayFactory Overlays { get; } = new();
    public WindowRegistry Registry { get; }
    public PaperShell Shell { get; }
    public Animator Animator { get; } = new();
    public AnimationDriver Driver { get; }
    public List<PaperEvent> Events { get; } = new();
    public DeskSettings Settings { get; set; } = DeskSettings.Defaults;
    public PaperFrames? Frames { get; private set; }

    public static readonly RectI Box = new(200, 200, 600, 400);

    public DeskRig(uint ownPid = 1)
    {
        Registry = new WindowRegistry(Windows, ownPid);
        Shell = new PaperShell(Windows, Registry, Scheduler);
        Windows.Changed += Registry.Apply;
        Windows.Changed += e => { if (e.Kind == WindowEventKind.Focused) Shell.NoteForeground(e.Handle); };
        Shell.Changed += Events.Add;
        Driver = new AnimationDriver(Scheduler, Animator);
    }

    public PaperFrames StartFrames()
    {
        Frames = new PaperFrames(new PaperFrameServices
        {
            Overlays = Overlays,
            Windows = Windows,
            Registry = Registry,
            Shell = Shell,
            Scheduler = Scheduler,
            Animator = Animator,
            Settings = () => Settings,
            Style = () => PaperStyle.Create(0.5, 1.0, false, new Vector2(-0.7f, -0.7f)),
            Fonts = TestFonts.Get,
            Enabled = () => true,
            Monitors = () => Windows.Monitors,
        });
        return Frames;
    }

    public nint AddWindow(string title = "Notes", RectI? bounds = null) => Windows.Add(title, bounds ?? Box);

    /// <summary>The sheet overlay and the corner overlay a window's frame made (the first is just under the window, the second just over).</summary>
    public (FakeOverlay? Sheet, FakeOverlay? Corner) OverlaysFor(nint handle) =>
        (Overlays.Alive.FirstOrDefault(o => o.Name.StartsWith("Paper - ") && o.Z.Reference == handle),
         Overlays.Alive.FirstOrDefault(o => o.Name.StartsWith("Paper corner") && o.Z.Reference == handle));

    public void Settle() => Scheduler.Advance(TimeSpan.FromMilliseconds(600));

    public void Dispose()
    {
        Frames?.Dispose();
        Driver.Dispose();
    }
}
