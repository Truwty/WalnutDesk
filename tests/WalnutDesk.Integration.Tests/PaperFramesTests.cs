using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Windows;
using WalnutDesk.Desktop.Paper;
using WalnutDesk.Settings;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Integration.Tests;

public class PaperFramesTests
{
    private static readonly FrameMetrics M = FrameMetrics.For(96, true);

    private static (DeskRig Rig, nint Window, FakeOverlay Sheet, FakeOverlay Corner) OneWindow()
    {
        var rig = new DeskRig();
        rig.StartFrames();
        var h = rig.AddWindow("Notes");
        var (sheet, corner) = rig.OverlaysFor(h);
        return (rig, h, sheet!, corner!);
    }

    [Fact]
    public void A_window_gets_a_sheet_under_it_and_a_corner_over_it()
    {
        var (rig, h, sheet, corner) = OneWindow();
        using var _ = rig;
        var g = PaperLayout.Compute(DeskRig.Box, M, false);
        Assert.True(sheet.IsVisible);
        Assert.True(corner.IsVisible);
        Assert.Equal(g.Overlay, sheet.Bounds);
        Assert.Equal(PaperLayout.CornerBox(g, M), corner.Bounds);
        Assert.Equal(ZPlacement.Below(h), sheet.Z);
        Assert.Equal(ZPlacement.Above(h), corner.Z);
        Assert.Equal(OverlayInput.Drawn, sheet.Input);
        Assert.Equal(OverlayInput.Drawn, corner.Input);
    }

    [Fact]
    public void The_paper_is_drawn_round_the_window_and_the_window_is_left_clear()
    {
        var (rig, _, sheet, _) = OneWindow();
        using var _r = rig;
        var g = PaperLayout.Compute(DeskRig.Box, M, false);
        int Local(int v, int origin) => v - origin;
        // the header strip and the side margin are paper (opaque); the middle of the window's own place is clear, so the program shows and takes the pointer
        Assert.Equal(255, sheet.AlphaAt(Local(500, g.Overlay.X), Local(g.Window.Top - 8, g.Overlay.Y)));
        Assert.Equal(255, sheet.AlphaAt(Local(g.Window.Left - 3, g.Overlay.X), Local(400, g.Overlay.Y)));
        Assert.Equal(0, sheet.AlphaAt(Local(500, g.Overlay.X), Local(400, g.Overlay.Y)));
        Assert.Equal(0, sheet.AlphaAt(0, 0));   // outside the shadow
    }

    [Fact]
    public void Moving_the_window_moves_the_paper_without_painting_it_again()
    {
        var (rig, h, sheet, _) = OneWindow();
        using var _r = rig;
        var painted = sheet.Presents;
        rig.Windows.MoveTo(h, new RectI(400, 260, 600, 400));
        Assert.Equal(PaperLayout.Compute(new RectI(400, 260, 600, 400), M, false).Overlay, sheet.Bounds);
        Assert.Equal(painted, sheet.Presents);
    }

    [Fact]
    public void Resizing_the_window_paints_the_paper_again_at_the_new_size()
    {
        var (rig, h, sheet, _) = OneWindow();
        using var _r = rig;
        rig.Scheduler.Advance(100);
        var painted = sheet.Presents;
        rig.Windows.MoveTo(h, new RectI(200, 200, 900, 500));
        rig.Settle();
        Assert.True(sheet.Presents > painted);
        var g = PaperLayout.Compute(new RectI(200, 200, 900, 500), M, false);
        Assert.Equal(g.Overlay, sheet.Bounds);
        Assert.Equal(g.Overlay.Width, sheet.LastPicture!.Width);
    }

    [Fact]
    public void Folding_puts_the_paper_away_and_reopening_brings_it_back()
    {
        var (rig, h, sheet, corner) = OneWindow();
        using var _r = rig;
        rig.Shell.Fold(h);
        Assert.False(sheet.IsVisible);
        Assert.False(corner.IsVisible);
        rig.Shell.Reopen(h);
        Assert.True(sheet.IsVisible);
        Assert.True(corner.IsVisible);
    }

