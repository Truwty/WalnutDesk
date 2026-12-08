using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Windows;
using WalnutDesk.Desktop.Paper;

namespace WalnutDesk.Integration.Tests;

public class PaperLayoutTests
{
    private static readonly RectI Window = new(300, 200, 800, 500);
    private static readonly FrameMetrics M = FrameMetrics.For(96, true);

    [Fact]
    public void A_sheet_is_the_window_with_a_margin_and_a_header()
    {
        var g = PaperLayout.Compute(Window, M, false);
        Assert.Equal(new RectI(300 - M.Side, 200 - M.Header, 800 + 2 * M.Side, 500 + M.Header + M.Bottom), g.Sheet);
        Assert.Equal(g.Sheet.Inflate(M.ShadowReach), g.Overlay);
        Assert.Equal(M.Header, g.Header.Height);
        Assert.Equal(g.Sheet.Width, g.Header.Width);
        Assert.True(g.Overlay.Contains(g.Sheet));
        Assert.True(g.Sheet.Contains(g.Window));
    }

    [Fact]
    public void An_opened_out_window_has_no_margin_only_a_corner_at_its_lower_right()
    {
        var g = PaperLayout.Compute(Window, M, true);
        Assert.False(g.HasSheet);
        Assert.Equal(CornerPlacement.Lower, g.Placement);
        Assert.True(g.AtBottom);
        Assert.Equal(Window.Right, g.Tray.Right);
        Assert.Equal(Window.Bottom, g.Tray.Bottom);
        var box = PaperLayout.CornerBox(g, M);
        Assert.True(box.Right <= Window.Right + M.Pad && box.Bottom <= Window.Bottom + M.Pad);
    }

    [Fact]
    public void The_corner_of_an_ordinary_window_is_in_the_header_strip_and_ends_where_the_window_begins()
    {
        var g = PaperLayout.Compute(Window, M, false);
        Assert.Equal(CornerPlacement.Header, g.Placement);
        Assert.False(g.AtBottom);
        Assert.Equal(g.Sheet.Right, g.Tray.Right);
        Assert.Equal(g.Sheet.Top, g.Tray.Top);
        Assert.Equal(Window.Top, g.Tray.Bottom);          // the strip is the header: it stops at the program's own top edge
        var box = PaperLayout.CornerBox(g, M);
        Assert.Equal(Window.Top, box.Bottom);             // and so does the whole picture, shadow included
        Assert.False(box.IntersectsWith(Window));
    }

    [Fact]
    public void A_narrow_window_gets_only_the_little_pictures_and_a_wide_one_gets_words()
    {
        Assert.True(PaperLayout.Compute(Window, M, false).Labelled);
        var narrow = PaperLayout.Compute(new RectI(300, 200, 220, 300), M, false);
        Assert.False(narrow.Labelled);
        Assert.Equal(PaperLayout.TrayWidth(M, false), narrow.Tray.Width);
        Assert.True(PaperLayout.TrayWidth(M, false) < PaperLayout.TrayWidth(M, true));
        // every choice still has a place on the narrowest window that gets paper at all
        var smallest = PaperLayout.Compute(new RectI(300, 200, 120, 200), M, false);
        Assert.True(smallest.Tray.Left >= smallest.Sheet.Left);
    }

    [Fact]
    public void A_window_against_the_top_of_the_screen_has_its_corner_at_the_lower_right_instead()
    {
        var screens = new[] { new RectI(0, 0, 1920, 1040) };
        var flush = PaperLayout.Compute(new RectI(300, 0, 800, 500), M, false, screens);
        Assert.Equal(CornerPlacement.Lower, flush.Placement);         // the header strip would be above the screen
        Assert.True(flush.Tray.Top >= 0 + M.Guard + M.Pad);           // and it keeps well below the program's own title bar
        var below = PaperLayout.Compute(new RectI(300, 200, 800, 500), M, false, screens);
        Assert.Equal(CornerPlacement.Header, below.Placement);
        var edge = PaperLayout.Compute(new RectI(300, M.Header, 800, 500), M, false, screens);
        Assert.Equal(CornerPlacement.Header, edge.Placement);          // the strip just fits on the screen
        var over = PaperLayout.Compute(new RectI(300, M.Header - 1, 800, 500), M, false, screens);
        Assert.Equal(CornerPlacement.Lower, over.Placement);           // one pixel off it
    }

