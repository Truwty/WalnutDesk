using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Windows;
using WalnutDesk.Desktop.Paper;
using WalnutDesk.Desktop.Recovery;
using WalnutDesk.Desktop.Startup;
using WalnutDesk.Settings;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Integration.Tests;

/// <summary>
/// The basic end-to-end acceptance test the brief asks for: the desk starts beside programs that are already open; a program is opened; its paper is folded with the
/// corner menu, unfolded from its card on the desk, and discarded; the shell (the other windows, the tray, the key chords, the desk's own panels) keeps working all the
/// while; and when the desk ends, the person's computer is as it was.
///
/// This runs over a fake Windows, with the real program from its entry point inwards, so what it shows is the desk's own logic, not Windows' behaviour. The same
/// walk on a real desktop, with a real disposable test program, is <c>scripts/acceptance.ps1</c> (see docs/TESTING.md); it has not been run.
/// </summary>
public class AcceptanceTests
{
    private static readonly FrameMetrics M = FrameMetrics.For(96, true);

    /// <summary>A screen big enough for the programs below to lie where they were put (a smaller one makes the desk bring a window back on to it, which is a different test).</summary>
    private static readonly SizeI FullHd = new(1920, 1080);

    /// <summary>What a person could see of a window without the desk: its title, where it is and its state.</summary>
    private sealed record Seen(string Title, RectI Bounds, WindowFlags Flags);

    private static Dictionary<nint, Seen> Look(FakeWindowSystem windows) =>
        windows.Enumerate().ToDictionary(w => w.Handle, w => new Seen(w.Title, w.Bounds, w.Flags));

    /// <summary>The three ordinary programs the person already has open: different programs, classes and places.</summary>
    private static (nint Notepad, nint Calculator, nint Browser) OrdinaryPrograms(FakeWindowSystem windows)
    {
        windows.ProcessNames[100] = "notepad";
        windows.ProcessNames[101] = "CalculatorApp";
        windows.ProcessNames[102] = "browser";
        return (windows.Add("Untitled - Notepad", new RectI(100, 80, 640, 420), 100, "Notepad"),
                windows.Add("Calculator", new RectI(900, 120, 320, 480), 101, "ApplicationFrameWindow"),
                windows.Add("Example Domain - Browser", new RectI(300, 300, 900, 600), 102, "BrowserWindow"));
    }

    /// <summary>
    /// Does with the pointer what a person does: rests it on the turned-up corner of a window's paper until the corner lifts, then presses one of the printed rows
    /// (0 Fold, 1 Unfold or Refold, 2 Discard).
    /// </summary>
    private static void ChooseFromCorner(FakeScheduler clock, FakeWindowSystem windows, FakeOverlayFactory overlays, nint window, int row)
    {
        var corner = overlays.Alive.Single(o => o.Name.StartsWith("Paper corner", StringComparison.Ordinal) && o.Z.Reference == window);
        var g = PaperLayout.Compute(windows.Query(window)!.Bounds, M, false, windows.Monitors.Select(mon => mon.WorkArea).ToArray());
        (int X, int Y) At(float dx, float dy)
        {
            var anchor = PaperLayout.CornerAnchorInBox(g, M);
            return ((int)(anchor.X + dx), (int)(anchor.Y + dy * (g.AtBottom ? -1 : 1)));
        }

        var (x, y) = At(-2, M.Dog - 2);
        corner.SendPointer(PointerKind.Move, x, y);
        clock.Advance(TimeSpan.FromMilliseconds(DeskSettings.Defaults.Paper.DogEarHoverMs + 400));
        var printed = PaperLayout.Slot(g, M, row);
        var (rx, ry) = At(printed.X + 6, printed.Y + printed.Height / 2);
        corner.SendPointer(PointerKind.Move, rx, ry);
        corner.SendPointer(PointerKind.Down, rx, ry, PointerButton.Left);
    }

    private static int PapersShown(FakeOverlayFactory overlays) =>
        overlays.Alive.Count(o => o.IsVisible && o.Name.StartsWith("Paper - ", StringComparison.Ordinal));

    // ------------------------------------------------------------------------------------------------------------------------------- with the desk running