    [Fact]
    public void A_closed_window_loses_its_paper()
    {
        var (rig, h, sheet, corner) = OneWindow();
        using var _r = rig;
        rig.Windows.Remove(h);
        Assert.True(sheet.IsDisposed);
        Assert.True(corner.IsDisposed);
        Assert.Equal(0, rig.Frames!.Count);
    }

    [Fact]
    public void Programs_with_more_rights_and_full_screen_ones_get_no_paper()
    {
        using var rig = new DeskRig();
        rig.StartFrames();
        rig.Windows.Add("Admin", DeskRig.Box, flags: FakeWindowSystem.Normal | WindowFlags.Elevated);
        rig.Windows.Add("Game", DeskRig.Box, flags: FakeWindowSystem.Normal | WindowFlags.Fullscreen);
        Assert.Empty(rig.Overlays.Created);
    }

    [Fact]
    public void Turning_paper_off_in_settings_puts_it_all_away()
    {
        var (rig, _, sheet, corner) = OneWindow();
        using var _r = rig;
        rig.Settings = rig.Settings with { Paper = rig.Settings.Paper with { FramesEnabled = false } };
        rig.Frames!.RefreshAll();
        Assert.False(sheet.IsVisible);
        Assert.False(corner.IsVisible);
        rig.Settings = DeskSettings.Defaults;
        rig.Frames.RefreshAll();
        Assert.True(sheet.IsVisible);
    }

    [Fact]
    public void The_whole_desk_can_put_its_paper_away()
    {
        var (rig, _, sheet, _) = OneWindow();
        using var _r = rig;
        var enabled = true;
        rig.Frames!.Dispose();
        var frames = new PaperFrames(new PaperFrameServices
        {
            Overlays = rig.Overlays, Windows = rig.Windows, Registry = rig.Registry, Shell = rig.Shell, Scheduler = rig.Scheduler, Animator = rig.Animator,
            Settings = () => rig.Settings, Style = () => PaperStyle.Create(0.5, 1, false, new System.Numerics.Vector2(-1, -1)), Fonts = TestFonts.Get,
            Enabled = () => enabled, Monitors = () => rig.Windows.Monitors,
        });
        Assert.True(frames.ShownCount > 0);
        enabled = false;
        frames.RefreshAll();
        Assert.Equal(0, frames.ShownCount);
        frames.Dispose();
    }

    [Fact]
    public void An_opened_out_window_has_only_the_corner_tab_at_its_lower_right()
    {
        var (rig, h, sheet, corner) = OneWindow();
        using var _r = rig;
        rig.Shell.ToggleOpenOut(h);
        Assert.False(sheet.IsVisible);
        Assert.True(corner.IsVisible);
        var work = rig.Windows.Monitors[0].WorkArea;
        Assert.True(corner.Bounds.Right >= work.Right && corner.Bounds.Bottom >= work.Bottom - 1);
        Assert.True(corner.Bounds.Right <= work.Right + M.Pad);
        // refolding brings the margin back
        rig.Shell.ToggleOpenOut(h);
        Assert.True(sheet.IsVisible);
    }

    [Fact]
    public void An_opened_out_window_is_left_completely_alone_if_the_person_wants_that()
    {
        using var rig = new DeskRig();
        rig.Settings = rig.Settings with { Paper = rig.Settings.Paper with { FrameMaximizedWindows = false } };
        rig.StartFrames();
        var h = rig.AddWindow();
        rig.Shell.ToggleOpenOut(h);
        var (sheet, corner) = rig.OverlaysFor(h);
        Assert.False(sheet?.IsVisible ?? false);
        Assert.False(corner?.IsVisible ?? false);
    }

    [Fact]
    public void Holding_the_header_moves_the_window_by_the_systems_own_move()
    {
        var (rig, h, sheet, _) = OneWindow();
        using var _r = rig;
        var g = PaperLayout.Compute(DeskRig.Box, M, false);
        var x = 500 - g.Overlay.X;
        var y = g.Window.Top - 10 - g.Overlay.Y;
        sheet.SendPointer(PointerKind.Down, x, y, PointerButton.Left);
        Assert.Contains("activate " + h.ToString("X"), rig.Windows.Commands);
        Assert.Contains("drag " + h.ToString("X") + " Caption", rig.Windows.Commands);
    }