    [Fact]
    public void A_corner_at_the_lower_edge_is_kept_on_the_screen()
    {
        var screens = new[] { new RectI(0, 0, 1920, 1040) };
        var tall = PaperLayout.Compute(new RectI(300, 0, 800, 1040), M, false, screens);   // its paper would run under the taskbar
        Assert.Equal(CornerPlacement.Lower, tall.Placement);
        Assert.Equal(1040, tall.Tray.Bottom);
        var onTheSecond = new[] { new RectI(0, 0, 1920, 1040), new RectI(1920, 0, 1920, 1080) };
        var other = PaperLayout.Compute(new RectI(2000, 0, 800, 1080), M, false, onTheSecond);
        Assert.Equal(1080, other.Tray.Bottom);
    }

    [Fact]
    public void A_window_too_short_for_a_corner_that_keeps_clear_of_its_title_bar_gets_none()
    {
        var screens = new[] { new RectI(0, 0, 1920, 1040) };
        var tiny = PaperLayout.Compute(new RectI(300, 0, 400, 80), M, false, screens);
        Assert.Equal(CornerPlacement.None, tiny.Placement);
        Assert.False(tiny.HasCorner);
        Assert.True(tiny.Tray.IsEmpty);
        Assert.True(PaperLayout.CornerBox(tiny, M).IsEmpty);
        // with room above it the same window has its corner in the header
        Assert.Equal(CornerPlacement.Header, PaperLayout.Compute(new RectI(300, 100, 400, 80), M, false, screens).Placement);
    }

    [Theory]
    [InlineData(96)]
    [InlineData(120)]
    [InlineData(144)]
    [InlineData(192)]
    [InlineData(288)]
    public void The_corner_never_lies_over_the_programs_own_title_bar_at_any_size_place_or_dpi(uint dpi)
    {
        var m = FrameMetrics.For(dpi, true);
        var screens = new[] { new RectI(0, 0, 1920, 1040), new RectI(1920, 200, 2560, 1400) };
        var failures = new List<string>();
        var checkedCount = 0;
        foreach (var width in new[] { 120, 134, 200, 260, 340, 400, 520, 800, 1280, 1900 })
        foreach (var height in new[] { 60, 90, 120, 160, 240, 400, 900, 1040 })
        foreach (var x in new[] { -50, 0, 7, 300, 1500, 1920, 2200, 4000 })
        foreach (var y in new[] { -30, 0, 10, 26, 40, 100, 300, 600, 1000, 1500 })
        foreach (var maximized in new[] { false, true })
        {
            var window = new RectI(x, y, width, height);
            var g = PaperLayout.Compute(window, m, maximized, screens);
            if (!g.HasCorner) continue;
            checkedCount++;
            var box = PaperLayout.CornerBox(g, m);
            var titleBar = new RectI(window.X, window.Y, window.Width, m.Guard);
            if (box.IntersectsWith(titleBar)) failures.Add($"title bar: {window} dpi {dpi} maximized {maximized}: the picture {box} reaches the title bar {titleBar}");
            if (g.Placement == CornerPlacement.Header && box.IntersectsWith(window)) failures.Add($"over the program: {window} dpi {dpi}: the header-strip picture {box} is over the program");
            if (g.Placement == CornerPlacement.Header && !screens.Any(a => a.Contains(g.Tray))) failures.Add($"strip off screen: {window} dpi {dpi}: the header strip {g.Tray} is not on a screen");
            // a window whose lower right corner is on a screen (not one lost off the edge, which the desk brings back) has its lower corner on that screen too
            var corner = window.Right - 1;
            var lowerRight = screens.Any(a => a.Contains(corner, window.Bottom - 1));
            if (g.Placement == CornerPlacement.Lower && lowerRight && !screens.Any(a => a.Contains(g.Tray.Right - 1, g.Tray.Bottom - 1)))
                failures.Add($"off screen: {window} dpi {dpi}: the lower corner {g.Tray} hangs off every screen");
        }
        Assert.True(checkedCount > 1000, $"only {checkedCount} cases had a corner");
        Assert.True(failures.Count == 0, $"{failures.Count} problem(s), the first: {(failures.Count > 0 ? failures[0] : "")}");
    }

    [Fact]
    public void The_margins_grow_with_the_dpi()
    {
        var big = FrameMetrics.For(192, true);
        Assert.Equal(M.Header * 2, big.Header);
        Assert.Equal(M.Side * 2, big.Side);
        Assert.Equal(0, FrameMetrics.For(96, false).HoleRadius);
    }

