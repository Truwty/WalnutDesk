using System.Numerics;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Windows;

namespace WalnutDesk.Desktop.Paper;

/// <summary>Where on a sheet's margin a point is. The window itself is never part of a sheet: the pointer there belongs to the program.</summary>
public enum FrameZone { None, Header, Left, Right, Top, Bottom, TopLeft, TopRight, BottomLeft, BottomRight }

/// <summary>Where a sheet's turned-back corner (and the three choices printed on it) is put.</summary>
public enum CornerPlacement
{
    /// <summary>There is no corner: the window is so short that a corner at its lower edge could not keep clear of its own title bar.</summary>
    None,

    /// <summary>In the paper's header strip, above the window. This is the usual place, and nothing of the corner is ever over the program's own window, so its own minimise, maximise and close buttons are never covered.</summary>
    Header,

    /// <summary>Along the lower right of the window, inside it: for a window opened out to fill the screen, and for one whose header strip is off every screen (a window put against the top edge).</summary>
    Lower,
}

/// <summary>The sizes of a sheet's parts at one dpi, in pixels.</summary>
public readonly record struct FrameMetrics(
    int Header, int Side, int Bottom, int Radius, int HoleRadius, int Grip, int Dog, int Slot, int Icon, int Pad, int Row, int ShadowReach, int Guard)
{
    /// <param name="dpi">The window's dpi.</param>
    /// <param name="roundedWindowCorners">Whether windows have round corners (Windows 11), so the paper under a corner is shown there.</param>
    public static FrameMetrics For(uint dpi, bool roundedWindowCorners) => new(
        Header: Dpi.Scale(26, dpi),
        Side: Dpi.Scale(7, dpi),
        Bottom: Dpi.Scale(9, dpi),
        Radius: Dpi.Scale(4, dpi),
        HoleRadius: roundedWindowCorners ? Dpi.Scale(8, dpi) : 0,
        Grip: Math.Max(3, Dpi.Scale(5, dpi)),
        Dog: Dpi.Scale(22, dpi),
        Slot: Dpi.Scale(92, dpi),
        Icon: Dpi.Scale(32, dpi),
        Pad: Dpi.Scale(12, dpi),
        Row: Dpi.Scale(26, dpi),
        ShadowReach: Dpi.Scale(12, dpi),
        Guard: Dpi.Scale(56, dpi));
}

/// <summary>
/// Where the parts of a sheet are on the screen. A sheet is the window with a margin of paper round it (a header strip above, narrow sides, a little more below),
/// and a corner that turns back. A window that is opened out to fill the screen has no margin, only a corner tab at its lower right.
/// </summary>
/// <param name="Placement">Where the corner is (see <see cref="CornerPlacement"/>).</param>
/// <param name="Tray">The place the corner covers when it is fully raised (empty when there is no corner): a strip as tall as a printed row, ending at the sheet's right edge.</param>
/// <param name="Labelled">Whether the printed choices have words (a narrow window gets only the little pictures).</param>
public sealed record FrameGeometry(RectI Window, RectI Sheet, RectI Overlay, RectI Header, CornerPlacement Placement, RectI Tray, bool Labelled, bool Maximized)
{
    public bool HasSheet => !Sheet.IsEmpty;
    public bool HasCorner => Placement != CornerPlacement.None;

    /// <summary>True when the corner hangs from the lower right (its picture is then the header's upside down).</summary>
    public bool AtBottom => Placement == CornerPlacement.Lower;
}

public static class PaperLayout
{
    /// <summary>The number of choices printed on the corner: Fold, Unfold (or Refold) and Discard.</summary>
    public const int RowCount = 3;

    /// <param name="workAreas">The usable part of every screen (without the taskbar). Empty or null when they are not known, which counts as everywhere being usable.</param>
    public static FrameGeometry Compute(RectI window, FrameMetrics m, bool maximized, IReadOnlyList<RectI>? workAreas = null)
    {
        var sheet = maximized ? RectI.Empty : window.Inflate(m.Side, m.Header, m.Side, m.Bottom);
        var overlay = maximized ? RectI.Empty : sheet.Inflate(m.ShadowReach);
        var header = maximized ? RectI.Empty : new RectI(sheet.X, sheet.Y, sheet.Width, m.Header);

        // the corner hangs from the right edge of the paper (or of the window itself when it has no paper)
        var edge = maximized ? window : sheet;
        var labelled = edge.Width >= TrayWidth(m, true) + m.Slot;
        var width = TrayWidth(m, labelled);

        if (!maximized)
        {
            // the usual place: the header strip. It lies above the window, so nothing in it is ever over the program, whatever the program draws in its own title bar
            var strip = new RectI(edge.Right - width, edge.Top, width, m.Row);
            if (OnScreen(strip, workAreas)) return new FrameGeometry(window, sheet, overlay, header, CornerPlacement.Header, strip, labelled, false);
        }

        // no usable header strip (opened out, or put against the top edge of the screen): along the lower right, inside the window, kept on the screen
        var right = edge.Right;
        var bottom = edge.Bottom;
        if (workAreas is { Count: > 0 })
        {
            var area = AreaHolding(workAreas, right - 1, bottom - 1) ?? NearestArea(workAreas, window);
            right = Math.Min(right, area.Right);
            bottom = Math.Min(bottom, area.Bottom);
        }
        var lower = new RectI(right - width, bottom - m.Row, width, m.Row);

        // it must stay well clear of the program's own title bar (its buttons are there): the whole picture, shadow included, lies below the guarded band
        var clear = lower.Left >= window.Left && lower.Top - m.Pad >= window.Top + m.Guard;
        return new FrameGeometry(window, sheet, overlay, header, clear ? CornerPlacement.Lower : CornerPlacement.None, clear ? lower : RectI.Empty, labelled, maximized);
    }