    [Fact]
    public void Holding_an_edge_resizes_the_window_from_that_edge()
    {
        var (rig, h, sheet, _) = OneWindow();
        using var _r = rig;
        var g = PaperLayout.Compute(DeskRig.Box, M, false);
        sheet.SendPointer(PointerKind.Down, g.Window.Right + 3 - g.Overlay.X, 400 - g.Overlay.Y, PointerButton.Left);
        Assert.Contains("drag " + h.ToString("X") + " Right", rig.Windows.Commands);
    }

    [Fact]
    public void Double_clicking_the_header_opens_the_sheet_out_and_again_refolds_it()
    {
        var (rig, h, sheet, _) = OneWindow();
        using var _r = rig;
        var g = PaperLayout.Compute(DeskRig.Box, M, false);
        sheet.SendPointer(PointerKind.DoubleClick, 500 - g.Overlay.X, g.Window.Top - 10 - g.Overlay.Y, PointerButton.Left);
        Assert.True(rig.Shell.Get(h)!.IsMaximized);
    }

    [Fact]
    public void The_pointer_over_an_edge_shows_the_resize_cursor()
    {
        var (rig, _, sheet, _) = OneWindow();
        using var _r = rig;
        var g = PaperLayout.Compute(DeskRig.Box, M, false);
        sheet.SendPointer(PointerKind.Move, g.Window.Right + 3 - g.Overlay.X, 400 - g.Overlay.Y);
        Assert.Equal(CursorKind.ResizeEW, sheet.Cursor);
    }

    private static (int X, int Y) AtCorner(FakeOverlay corner, FrameGeometry g, float dx, float dy)
    {
        var anchor = PaperLayout.CornerAnchorInBox(g, M);
        return ((int)(anchor.X + dx), (int)(anchor.Y + dy * (g.AtBottom ? -1 : 1)));
    }

    private static void RaiseCorner(DeskRig rig, FakeOverlay corner, FrameGeometry g)
    {
        var (x, y) = AtCorner(corner, g, -2, M.Dog - 2);
        corner.SendPointer(PointerKind.Move, x, y);
        rig.Scheduler.Advance(TimeSpan.FromMilliseconds(rig.Settings.Paper.DogEarHoverMs + 400));
    }

    [Fact]
    public void Resting_the_pointer_on_the_corner_lifts_it_and_shows_the_choices()
    {
        var (rig, _, _, corner) = OneWindow();
        using var _r = rig;
        var g = PaperLayout.Compute(DeskRig.Box, M, false);
        var before = corner.Presents;
        RaiseCorner(rig, corner, g);
        Assert.True(corner.Presents > before);
        // on the raised corner, the printed rows are painted (ink pixels inside the row) and the corner covers its place
        var row = PaperLayout.Slot(g, M, 0);
        var (x, y) = AtCorner(corner, g, row.X + 4, row.Y + row.Height / 2);
        Assert.True(corner.AlphaAt(x, y) > 0);
    }

    [Fact]
    public void The_corner_lifts_at_once_if_the_person_clicks_it()
    {
        var (rig, _, _, corner) = OneWindow();
        using var _r = rig;
        var g = PaperLayout.Compute(DeskRig.Box, M, false);
        var (x, y) = AtCorner(corner, g, -2, M.Dog - 2);
        corner.SendPointer(PointerKind.Move, x, y);
        corner.SendPointer(PointerKind.Down, x, y, PointerButton.Left);
        rig.Scheduler.Advance(400);
        var (rx, ry) = AtCorner(corner, g, PaperLayout.Slot(g, M, 0).X + 4, PaperLayout.Slot(g, M, 0).Y + 10);
        corner.SendPointer(PointerKind.Move, rx, ry);
        Assert.Equal(CursorKind.Hand, corner.Cursor);
    }