    [Theory]
    [InlineData(500, 300, FrameZone.None)]      // inside the window: the program's own
    [InlineData(500, 185, FrameZone.Header)]    // the strip above it
    [InlineData(500, 180, FrameZone.Header)]
    [InlineData(500, 175, FrameZone.Top)]       // the very top edge
    [InlineData(500, 174, FrameZone.Top)]
    [InlineData(296, 400, FrameZone.Left)]
    [InlineData(1104, 400, FrameZone.Right)]
    [InlineData(500, 705, FrameZone.Bottom)]
    [InlineData(294, 705, FrameZone.BottomLeft)]
    [InlineData(1105, 705, FrameZone.BottomRight)]
    [InlineData(294, 175, FrameZone.TopLeft)]
    [InlineData(1105, 175, FrameZone.TopRight)]
    [InlineData(10, 10, FrameZone.None)]        // away from the sheet
    public void Points_on_the_sheet_are_told_apart(int x, int y, FrameZone expected)
    {
        var g = PaperLayout.Compute(Window, M, false);
        Assert.Equal(expected, PaperLayout.HitTest(g, M, x, y, resizable: true));
    }

    [Fact]
    public void A_window_that_cannot_be_resized_is_moved_from_every_part_of_its_paper()
    {
        var g = PaperLayout.Compute(Window, M, false);
        Assert.Equal(FrameZone.Header, PaperLayout.HitTest(g, M, 296, 400, resizable: false));
        Assert.Equal(FrameZone.Header, PaperLayout.HitTest(g, M, 500, 705, resizable: false));
        Assert.Equal(FrameZone.None, PaperLayout.HitTest(g, M, 500, 300, resizable: false));
    }

    [Fact]
    public void Edges_map_to_the_systems_resize_edges_and_cursors()
    {
        Assert.Equal(FrameEdge.Left, PaperLayout.EdgeOf(FrameZone.Left));
        Assert.Equal(FrameEdge.BottomRight, PaperLayout.EdgeOf(FrameZone.BottomRight));
        Assert.Equal(FrameEdge.Caption, PaperLayout.EdgeOf(FrameZone.Header));
        Assert.Equal(CursorKind.ResizeEW, PaperLayout.CursorOf(FrameZone.Right));
        Assert.Equal(CursorKind.ResizeNS, PaperLayout.CursorOf(FrameZone.Top));
        Assert.Equal(CursorKind.ResizeNWSE, PaperLayout.CursorOf(FrameZone.TopLeft));
        Assert.Equal(CursorKind.ResizeNESW, PaperLayout.CursorOf(FrameZone.BottomLeft));
        Assert.Equal(CursorKind.Arrow, PaperLayout.CursorOf(FrameZone.Header));
    }

    [Fact]
    public void The_corner_grows_from_a_small_mark_to_a_strip_along_the_header()
    {
        var g = PaperLayout.Compute(Window, M, false);
        var rest = PaperLayout.TrayAt(g, M, 0f);
        var full = PaperLayout.TrayAt(g, M, 1f);
        Assert.Equal(M.Dog, rest.Cap, 0.01f);
        Assert.Equal(M.Dog, rest.Width, 0.01f);                      // at rest it is only the small folded mark
        Assert.Equal(M.Row, full.Cap, 0.01f);
        Assert.Equal(PaperLayout.TrayWidth(M, g.Labelled), full.Width, 0.01f);
        Assert.Equal(full.A.Y, full.TopLeft.Y, 0.01f);               // its top edge runs straight along the sheet's edge
        Assert.Equal(full.Cap, full.BottomLeft.Y, 0.01f);            // and it is as tall as a printed row, no more
        Assert.Equal(full.Cap, full.C.Y, 0.01f);                     // the fold slants down to the sheet's edge
        Assert.Equal(full.A.X, -full.Cap, 0.01f);
    }

