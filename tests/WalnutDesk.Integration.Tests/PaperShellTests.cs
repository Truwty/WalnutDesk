using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Windows;
using WalnutDesk.Desktop.Paper;

namespace WalnutDesk.Integration.Tests;

public class PaperShellTests
{
    [Fact]
    public void Folding_minimises_the_window_and_the_sheet_is_folded()
    {
        using var rig = new DeskRig();
        var h = rig.AddWindow();
        Assert.True(rig.Shell.Fold(h).IsOk);
        var sheet = rig.Shell.Get(h)!;
        Assert.Equal(PaperPhase.Folded, sheet.Phase);
        Assert.True(sheet.FoldedByDesk);
        Assert.Contains("minimize " + h.ToString("X"), rig.Windows.Commands);
        Assert.Contains(rig.Events, e => e.Kind == PaperEventKind.Folded);
    }

    [Fact]
    public void Whoever_hears_that_a_sheet_folded_already_knows_it_was_the_desk_that_folded_it()
    {
        // Windows may report the window as minimised before the minimise call returns; the recovery journal is written when the news arrives
        using var rig = new DeskRig();
        var h = rig.AddWindow();
        var knownAsDesks = new List<bool>();
        rig.Shell.Changed += e =>
        {
            if (e.Kind == PaperEventKind.Folded) knownAsDesks.Add(e.Sheet.FoldedByDesk);
        };
        rig.Shell.Fold(h);
        Assert.Equal(new[] { true }, knownAsDesks.ToArray());
    }

    [Fact]
    public void A_fold_that_is_refused_does_not_leave_the_sheet_marked_as_folded_by_the_desk()
    {
        using var rig = new DeskRig();
        var h = rig.AddWindow();
        rig.Windows.Refusing.Add(h);
        Assert.False(rig.Shell.Fold(h).IsOk);
        Assert.False(rig.Shell.Get(h)!.FoldedByDesk);
        Assert.Equal(PaperPhase.Open, rig.Shell.Get(h)!.Phase);
    }

    [Fact]
    public void Reopening_restores_and_brings_the_window_to_the_front()
    {
        using var rig = new DeskRig();
        var a = rig.AddWindow("A");
        rig.AddWindow("B");
        rig.Shell.Fold(a);
        Assert.True(rig.Shell.Reopen(a).IsOk);
        Assert.Equal(PaperPhase.Open, rig.Shell.Get(a)!.Phase);
        Assert.Equal(a, rig.Windows.Foreground);
        Assert.Contains(rig.Events, e => e.Kind == PaperEventKind.Reopened);
    }

    [Fact]
    public void Opening_out_and_refolding_keep_their_own_sizes()
    {
        using var rig = new DeskRig();
        var h = rig.AddWindow();
        var work = rig.Windows.Monitors[0].WorkArea;
        rig.Shell.ToggleOpenOut(h);
        var sheet = rig.Shell.Get(h)!;
        Assert.True(sheet.IsMaximized);
        Assert.Equal(DeskRig.Box, sheet.NormalBounds);
        Assert.Equal(work, sheet.UnfoldedBounds);
        rig.Shell.ToggleOpenOut(h);
        Assert.False(sheet.IsMaximized);
        Assert.Equal(DeskRig.Box, sheet.Bounds);
        Assert.Equal(work, sheet.UnfoldedBounds);   // the opened-out size is still remembered
        Assert.Contains(rig.Events, e => e.Kind == PaperEventKind.OpenedOut);
        Assert.Contains(rig.Events, e => e.Kind == PaperEventKind.Refolded);
    }

    [Fact]
    public void A_window_folded_while_opened_out_comes_back_opened_out()
    {
        using var rig = new DeskRig();
        var h = rig.AddWindow();
        rig.Shell.ToggleOpenOut(h);
        rig.Shell.Fold(h);
        Assert.True(rig.Shell.Get(h)!.WasMaximizedWhenFolded);
        rig.Shell.Reopen(h);
        Assert.True(rig.Shell.Get(h)!.IsMaximized);
        Assert.Equal(DeskRig.Box, rig.Shell.Get(h)!.NormalBounds);
    }

    [Fact]
    public void Discarding_asks_the_program_to_close_and_the_sheet_goes_when_it_agrees()
    {
        using var rig = new DeskRig();
        var h = rig.AddWindow();
        Assert.True(rig.Shell.Discard(h).IsOk);
        Assert.Contains("close " + h.ToString("X"), rig.Windows.Commands);
        Assert.Null(rig.Shell.Get(h));
    }