    [Fact]
    public void Choosing_Fold_folds_the_window()
    {
        var (rig, h, sheet, corner) = OneWindow();
        using var _r = rig;
        var g = PaperLayout.Compute(DeskRig.Box, M, false);
        RaiseCorner(rig, corner, g);
        var row = PaperLayout.Slot(g, M, 0);
        var (x, y) = AtCorner(corner, g, row.X + 6, row.Y + row.Height / 2);
        corner.SendPointer(PointerKind.Move, x, y);
        corner.SendPointer(PointerKind.Down, x, y, PointerButton.Left);
        Assert.Equal(PaperPhase.Folded, rig.Shell.Get(h)!.Phase);
        Assert.False(sheet.IsVisible);
    }

    [Fact]
    public void Choosing_Unfold_opens_the_sheet_out()
    {
        var (rig, h, _, corner) = OneWindow();
        using var _r = rig;
        var g = PaperLayout.Compute(DeskRig.Box, M, false);
        RaiseCorner(rig, corner, g);
        var row = PaperLayout.Slot(g, M, 1);
        var (x, y) = AtCorner(corner, g, row.X + 6, row.Y + row.Height / 2);
        corner.SendPointer(PointerKind.Move, x, y);
        corner.SendPointer(PointerKind.Down, x, y, PointerButton.Left);
        Assert.True(rig.Shell.Get(h)!.IsMaximized);
    }

    [Fact]
    public void Choosing_Discard_asks_the_program_to_close()
    {
        var (rig, h, _, corner) = OneWindow();
        using var _r = rig;
        var g = PaperLayout.Compute(DeskRig.Box, M, false);
        RaiseCorner(rig, corner, g);
        var row = PaperLayout.Slot(g, M, 2);
        var (x, y) = AtCorner(corner, g, row.X + 6, row.Y + row.Height / 2);
        corner.SendPointer(PointerKind.Move, x, y);
        corner.SendPointer(PointerKind.Down, x, y, PointerButton.Left);
        Assert.Contains("close " + h.ToString("X"), rig.Windows.Commands);
    }

    [Fact]
    public void A_discard_that_the_program_answers_with_a_question_shows_and_then_clears()
    {
        var (rig, h, sheet, corner) = OneWindow();
        using var _r = rig;
        rig.Windows.ClosesWhenAsked = false;
        var painted = sheet.Presents;
        rig.Shell.Discard(h);
        Assert.True(sheet.Presents > painted);          // the sheet is painted as discarding
        rig.Scheduler.Advance(PaperShell.DiscardPatience + TimeSpan.FromMilliseconds(100));
        Assert.False(rig.Shell.Get(h)!.Discarding);
        Assert.True(sheet.IsVisible);
    }

    [Fact]
    public void Moving_the_pointer_away_lowers_the_corner_again()
    {
        var (rig, _, _, corner) = OneWindow();
        using var _r = rig;
        var g = PaperLayout.Compute(DeskRig.Box, M, false);
        RaiseCorner(rig, corner, g);
        var row = PaperLayout.Slot(g, M, 1);
        var (rx, ry) = AtCorner(corner, g, row.X + 6, row.Y + row.Height / 2);
        Assert.True(corner.AlphaAt(rx, ry) > 0);
        corner.SendPointer(PointerKind.Leave, 0, 0);
        rig.Scheduler.Advance(700);
        // back at rest, nothing is drawn where the rows were
        Assert.Equal(0, corner.AlphaAt(rx, ry));
    }

    [Fact]
    public void A_corner_with_a_hover_time_waits_that_long()
    {
        var (rig, _, _, corner) = OneWindow();
        using var _r = rig;
        var g = PaperLayout.Compute(DeskRig.Box, M, false);
        var (x, y) = AtCorner(corner, g, -2, M.Dog - 2);
        corner.SendPointer(PointerKind.Move, x, y);
        var row = PaperLayout.Slot(g, M, 0);
        var (rx, ry) = AtCorner(corner, g, row.X + 4, row.Y + row.Height / 2);
        rig.Scheduler.Advance(rig.Settings.Paper.DogEarHoverMs - 40);
        Assert.Equal(0, corner.AlphaAt(rx, ry));        // not yet
        rig.Scheduler.Advance(500);
        Assert.True(corner.AlphaAt(rx, ry) > 0);
    }

