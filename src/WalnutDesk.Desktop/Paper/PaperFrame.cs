using System.Numerics;
using WalnutDesk.Core.Animation;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Scheduling;
using WalnutDesk.Core.Windows;
using WalnutDesk.Rendering.Text;
using WalnutDesk.Settings;
using WalnutDesk.Desktop.Tracking;

namespace WalnutDesk.Desktop.Paper;

/// <summary>Everything a frame needs from the rest of the program. Looked up when needed, so a change of settings or of the lamp shows on the next paint.</summary>
public sealed class PaperFrameServices
{
    public required IOverlayFactory Overlays { get; init; }
    public required IWindowSystem Windows { get; init; }
    public required WindowRegistry Registry { get; init; }
    public required PaperShell Shell { get; init; }
    public required IScheduler Scheduler { get; init; }
    public required Animator Animator { get; init; }
    public required Func<DeskSettings> Settings { get; init; }
    public required Func<PaperStyle> Style { get; init; }
    public required Func<FontLibrary> Fonts { get; init; }
    public required Func<bool> Enabled { get; init; }
    public Func<bool> RoundedWindowCorners { get; init; } = () => true;
    public Func<IReadOnlyList<MonitorInfo>> Monitors { get; init; } = () => Array.Empty<MonitorInfo>();
    public ILog Log { get; init; } = NullLog.Instance;
}

/// <summary>When a window gets paper. Pure, so it can be tested without a screen.</summary>
public static class FrameRules
{
    public static bool Eligible(WindowInfo info, PaperSheet sheet, PaperSettings paper)
    {
        if (!paper.FramesEnabled || sheet.Phase != PaperPhase.Open) return false;
        if (!info.IsVisible || info.IsMinimized || info.IsCloaked) return false;
        // a program with more rights cannot be asked to do anything, and a full-screen one has no room for paper
        if (info.Flags.HasFlag(WindowFlags.Elevated) || info.Flags.HasFlag(WindowFlags.Fullscreen)) return false;
        if (info.IsMaximized && !paper.FrameMaximizedWindows) return false;
        return info.Bounds.Width >= 120 && info.Bounds.Height >= 60;
    }

    public static IReadOnlyList<string> Labels(bool maximized) => new[] { "Fold", maximized ? "Refold" : "Unfold", "Discard" };
}

/// <summary>
/// The paper round one program's window: an overlay just under the window (the margin, with the title and the places to move and resize from) and a small one
/// just over it (the corner that turns back). The window itself is the program's own, live and untouched; nothing here ever copies what it shows.
/// </summary>
internal sealed class PaperFrame : IDisposable
{
    private readonly PaperFrameServices _s;
    private readonly nint _handle;
    private IOverlay? _sheet;
    private IOverlay? _corner;
    private FrameGeometry? _geo;
    private FrameMetrics _m;
    private (FrameGeometry G, FrameMetrics M, SheetState S, PaperStyle P)? _sheetKey;
    private (FrameGeometry G, int Lift, int Hover, bool Discarding, PaperStyle P)? _cornerKey;
    private float _lift;
    private Tween? _tween;
    private int _hover = -1;
    private bool _focused;
    private bool _disposed;
    private IDisposable? _hoverTimer;
    private IDisposable? _lowerTimer;
    private IDisposable? _repaintTimer;
    private bool _visiting;
    private double _lastPaint = double.NegativeInfinity;

    public PaperFrame(PaperFrameServices services, nint handle)
    {
        _s = services;
        _handle = handle;
    }

    public bool IsShown => _sheet is { IsVisible: true } || _corner is { IsVisible: true };

    // ------------------------------------------------------------------------------------------------------------------------------- keeping up

    public void SetFocused(bool focused)
    {
        if (_focused == focused) return;
        _focused = focused;
        if (IsShown) Update();
    }