    /// <summary>How wide the corner is when fully raised: three choices and the fold they hang from.</summary>
    public static int TrayWidth(FrameMetrics m, bool labelled) => RowCount * (labelled ? m.Slot : m.Icon) + m.Row;

    private static bool OnScreen(RectI r, IReadOnlyList<RectI>? areas)
    {
        if (areas is null || areas.Count == 0) return true;
        foreach (var area in areas)
            if (area.Contains(r)) return true;
        return false;
    }

    private static RectI? AreaHolding(IReadOnlyList<RectI> areas, int x, int y)
    {
        foreach (var area in areas)
            if (area.Contains(x, y)) return area;
        return null;
    }

    private static RectI NearestArea(IReadOnlyList<RectI> areas, RectI window)
    {
        var best = areas[0];
        var bestDistance = Distance(window, best);
        for (var i = 1; i < areas.Count; i++)
        {
            var d = Distance(window, areas[i]);
            if (d < bestDistance) { best = areas[i]; bestDistance = d; }
        }
        return best;
    }

    /// <summary>
    /// The square the corner's overlay covers: the raised corner and room for its shadow. In the header strip it stops exactly at the top edge of the window, so it
    /// can never lie over any part of the program.
    /// </summary>
    public static RectI CornerBox(FrameGeometry g, FrameMetrics m)
    {
        var t = g.Tray;
        if (t.IsEmpty) return RectI.Empty;
        return g.Placement == CornerPlacement.Header ? new RectI(t.X - m.Pad, t.Y - m.Pad, t.Width + 2 * m.Pad, t.Height + m.Pad) : t.Inflate(m.Pad);
    }

    /// <summary>The place of the sheet's corner inside the corner's own picture.</summary>
    public static Vector2 CornerAnchorInBox(FrameGeometry g, FrameMetrics m)
    {
        var box = CornerBox(g, m);
        return new Vector2(g.Tray.Right - box.X, (g.AtBottom ? g.Tray.Bottom : g.Tray.Top) - box.Y);
    }

    /// <summary>Which part of the margin a screen point is on. <paramref name="resizable"/> false makes every edge a place to move the window instead.</summary>
    public static FrameZone HitTest(FrameGeometry g, FrameMetrics m, int x, int y, bool resizable)
    {
        if (!g.HasSheet || !g.Sheet.Contains(x, y) || g.Window.Contains(x, y)) return FrameZone.None;
        var s = g.Sheet;
        var corner = m.Grip * 3;
        var nearLeft = x < s.Left + corner;
        var nearRight = x >= s.Right - corner;
        FrameZone zone;
        if (y < g.Window.Top)
        {
            if (y < s.Top + m.Grip) zone = nearLeft ? FrameZone.TopLeft : nearRight ? FrameZone.TopRight : FrameZone.Top;
            else if (y < s.Top + corner && nearLeft) zone = FrameZone.TopLeft;
            else if (y < s.Top + corner && nearRight) zone = FrameZone.TopRight;
            else zone = FrameZone.Header;
        }
        else if (y >= g.Window.Bottom)
        {
            zone = nearLeft ? FrameZone.BottomLeft : nearRight ? FrameZone.BottomRight : FrameZone.Bottom;
        }
        else if (x < g.Window.Left)
        {
            zone = y >= s.Bottom - corner ? FrameZone.BottomLeft : FrameZone.Left;
        }
        else
        {
            zone = y >= s.Bottom - corner ? FrameZone.BottomRight : FrameZone.Right;
        }
        return !resizable && zone != FrameZone.Header ? FrameZone.Header : zone;
    }