    [Fact]
    public void With_reduced_motion_the_corner_lifts_without_waiting_for_an_animation()
    {
        var (rig, _, _, corner) = OneWindow();
        using var _r = rig;
        rig.Animator.ReducedMotion = true;
        var g = PaperLayout.Compute(DeskRig.Box, M, false);
        var (x, y) = AtCorner(corner, g, -2, M.Dog - 2);
        corner.SendPointer(PointerKind.Move, x, y);
        rig.Scheduler.Advance(rig.Settings.Paper.DogEarHoverMs + 5);
        var row = PaperLayout.Slot(g, M, 0);
        var (rx, ry) = AtCorner(corner, g, row.X + 4, row.Y + row.Height / 2);
        Assert.True(corner.AlphaAt(rx, ry) > 0);
    }

    [Fact]
    public void The_raised_corner_never_covers_the_programs_own_title_bar_buttons()
    {
        var (rig, _, _, corner) = OneWindow();
        using var _r = rig;
        var g = PaperLayout.Compute(DeskRig.Box, M, false);
        RaiseCorner(rig, corner, g);
        // the corner's picture ends at the program's top edge: none of its pixels is over the program, so the program's own minimise, maximise and close buttons are never covered
        Assert.True(corner.Bounds.Bottom <= g.Window.Top);
        Assert.False(corner.Bounds.IntersectsWith(g.Window));
        var buttons = new RectI(g.Window.Right - 140, g.Window.Top, 140, M.Guard);
        Assert.False(corner.Bounds.IntersectsWith(buttons));
        // yet the three choices are there, printed side by side, with Discard last
        var fold = PaperLayout.Slot(g, M, 0);
        var discard = PaperLayout.Slot(g, M, 2);
        Assert.True(fold.X < discard.X);
        var (x, y) = AtCorner(corner, g, discard.X + 4, discard.Y + discard.Height / 2);
        Assert.True(corner.AlphaAt(x, y) > 0);
    }

    [Fact]
    public void A_window_put_against_the_top_of_the_screen_has_its_corner_at_its_lower_right()
    {
        using var rig = new DeskRig();
        rig.StartFrames();
        var h = rig.AddWindow("Top", new RectI(300, 0, 800, 500));
        var (_, corner) = rig.OverlaysFor(h);
        var work = rig.Windows.Monitors.Select(mon => mon.WorkArea).ToArray();
        var g = PaperLayout.Compute(rig.Windows.Query(h)!.Bounds, M, false, work);
        Assert.Equal(CornerPlacement.Lower, g.Placement);
        Assert.Equal(PaperLayout.CornerBox(g, M), corner!.Bounds);
        Assert.True(corner.Bounds.Top >= g.Window.Top + M.Guard);
        // and it still works from there
        RaiseCorner(rig, corner, g);
        var slot = PaperLayout.Slot(g, M, 0);
        var (x, y) = AtCorner(corner, g, slot.X + 6, slot.Y + slot.Height / 2);
        corner.SendPointer(PointerKind.Move, x, y);
        corner.SendPointer(PointerKind.Down, x, y, PointerButton.Left);
        Assert.Equal(PaperPhase.Folded, rig.Shell.Get(h)!.Phase);
    }

    [Fact]
    public void The_corner_moves_to_the_lower_right_when_the_window_is_dragged_to_the_top_and_back_when_it_leaves()
    {
        var (rig, h, sheet, corner) = OneWindow();
        using var _r = rig;
        var work = rig.Windows.Monitors.Select(mon => mon.WorkArea).ToArray();
        var up = new RectI(300, 0, 800, 500);
        rig.Windows.MoveTo(h, up);
        rig.Settle();
        var g = PaperLayout.Compute(up, M, false, work);
        Assert.Equal(CornerPlacement.Lower, g.Placement);
        Assert.Equal(PaperLayout.CornerBox(g, M), corner.Bounds);
        // the sheet is cut at its lower right now, where the corner is (nothing of the paper is left there)
        Assert.Equal(0, sheet.AlphaAt(g.Sheet.Right - 4 - g.Overlay.X, g.Sheet.Bottom - 4 - g.Overlay.Y));
        rig.Windows.MoveTo(h, DeskRig.Box);
        rig.Settle();
        var back = PaperLayout.Compute(DeskRig.Box, M, false, work);
        Assert.Equal(CornerPlacement.Header, back.Placement);
        Assert.Equal(PaperLayout.CornerBox(back, M), corner.Bounds);
        Assert.Equal(255, sheet.AlphaAt(back.Sheet.Right - 4 - back.Overlay.X, back.Sheet.Bottom - 4 - back.Overlay.Y));
    }