    [Fact]
    public void A_window_is_folded_unfolded_from_its_card_and_discarded_and_the_shell_works_throughout()
    {
        nint notepad = 0, calculator = 0, browser = 0;
        Dictionary<nint, Seen> before = new();
        using var rig = new DirectorRig(size: FullHd, before: r =>
        {
            (notepad, calculator, browser) = OrdinaryPrograms(r.Platform.Windows);
            before = Look(r.Platform.Windows);
        });
        var windows = rig.Platform.Windows;
        var overlays = rig.Platform.Overlays;
        var clock = rig.Platform.Scheduler;
        rig.Settle();

        // 1. the desk is up and every ordinary program has its paper; nothing of theirs was moved, minimised or changed
        Assert.True(rig.Desk().IsVisible, "the desk is on the screen, behind the programs");
        Assert.Equal(3, PapersShown(overlays));
        Assert.Equal(before, Look(windows));
        Assert.True(rig.Platform.Tray.Visible, "the desk's icon is in the tray");
        Assert.NotEmpty(rig.Platform.Hotkeys.Registered);

        // 2. a program is opened: it gets its paper too, and takes the keyboard as a new window does
        var opened = windows.Add("Notes - Test Program", new RectI(500, 200, 700, 450), 103, "TestProgramWindow");
        rig.Settle();
        Assert.Equal(4, PapersShown(overlays));
        Assert.Equal(PaperPhase.Open, rig.Director.Shell.Get(opened)!.Phase);

        // 3. fold it with the corner menu: the program is minimised (it keeps running), its paper goes away, and a card for it lies on the desk
        ChooseFromCorner(clock, windows, overlays, opened, row: 0);
        rig.Settle();
        Assert.True(windows.Query(opened)!.IsMinimized, "the program is minimised, not closed");
        Assert.Equal(PaperPhase.Folded, rig.Director.Shell.Get(opened)!.Phase);
        Assert.Equal(3, PapersShown(overlays));
        Assert.Contains(rig.Director.Surfaces.SelectMany(s => s.Cards), c => c.Info.Handle == opened);
        var journal = RecoveryJournal.TryRead(rig.Paths.RecoveryJournalFile);
        Assert.Contains(journal!.Folded, e => e.Handle == (long)opened);
        Assert.False(journal.CleanExit, "the journal knows a window is folded and the desk is running");

        // 4. the shell goes on working: the other programs are as they were, and the desk's own things answer
        foreach (var other in new[] { notepad, calculator, browser }) Assert.Equal(before[other], Look(windows)[other]);
        rig.Director.Execute(DeskCommand.ToggleDrawer);
        rig.Settle();
        Assert.True(rig.Director.Panels.IsOpen, "the drawer opens");
        rig.Director.Execute(DeskCommand.ToggleDrawer);
        rig.Settle();
        Assert.False(rig.Director.Panels.IsOpen, "and shuts again");

        // 5. unfold it from its card on the desk, as the person would: bring the desk forward and press the card
        rig.Director.Execute(DeskCommand.ShowDesk);
        rig.Settle();
        var card = rig.Surface().Cards.Single(c => c.Info.Handle == opened);
        rig.Desk().Click((int)MathF.Round(card.Center.X), (int)MathF.Round(card.Center.Y));
        rig.Settle();
        Assert.False(windows.Query(opened)!.IsMinimized, "the program is back, with what it was showing");
        Assert.Equal(PaperPhase.Open, rig.Director.Shell.Get(opened)!.Phase);
        Assert.Empty(RecoveryJournal.TryRead(rig.Paths.RecoveryJournalFile)!.Folded);
        Assert.Empty(rig.Surface().Cards);
        Assert.Equal(4, PapersShown(overlays));

        // 6. discard it: the program is asked, politely, to close (it is never ended from outside), and when it has closed its paper is gone
        ChooseFromCorner(clock, windows, overlays, opened, row: 2);
        rig.Settle();
        Assert.Contains("close " + opened.ToString("X"), windows.Commands);
        Assert.Null(windows.Query(opened));
        Assert.Null(rig.Director.Shell.Get(opened));
        Assert.Equal(3, PapersShown(overlays));
        Assert.DoesNotContain(windows.Commands, c => c.StartsWith("kill", StringComparison.OrdinalIgnoreCase) || c.StartsWith("terminate", StringComparison.OrdinalIgnoreCase));

        // 7. everything else is exactly as it was before the desk was started
        Assert.Equal(before, Look(windows));
        Assert.Equal(0, rig.LettersTitled("problem"));
    }