    [Fact]
    public void Points_on_the_raised_corner_find_their_choice()
    {
        var g = PaperLayout.Compute(Window, M, false);
        for (var i = 0; i < PaperLayout.RowCount; i++)
        {
            var r = PaperLayout.Slot(g, M, i);
            Assert.Equal(i, PaperLayout.TrayHit(g, M, 1f, r.X + 8, r.Y + r.Height / 2));
        }
        Assert.Equal(PaperLayout.RowCount, PaperLayout.TrayHit(g, M, 1f, -4, M.Row - 2));         // on the fold, not on a choice
        Assert.Equal(-1, PaperLayout.TrayHit(g, M, 1f, -4, 2));                                    // above the fold line: not the corner
        Assert.Equal(-1, PaperLayout.TrayHit(g, M, 1f, 10, 5));                                    // beyond the sheet
        Assert.Equal(-1, PaperLayout.TrayHit(g, M, 1f, -100, M.Row + 6));                          // below the strip: that is the program's own title bar
        Assert.Equal(-1, PaperLayout.TrayHit(g, M, 1f, -(PaperLayout.TrayWidth(M, true) + 6), 5)); // left of the strip
        Assert.Equal(PaperLayout.RowCount, PaperLayout.TrayHit(g, M, 0f, -2, M.Dog - 2));          // the small mark at rest is all corner
        Assert.Equal(PaperLayout.RowCount, PaperLayout.TrayHit(g, M, 0.5f, -60, 10));              // a choice is not pressed before the corner is raised
    }

    [Fact]
    public void The_choices_lie_side_by_side_inside_the_strip_in_the_order_fold_unfold_discard()
    {
        foreach (var labelled in new[] { true, false })
        {
            var g = PaperLayout.Compute(labelled ? Window : new RectI(300, 200, 220, 300), M, false);
            Assert.Equal(labelled, g.Labelled);
            float previousRight = -PaperLayout.TrayWidth(M, labelled);
            for (var i = 0; i < PaperLayout.RowCount; i++)
            {
                var r = PaperLayout.Slot(g, M, i);
                Assert.Equal(previousRight, r.Left, 0.01f);          // side by side, in the order Fold, Unfold, Discard from the left
                Assert.Equal(0f, r.Top, 0.01f);
                Assert.Equal(M.Row, r.Bottom, 0.01f);                 // as tall as the strip, never taller
                previousRight = r.Right;
            }
            Assert.Equal(-M.Row, previousRight, 0.01f);               // and Discard ends where the fold begins, so the fold itself is never a choice
        }
    }

    [Fact]
    public void A_corner_at_the_lower_edge_is_the_same_strip_turned_over()
    {
        var g = PaperLayout.Compute(Window, M, true);
        var box = PaperLayout.CornerBox(g, M);
        var anchor = PaperLayout.CornerAnchorInBox(g, M);
        Assert.Equal(g.Tray.Right - box.X, anchor.X, 0.01f);
        Assert.Equal(g.Tray.Bottom - box.Y, anchor.Y, 0.01f);        // the sheet's corner is the strip's lower right end, and the strip rises from it
        var header = PaperLayout.Compute(Window, M, false);
        var top = PaperLayout.CornerAnchorInBox(header, M);
        Assert.Equal(M.Pad, top.Y, 0.01f);
    }

    [Fact]
    public void A_window_lost_off_the_screen_is_brought_back_and_one_in_view_is_left()
    {
        var monitors = new[] { new MonitorInfo(1, "A", new RectI(0, 0, 1920, 1080), new RectI(0, 0, 1920, 1040), 96, true) };
        Assert.Null(PaperLayout.BringBack(new RectI(100, 100, 600, 400), monitors, 48, 32));
        Assert.Null(PaperLayout.BringBack(new RectI(1900, 1000, 600, 400), monitors, 12, 12));   // a corner of it shows
        var back = PaperLayout.BringBack(new RectI(5000, 3000, 600, 400), monitors, 48, 32);
        Assert.NotNull(back);
        Assert.True(monitors[0].WorkArea.Contains(back!.Value));
        Assert.Equal(new RectI(1320, 640, 600, 400), back.Value);
    }

    [Fact]
    public void A_window_lost_between_two_screens_goes_to_the_nearer()
    {
        var monitors = new[]
        {
            new MonitorInfo(1, "A", new RectI(0, 0, 1920, 1080), new RectI(0, 0, 1920, 1040), 96, true),
            new MonitorInfo(2, "B", new RectI(1920, 0, 1920, 1080), new RectI(1920, 0, 1920, 1080), 96, false),
        };
        var back = PaperLayout.BringBack(new RectI(4200, 100, 500, 300), monitors, 48, 32);
        Assert.NotNull(back);
        Assert.True(monitors[1].WorkArea.Contains(back!.Value));
    }
}