    public static FrameEdge EdgeOf(FrameZone zone) => zone switch
    {
        FrameZone.Left => FrameEdge.Left,
        FrameZone.Right => FrameEdge.Right,
        FrameZone.Top => FrameEdge.Top,
        FrameZone.Bottom => FrameEdge.Bottom,
        FrameZone.TopLeft => FrameEdge.TopLeft,
        FrameZone.TopRight => FrameEdge.TopRight,
        FrameZone.BottomLeft => FrameEdge.BottomLeft,
        FrameZone.BottomRight => FrameEdge.BottomRight,
        _ => FrameEdge.Caption,
    };

    public static CursorKind CursorOf(FrameZone zone) => zone switch
    {
        FrameZone.Left or FrameZone.Right => CursorKind.ResizeEW,
        FrameZone.Top or FrameZone.Bottom => CursorKind.ResizeNS,
        FrameZone.TopLeft or FrameZone.BottomRight => CursorKind.ResizeNWSE,
        FrameZone.TopRight or FrameZone.BottomLeft => CursorKind.ResizeNESW,
        _ => CursorKind.Arrow,
    };

    // ------------------------------------------------------------------------------------------------------------------------------- the corner

    /// <summary>
    /// The turned-back corner, relative to the sheet's corner and drawn as for the header strip (y down). At rest it is the small folded mark: a right-angled triangle
    /// whose long edge, A to C, is the fold. As it lifts, the paper behind the fold comes out along the strip to the left, as a band as tall as a printed row; the
    /// fold stays at the end, so the corner still looks like one turned back, and nothing of it goes beyond the strip.
    /// </summary>
    public readonly record struct TrayShape(Vector2 TopLeft, Vector2 A, Vector2 C, Vector2 BottomLeft, float Cap, float Width);

    /// <param name="lift">0 is the small mark at rest, 1 the whole corner raised.</param>
    public static TrayShape TrayAt(FrameGeometry g, FrameMetrics m, float lift)
    {
        var l = Mathx.Clamp01(lift);
        var cap = Mathx.Lerp(m.Dog, m.Row, l);
        var width = Mathx.Lerp(cap, TrayWidth(m, g.Labelled), l);
        return new TrayShape(new Vector2(-width, 0), new Vector2(-cap, 0), new Vector2(0, cap), new Vector2(-width, cap), cap, width);
    }

    /// <summary>The place of one printed choice (Fold, Unfold or Refold, Discard) on the fully raised corner, relative to the sheet's corner and drawn as for the header strip (y down).</summary>
    public static RectF Slot(FrameGeometry g, FrameMetrics m, int index)
    {
        var width = g.Labelled ? m.Slot : m.Icon;
        return new RectF(-(m.Row + (RowCount - index) * width), 0, width, m.Row);
    }

    /// <summary>
    /// Which choice (0 to 2) a point on the raised corner is over, <see cref="RowCount"/> for the rest of the corner, -1 for off it. The point is relative to the
    /// sheet's corner and drawn as for the header strip (y down; a corner at the lower edge flips its y first).
    /// </summary>
    public static int TrayHit(FrameGeometry g, FrameMetrics m, float lift, float dx, float dy)
    {
        var t = TrayAt(g, m, lift);
        var raised = lift >= 0.9f;
        var bottom = raised ? m.Row : t.Cap;
        if (dx < t.TopLeft.X || dx > 0 || dy < 0 || dy > bottom) return -1;
        if (dx > -t.Cap && dy < dx + t.Cap - 0.5f) return -1;       // above the fold line
        if (raised)
        {
            for (var i = 0; i < RowCount; i++)
            {
                var r = Slot(g, m, i);
                if (dx >= r.Left && dx < r.Right && dy >= r.Top && dy < r.Bottom) return i;
            }
        }
        return RowCount;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- off the screen

    /// <summary>A window that has no useful part on any screen is moved back onto the nearest one (so no sheet is lost off the edge). Null when it needs nothing.</summary>
    public static RectI? BringBack(RectI window, IReadOnlyList<MonitorInfo> monitors, int minimumWidth, int minimumHeight)
    {
        if (monitors.Count == 0 || window.IsEmpty) return null;
        foreach (var mon in monitors)
        {
            var seen = window.Intersect(mon.WorkArea);
            if (seen.Width >= minimumWidth && seen.Height >= minimumHeight) return null;
        }
        var nearest = monitors.OrderBy(mon => Distance(window, mon.WorkArea)).First();
        var moved = window.KeepInside(nearest.WorkArea);
        return moved == window ? null : moved;
    }

    private static long Distance(RectI a, RectI b)
    {
        var dx = Math.Max(0, Math.Max(b.Left - a.Right, a.Left - b.Right));
        var dy = Math.Max(0, Math.Max(b.Top - a.Bottom, a.Top - b.Bottom));
        return (long)dx * dx + (long)dy * dy;
    }
}