    [Fact]
    public void Ending_the_desk_while_windows_are_folded_leaves_the_computer_as_it_was()
    {
        nint notepad = 0, calculator = 0, browser = 0;
        Dictionary<nint, Seen> before = new();
        using var rig = new DirectorRig(size: FullHd, before: r =>
        {
            (notepad, calculator, browser) = OrdinaryPrograms(r.Platform.Windows);
            before = Look(r.Platform.Windows);
        });
        rig.Settle();
        ChooseFromCorner(rig.Platform.Scheduler, rig.Platform.Windows, rig.Platform.Overlays, notepad, row: 0);
        ChooseFromCorner(rig.Platform.Scheduler, rig.Platform.Windows, rig.Platform.Overlays, browser, row: 0);
        rig.Settle();
        Assert.True(rig.Platform.Windows.Query(notepad)!.IsMinimized);
        Assert.True(rig.Platform.Windows.Query(browser)!.IsMinimized);
        Assert.Equal(1, PapersShown(rig.Platform.Overlays));

        rig.Director.Quit();
        rig.Director.Dispose();

        // the programs that were folded are open again where they were; nothing is left of the desk on the screen
        Assert.Equal(before, Look(rig.Platform.Windows));
        Assert.Empty(rig.Platform.Overlays.Alive);
        Assert.False(rig.Platform.Tray.Visible, "the icon is gone");
        Assert.Empty(rig.Platform.Hotkeys.Registered);
        var journal = RecoveryJournal.TryRead(rig.Paths.RecoveryJournalFile)!;
        Assert.True(journal.CleanExit);
        Assert.Empty(journal.Folded);
        Assert.False(rig.Platform.Windows.Query(calculator)!.IsMinimized, "the one that was never folded was left alone");
    }

    [Fact]
    public void A_program_that_ends_while_it_is_folded_leaves_no_card_and_no_complaint()
    {
        nint notepad = 0;
        using var rig = new DirectorRig(size: FullHd, before: r => (notepad, _, _) = OrdinaryPrograms(r.Platform.Windows));
        rig.Settle();
        ChooseFromCorner(rig.Platform.Scheduler, rig.Platform.Windows, rig.Platform.Overlays, notepad, row: 0);
        rig.Settle();
        Assert.Single(rig.Surface().Cards);

        rig.Platform.Windows.Remove(notepad);       // the program is ended from outside (the Task Manager, a crash of its own)
        rig.Settle();

        Assert.Empty(rig.Surface().Cards);
        Assert.Null(rig.Director.Shell.Get(notepad));
        Assert.Empty(RecoveryJournal.TryRead(rig.Paths.RecoveryJournalFile)!.Folded);
        Assert.Equal(2, PapersShown(rig.Platform.Overlays));
        Assert.Equal(0, rig.Director.PostBox.Letters.Count);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- from the program's entry point

    [Fact]
    public void The_whole_program_starts_folds_a_window_and_when_asked_to_quit_brings_it_back_and_leaves_nothing_on_the_screen()
    {
        using var host = new FakeHost();
        var windows = host.Platform.Windows;
        var (notepad, calculator, browser) = OrdinaryPrograms(windows);
        var before = Look(windows);
        using var second = new FakeHost(host);
        var secondCode = -1;

        host.Platform.OnRun = () =>
        {
            host.Platform.Scheduler.Advance(500);
            Assert.Equal(3, PapersShown(host.Platform.Overlays));
            ChooseFromCorner(host.Platform.Scheduler, windows, host.Platform.Overlays, calculator, row: 0);
            host.Platform.Scheduler.Advance(500);
            Assert.True(windows.Query(calculator)!.IsMinimized, "the calculator is folded");
            Assert.True(RecoveryJournal.TryRead(host.Paths.RecoveryJournalFile)!.Folded.Count == 1, "and the journal says so");

            // another copy of the program is started to ask the desk to go away
            secondCode = Task.Run(() => ProgramMain.Run(new[] { "--quit" }, second)).GetAwaiter().GetResult();
            var until = DateTime.UtcNow.AddSeconds(8);
            while (!host.Platform.QuitRequested && DateTime.UtcNow < until)
            {
                host.Platform.Scheduler.Drain();
                Thread.Sleep(5);
            }
            Assert.True(host.Platform.QuitRequested, "the desk heard it");
            return host.Platform.ExitCode;
        };

        var code = ProgramMain.Run(Array.Empty<string>(), host);

        Assert.Equal(0, code);
        Assert.Equal(0, secondCode);
        Assert.Equal(before, Look(windows));          // the calculator is open again, all three are where they were
        Assert.Empty(host.Platform.Overlays.Alive);
        Assert.False(host.Platform.Tray.Visible);
        Assert.Empty(host.Platform.Hotkeys.Registered);
        Assert.True(host.Platform.Disposed);
        Assert.Empty(host.Messages);
        var journal = RecoveryJournal.TryRead(host.Paths.RecoveryJournalFile)!;
        Assert.True(journal.CleanExit);
        Assert.Empty(journal.Folded);
        Assert.NotEqual(0, notepad + browser);
    }
}