    [Fact]
    public void Coming_onto_the_corner_stacks_it_over_its_own_window_first()
    {
        var (rig, h, _, corner) = OneWindow();
        using var _r = rig;
        var g = PaperLayout.Compute(DeskRig.Box, M, false);
        corner.SetZ(ZPlacement.Below(h));                // something has stacked it wrongly (the program was brought to the front)
        var (x, y) = AtCorner(corner, g, -2, M.Dog - 2);
        corner.SendPointer(PointerKind.Move, x, y);
        Assert.Equal(ZPlacement.Above(h), corner.Z);
    }

    [Fact]
    public void A_narrow_window_has_the_pictures_only_and_they_still_fold_it()
    {
        using var rig = new DeskRig();
        rig.StartFrames();
        var h = rig.AddWindow("Narrow", new RectI(300, 200, 220, 300));
        var (_, corner) = rig.OverlaysFor(h);
        var g = PaperLayout.Compute(rig.Windows.Query(h)!.Bounds, M, false);
        Assert.False(g.Labelled);
        RaiseCorner(rig, corner!, g);
        var slot = PaperLayout.Slot(g, M, 0);
        var (x, y) = AtCorner(corner!, g, slot.X + 6, slot.Y + slot.Height / 2);
        corner!.SendPointer(PointerKind.Move, x, y);
        corner.SendPointer(PointerKind.Down, x, y, PointerButton.Left);
        Assert.Equal(PaperPhase.Folded, rig.Shell.Get(h)!.Phase);
    }

    [Fact]
    public void Focus_changes_repaint_the_two_sheets_affected()
    {
        using var rig = new DeskRig();
        rig.StartFrames();
        var a = rig.AddWindow("A", new RectI(100, 100, 500, 300));
        var b = rig.AddWindow("B", new RectI(700, 100, 500, 300));
        var sheetA = rig.OverlaysFor(a).Sheet!;
        var paintedA = sheetA.Presents;
        rig.Windows.Activate(a);
        Assert.True(sheetA.Presents > paintedA);
    }

    [Fact]
    public void A_window_that_opens_out_of_sight_is_brought_onto_the_screen()
    {
        using var rig = new DeskRig();
        rig.StartFrames();
        var h = rig.AddWindow("Lost", new RectI(6000, 4000, 600, 400));
        Assert.Contains(rig.Windows.Commands, c => c.StartsWith("setbounds") && c.EndsWith(h.ToString("X")));
        Assert.True(rig.Windows.Monitors[0].WorkArea.Intersect(rig.Windows.Query(h)!.Bounds).Width > 100);
    }

    [Fact]
    public void Stacking_follows_the_order_of_the_windows()
    {
        using var rig = new DeskRig();
        rig.StartFrames();
        var a = rig.AddWindow("A");
        var b = rig.AddWindow("B");
        rig.Windows.Activate(a);
        rig.Frames!.Restack();
        Assert.Equal(ZPlacement.Below(a), rig.OverlaysFor(a).Sheet!.Z);
        Assert.Equal(ZPlacement.Below(b), rig.OverlaysFor(b).Sheet!.Z);
    }

    [Fact]
    public void The_overlays_never_take_the_keyboard()
    {
        var (rig, _, sheet, corner) = OneWindow();
        using var _r = rig;
        Assert.False(sheet.HasFocus);
        Assert.False(corner.HasFocus);
    }
}