    [Fact]
    public void A_program_that_keeps_its_window_open_is_never_forced_and_the_sheet_stops_looking_discarded()
    {
        using var rig = new DeskRig();
        rig.Windows.ClosesWhenAsked = false;   // "Save changes?"
        var h = rig.AddWindow();
        rig.Shell.Discard(h);
        var sheet = rig.Shell.Get(h)!;
        Assert.True(sheet.Discarding);
        rig.Scheduler.Advance(PaperShell.DiscardPatience + TimeSpan.FromMilliseconds(50));
        Assert.False(sheet.Discarding);
        Assert.Contains(rig.Events, e => e.Kind == PaperEventKind.DiscardCancelled);
        Assert.NotNull(rig.Windows.Query(h));
        Assert.DoesNotContain(rig.Windows.Commands, c => c.StartsWith("kill") || c.StartsWith("terminate"));
    }

    [Fact]
    public void A_refusal_is_reported_and_nothing_changes()
    {
        using var rig = new DeskRig();
        var h = rig.AddWindow();
        rig.Windows.Refusing.Add(h);
        var result = rig.Shell.Fold(h);
        Assert.Equal(CommandOutcome.Refused, result.Outcome);
        Assert.Equal(PaperPhase.Open, rig.Shell.Get(h)!.Phase);
        Assert.Contains(rig.Events, e => e.Kind == PaperEventKind.Refused);
    }

    [Fact]
    public void Commands_for_a_window_that_has_gone_say_so()
    {
        using var rig = new DeskRig();
        var h = rig.AddWindow();
        rig.Windows.Remove(h);
        Assert.Equal(CommandOutcome.Gone, rig.Shell.Fold(h).Outcome);
        Assert.Equal(CommandOutcome.Gone, rig.Shell.Discard(h).Outcome);
        Assert.Equal(CommandOutcome.Gone, rig.Shell.Reopen(h).Outcome);
        Assert.Equal(CommandOutcome.Gone, rig.Shell.ToggleOpenOut(h).Outcome);
    }

    [Fact]
    public void Folding_all_folds_every_open_sheet()
    {
        using var rig = new DeskRig();
        for (var i = 0; i < 4; i++) rig.AddWindow("W" + i);
        Assert.Equal(4, rig.Shell.FoldAll());
        Assert.Empty(rig.Shell.OpenSheets);
        Assert.Equal(4, rig.Shell.FoldedSheets.Count);
    }

    [Fact]
    public void Only_what_the_desk_folded_is_brought_back_by_the_desk()
    {
        using var rig = new DeskRig();
        var byDesk = rig.AddWindow("By the desk");
        var byPerson = rig.AddWindow("By the person");
        rig.Shell.Fold(byDesk);
        rig.Windows.Minimize(byPerson);   // the person minimised this one with the program's own button
        Assert.False(rig.Shell.Get(byPerson)!.FoldedByDesk);
        Assert.Equal(1, rig.Shell.ReopenFoldedByDesk());
        Assert.Equal(PaperPhase.Open, rig.Shell.Get(byDesk)!.Phase);
        Assert.Equal(PaperPhase.Folded, rig.Shell.Get(byPerson)!.Phase);
    }

    [Fact]
    public void A_window_minimised_elsewhere_is_a_folded_sheet_too()
    {
        using var rig = new DeskRig();
        var h = rig.AddWindow();
        rig.Windows.Minimize(h);
        Assert.Equal(PaperPhase.Folded, rig.Shell.Get(h)!.Phase);
        Assert.NotNull(rig.Shell.Get(h)!.FoldedAt);
    }

    [Fact]
    public void Folded_sheets_are_listed_oldest_first()
    {
        using var rig = new DeskRig();
        var a = rig.AddWindow("A");
        var b = rig.AddWindow("B");
        rig.Shell.Fold(b);
        rig.Scheduler.Advance(1000);
        rig.Shell.Fold(a);
        Assert.Equal(new[] { b, a }, rig.Shell.FoldedSheets.Select(s => s.Handle));
    }

    [Fact]
    public void Dragging_starts_the_systems_own_move()
    {
        using var rig = new DeskRig();
        var h = rig.AddWindow();
        rig.Shell.BeginDrag(h, FrameEdge.Caption, 300, 190);
        Assert.Contains("drag " + h.ToString("X") + " Caption", rig.Windows.Commands);
    }
}