    /// <summary>Looks at the window and the settings again: shows, moves, paints or hides the paper as needed.</summary>
    public void Update()
    {
        if (_disposed) return;
        var info = _s.Registry.Get(_handle);
        var sheet = _s.Shell.Get(_handle);
        var settings = _s.Settings();
        if (!_s.Enabled() || info is null || sheet is null || !FrameRules.Eligible(info, sheet, settings.Paper))
        {
            HideOverlays();
            return;
        }

        _m = FrameMetrics.For(info.Dpi == 0 ? 96u : info.Dpi, _s.RoundedWindowCorners());
        var geo = PaperLayout.Compute(info.Bounds, _m, info.IsMaximized, WorkAreas());
        _geo = geo;
        var style = _s.Style();
        var now = _s.Scheduler.NowMs;

        if (geo.HasSheet)
        {
            var state = new SheetState(info.Title, _focused, sheet.Discarding, settings.Paper.ShowDogEar && geo.HasCorner);
            var key = (geo, _m, state, style);
            var sheetOverlay = _sheet ??= CreateSheet(info);
            var previous = _sheetKey;
            var sameSize = previous is { } k0 && k0.G.Overlay.Size() == geo.Overlay.Size();
            var sameLook = sameSize && previous is { } k1 && k1.M == _m && k1.S == state && k1.P == style && k1.G.Placement == geo.Placement;
            if (sameLook && previous is { } old && old.G == geo)
            {
                // nothing changed
            }
            else if (sameLook)
            {
                // only moved: the picture is still right
                sheetOverlay.SetBounds(geo.Overlay);
                _sheetKey = key;
            }
            else if (!sameSize && previous is { } was && sheetOverlay.IsVisible && now - _lastPaint < 30)
            {
                // being resized: paint at most about thirty times a second, and keep the last picture in the right place meanwhile
                sheetOverlay.SetBounds(geo.Overlay with { Width = was.G.Overlay.Width, Height = was.G.Overlay.Height });
                ScheduleRepaint();
            }
            else
            {
                _lastPaint = now;
                sheetOverlay.SetBounds(geo.Overlay);
                sheetOverlay.Present(SheetPainter.Paint(geo, _m, style, state, _s.Fonts().Get(FontRole.Serif)));
                _sheetKey = key;
            }
            sheetOverlay.SetInput(OverlayInput.Drawn);
            if (!sheetOverlay.IsVisible) sheetOverlay.Show();
        }
        else HideSheet();

        if (settings.Paper.ShowDogEar && geo.HasCorner) ShowCorner(info, sheet, geo, style);
        else HideCorner();
        Restack();
    }

    /// <summary>The usable part of every screen (without the taskbar), so the corner is put where it can be reached. Empty when the screens are not known.</summary>
    private IReadOnlyList<RectI> WorkAreas()
    {
        var monitors = _s.Monitors();
        if (monitors.Count == 0) return Array.Empty<RectI>();
        var areas = new RectI[monitors.Count];
        for (var i = 0; i < areas.Length; i++) areas[i] = monitors[i].WorkArea;
        return areas;
    }

    private void ScheduleRepaint()
    {
        if (_repaintTimer is not null) return;
        _repaintTimer = _s.Scheduler.After(TimeSpan.FromMilliseconds(34), () => { _repaintTimer = null; Update(); });
    }

    public void Restack()
    {
        if (_disposed) return;
        if (_sheet is { IsVisible: true }) _sheet.SetZ(ZPlacement.Below(_handle));
        if (_corner is { IsVisible: true }) _corner.SetZ(ZPlacement.Above(_handle));
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the margin

    private IOverlay CreateSheet(WindowInfo info)
    {
        var overlay = _s.Overlays.Create(OverlayRole.Paper, "Paper - " + info.Title);
        overlay.SetInput(OverlayInput.Drawn);
        overlay.Pointer += OnSheetPointer;
        return overlay;
    }

    private void OnSheetPointer(PointerEvent e)
    {
        if (_disposed || _geo is null || _sheet is null) return;
        var info = _s.Registry.Get(_handle);
        if (info is null) return;
        var sx = _sheet.Bounds.X + e.X;
        var sy = _sheet.Bounds.Y + e.Y;
        var zone = PaperLayout.HitTest(_geo, _m, sx, sy, info.Flags.HasFlag(WindowFlags.Resizable));
        switch (e.Kind)
        {
            case PointerKind.Move:
                _sheet.SetCursor(PaperLayout.CursorOf(zone));
                break;
            case PointerKind.Down when e.Button == PointerButton.Left && zone != FrameZone.None:
                // the paper is the program's window's frame: holding it moves or resizes the window the way its own edge would
                _s.Shell.Activate(_handle);
                _s.Shell.BeginDrag(_handle, PaperLayout.EdgeOf(zone), sx, sy);
                break;
            case PointerKind.Down when e.Button == PointerButton.Right && zone == FrameZone.Header:
                _s.Shell.Activate(_handle);
                break;
            case PointerKind.DoubleClick when e.Button == PointerButton.Left && zone == FrameZone.Header:
                _s.Shell.ToggleOpenOut(_handle);
                break;
        }
    }

    private void HideSheet()
    {
        if (_sheet is { IsVisible: true }) _sheet.Hide();
        _sheetKey = null;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the corner

    private void ShowCorner(WindowInfo info, PaperSheet sheet, FrameGeometry geo, PaperStyle style)
    {
        var overlay = _corner ??= CreateCorner(info);
        var box = PaperLayout.CornerBox(geo, _m);
        overlay.SetBounds(box);
        PaintCorner(force: true, sheet.Discarding);
        overlay.SetInput(OverlayInput.Drawn);
        if (!overlay.IsVisible) overlay.Show();
    }

    private IOverlay CreateCorner(WindowInfo info)
    {
        var overlay = _s.Overlays.Create(OverlayRole.Paper, "Paper corner - " + info.Title);
        overlay.SetInput(OverlayInput.Drawn);
        overlay.Pointer += OnCornerPointer;
        return overlay;
    }

    private void PaintCorner(bool force, bool? discarding = null)
    {
        if (_corner is null || _geo is null) return;
        var sheet = _s.Shell.Get(_handle);
        var disc = discarding ?? sheet?.Discarding ?? false;
        var style = _s.Style();
        var key = (_geo, (int)MathF.Round(_lift * 100f), _hover, disc, style);
        if (!force && _cornerKey == key) return;
        _cornerKey = key;
        var labels = FrameRules.Labels(_geo.Maximized);
        _corner.Present(CornerPainter.Paint(_geo, _m, style, _lift, _hover, labels, _s.Fonts().Get(FontRole.SerifBold), disc));
    }

    private void OnCornerPointer(PointerEvent e)
    {
        if (_disposed || _geo is null || _corner is null) return;
        var anchor = PaperLayout.CornerAnchorInBox(_geo, _m);
        var sgn = _geo.AtBottom ? -1f : 1f;
        var hit = PaperLayout.TrayHit(_geo, _m, _lift, e.X - anchor.X, (e.Y - anchor.Y) * sgn);
        switch (e.Kind)
        {
            case PointerKind.Move:
                CancelLower();
                if (!_visiting)
                {
                    // the pointer has just come onto the corner: make sure it is stacked right over its own window before it is lifted
                    _visiting = true;
                    Restack();
                }
                if (_lift < 0.9f)
                {
                    if (hit >= 0) StartHoverTimer();
                    _corner.SetCursor(CursorKind.Hand);
                }
                else
                {
                    SetHover(hit is >= 0 and < PaperLayout.RowCount ? hit : -1);
                    _corner.SetCursor(_hover >= 0 ? CursorKind.Hand : CursorKind.Arrow);
                }
                break;
            case PointerKind.Leave:
                _visiting = false;
                CancelHoverTimer();
                SetHover(-1);
                ScheduleLower();
                break;
            case PointerKind.Down when e.Button == PointerButton.Left:
                if (_lift < 0.9f) { CancelHoverTimer(); Lift(); }
                else if (hit is >= 0 and < PaperLayout.RowCount) Choose(hit);
                break;
        }
    }

    private void StartHoverTimer()
    {
        if (_hoverTimer is not null || _lift >= 0.9f) return;
        var ms = Math.Clamp(_s.Settings().Paper.DogEarHoverMs, 0, 2000);
        _hoverTimer = _s.Scheduler.After(TimeSpan.FromMilliseconds(ms), () => { _hoverTimer = null; Lift(); });
    }

    private void CancelHoverTimer() { _hoverTimer?.Dispose(); _hoverTimer = null; }

    private void ScheduleLower()
    {
        if (_lowerTimer is not null || _lift <= 0f) return;
        _lowerTimer = _s.Scheduler.After(TimeSpan.FromMilliseconds(260), () => { _lowerTimer = null; Lower(); });
    }

    private void CancelLower() { _lowerTimer?.Dispose(); _lowerTimer = null; }

    private void SetHover(int row)
    {
        if (_hover == row) return;
        _hover = row;
        PaintCorner(force: false);
    }

    private void Lift() => Animate(1f);

    private void Lower() { SetHover(-1); Animate(0f); }

    private void Animate(float target)
    {
        _tween?.Cancel();
        if (Math.Abs(_lift - target) < 0.001f) return;
        _tween = _s.Animator.Start(_lift, target, 0.22, Easing.OutCubic, v => { _lift = v; PaintCorner(force: false); });
    }

    private void Choose(int row)
    {
        Lower();
        switch (row)
        {
            case 0: _s.Shell.Fold(_handle); break;
            case 1: _s.Shell.ToggleOpenOut(_handle); break;
            case 2: _s.Shell.Discard(_handle); break;
        }
    }

    private void HideCorner()
    {
        CancelHoverTimer();
        CancelLower();
        _tween?.Cancel();
        _lift = 0f;
        _hover = -1;
        _visiting = false;
        if (_corner is { IsVisible: true }) _corner.Hide();
        _cornerKey = null;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- ending

    private void HideOverlays()
    {
        HideSheet();
        HideCorner();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CancelHoverTimer();
        CancelLower();
        _repaintTimer?.Dispose();
        _tween?.Cancel();
        if (_sheet is not null) { _sheet.Pointer -= OnSheetPointer; _sheet.Dispose(); _sheet = null; }
        if (_corner is not null) { _corner.Pointer -= OnCornerPointer; _corner.Dispose(); _corner = null; }
    }
}

internal static class RectExtensions
{
    public static (int W, int H) Size(this RectI r) => (r.Width, r.Height);
}
