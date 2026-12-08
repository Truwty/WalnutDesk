using WalnutDesk.Components.Panels;
using WalnutDesk.Core.Animation;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Scheduling;
using WalnutDesk.Core.Windows;
using WalnutDesk.Rendering.Drawing;

namespace WalnutDesk.Desktop.Desk;

/// <summary>
/// One panel while it is open on the screen: the panel, the layer it is shown in, and everything between them: the shadow round it, the rise and fade at either end,
/// turning the layer's pointer, key and input-method events into the panel's own, and drawing it again when it asks. The host starts a session for each panel it
/// opens and lets go of it when it has faded away.
/// </summary>
internal sealed class PanelSession
{
    /// <summary>The keyboard may be taken away while a layer is being brought up (Windows is still deciding who is in front); a loss this soon is not the person's choice.</summary>
    private const double SettleMs = 400;
    private const int MostRefocus = 3;

    private readonly PanelHostServices _s;
    private readonly IScheduler _clock;
    private readonly Animator _animator;
    private readonly IDeskPanel _panel;
    private readonly IOverlay _overlay;
    private MonitorInfo _monitor = new(0, string.Empty, RectI.Empty, RectI.Empty, 96, false);
    private float _scale = 1f;
    private float _fittedScale;
    private int _margin;
    private SizeI _size;
    private RectI _rect;
    private RectI _layerBounds;
    private PixelBuffer? _panelBuffer;
    private PixelBuffer? _shadow;
    private PixelBuffer? _output;
    private (int W, int H, int M, bool HighContrast) _shadowFor;
    private float _progress;
    private Tween? _tween;
    private bool _dirty;
    private bool _queued;
    private bool _closing;
    private bool _gone;
    private bool _failed;
    private bool _inside;
    private bool _dragging;
    private bool _hooked;
    private int _refocused;
    private double _openedAt;
    private double _lastPresent = double.MinValue / 4;

    public PanelSession(PanelHostServices services, IDeskPanel panel, IOverlay overlay)
    {
        _s = services;
        _clock = services.Panels.Scheduler;
        _animator = services.Panels.Animator;
        _panel = panel;
        _overlay = overlay;
    }

    public PanelId Id => _panel.Id;
    public IDeskPanel Panel => _panel;
    public bool IsClosing => _closing;
    public RectI Bounds => _rect;

    /// <summary>The panel asks to be put away, or the person has clicked beside it or gone to something else.</summary>
    public event Action? Dismissed;

    public event Action<string>? Announced;

    /// <summary>Nothing of the session is left.</summary>
    public event Action? Finished;

    // ------------------------------------------------------------------------------------------------------------------------------- opening

    public bool Start(MonitorInfo monitor, PanelOpenOptions? options)
    {
        _monitor = monitor;
        try
        {
            _panel.Invalidated += OnInvalidated;
            _panel.CloseRequested += OnPanelCloseRequested;
            _panel.Announced += OnAnnounced;
            _hooked = true;
            Fit(first: true);
            _panel.Opening();
            if (options?.ShowAllApps == true && _panel is BookshelfPanel shelf) shelf.OpenAllApps();
        }
        catch (Exception ex)
        {
            // a panel that could not be opened is put away as one that was: it stops what it started, and everything is let go
            _s.Log.Error("Panels", "open.failed", ex, ("panel", _panel.Id.ToString()));
            Kill();
            return false;
        }

        _overlay.SetInput(OverlayInput.Drawn);
        _overlay.SetZ(ZPlacement.Top);
        _overlay.Pointer += OnPointer;
        _overlay.Key += OnKey;
        _overlay.Text += OnText;
        _overlay.Composition += OnComposition;
        _overlay.FocusLost += OnFocusLost;
        _overlay.CloseRequested += OnLayerCloseRequested;
        _openedAt = _clock.NowMs;
        _progress = 0f;
        // with motion switched off this finishes at once and the first picture is the whole panel
        _tween = _animator.Start(0f, 1f, 0.18, Easing.OutCubic, p => { _progress = p; MarkDirty(); });
        if (!Guard("paint", Paint, failQuietly: true))
        {
            Kill();
            return false;
        }
        _overlay.Show(activate: true);
        _overlay.Focus();
        return true;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- fitting it to the screen

    private void Fit(bool first)
    {
        var work = _monitor.WorkArea;
        var scale = PanelPlacement.ScaleFor(_monitor.Dpi);
        var size = _panel.PreferredSize(scale, new SizeI(Math.Max(1, work.Width), Math.Max(1, work.Height)));
        size = new SizeI(Math.Clamp(size.Width, 1, Math.Max(1, work.Width)), Math.Clamp(size.Height, 1, Math.Max(1, work.Height)));
        _scale = scale;
        _margin = PanelPlacement.ShadowMargin(scale);
        _rect = PanelPlacement.Place(_panel.Id, size, work, scale);
        if (first || size != _size || Math.Abs(scale - _fittedScale) > 1e-4f)
        {
            _size = size;
            _fittedScale = scale;
            _panel.Resize(size, scale);
        }
    }

    public void Refit(MonitorInfo monitor)
    {
        if (_gone || _closing) return;
        _monitor = monitor;
        Guard("fit", () =>
        {
            Fit(first: false);
            MarkDirty();
        });
    }

    // ------------------------------------------------------------------------------------------------------------------------------- drawing

    private void OnInvalidated()
    {
        if (!_closing) MarkDirty();
    }

    private void MarkDirty()
    {
        if (_gone) return;
        _dirty = true;
        if (_queued) return;
        _queued = true;
        var gap = 1000.0 / Math.Max(1, _s.MaxFramesPerSecond());
        var since = _clock.NowMs - _lastPresent;
        if (since >= gap) _clock.Post(Flush);
        else _clock.After(TimeSpan.FromMilliseconds(Math.Max(1.0, gap - since)), Flush);
    }

    private void Flush()
    {
        _queued = false;
        if (_gone || !_dirty) return;
        Guard("paint", Paint);
    }

    private void EnsureBuffers()
    {
        if (_panelBuffer is null || _panelBuffer.Width != _size.Width || _panelBuffer.Height != _size.Height) _panelBuffer = new PixelBuffer(_size.Width, _size.Height);
        var w = _size.Width + 2 * _margin;
        var h = _size.Height + 2 * _margin;
        if (_output is null || _output.Width != w || _output.Height != h) _output = new PixelBuffer(w, h);
        var highContrast = _s.Panels.Themes.Current.HighContrast;
        if (_shadow is null || _shadowFor != (_size.Width, _size.Height, _margin, highContrast))
        {
            // the panel's own corners are rounded about this much; the shadow only needs to be about the same shape, as it is soft
            _shadow = new PixelBuffer(w, h);
            if (!highContrast)
                new Canvas(_shadow).DropShadow(new RectF(_margin, _margin, _size.Width, _size.Height), 12f * _scale, 2f * _scale, 7f * _scale, 15f * _scale, new Rgba(0f, 0f, 0f, 0.42f));
            _shadowFor = (_size.Width, _size.Height, _margin, highContrast);
        }
    }

    private void Paint()
    {
        if (_gone) return;
        _dirty = false;
        EnsureBuffers();
        // a panel that has been put away is no longer asked to paint: what it last showed fades out
        if (!_closing) _panel.Paint(_panelBuffer!);
        var output = _output!;
        // furniture drawn in 3D has its own shadow on the desk under it; the soft rectangle is only for the flat drawings
        if (_panel.DrawsOwnShadow) Array.Clear(output.Pixels);
        else Array.Copy(_shadow!.Pixels, output.Pixels, _shadow.Pixels.Length);
        new Canvas(output).Draw(_panelBuffer!, _margin, _margin);

        var p = Math.Clamp(_progress, 0f, 1f);
        if (p < 0.995f)
        {
            var k = (int)(p * 256f);
            var px = output.Pixels;
            for (var i = 0; i < px.Length; i++)
                if (px[i] != 0) px[i] = PixelBuffer.Scale(px[i], k);
        }

        var rise = (int)MathF.Round((1f - p) * (_panel.Id == PanelId.Drawer ? _size.Height * 0.3f : 14f * _scale));
        var bounds = new RectI(_rect.X - _margin, _rect.Y - _margin + rise, output.Width, output.Height);
        if (bounds != _layerBounds)
        {
            _layerBounds = bounds;
            _overlay.SetBounds(bounds);
        }
        _overlay.Present(output);
        _lastPresent = _clock.NowMs;
        UpdateCaret();
    }

    private void UpdateCaret()
    {
        if (_closing || _gone) return;
        if (_panel.CaretRect is { } c) _overlay.SetCaret(new RectI(c.X + _margin, c.Y + _margin + (_layerBounds.Y - (_rect.Y - _margin)), c.Width, c.Height));
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the layer's input

    private void OnPointer(PointerEvent e)
    {
        if (_closing || _gone) return;
        var x = e.X - _margin;
        var y = e.Y - _margin;
        var inside = x >= 0 && y >= 0 && x < _size.Width && y < _size.Height;

        if (e.Kind == PointerKind.Leave)
        {
            if (_inside && !_dragging) TellPanelPointerLeft();
            return;
        }
        if (e.Kind == PointerKind.Down && !inside)
        {
            // a click beside the panel, on its shadow, puts it away as a click anywhere else on the screen would
            _overlay.SetCursor(CursorKind.Arrow);
            if (e.Button is PointerButton.Left or PointerButton.Right) Dismissed?.Invoke();
            return;
        }
        if (!inside && !_dragging)
        {
            if (_inside) TellPanelPointerLeft();
            _overlay.SetCursor(CursorKind.Arrow);
            return;
        }

        _inside = inside;
        if (e.Kind == PointerKind.Down) _dragging = true;
        var forwarded = e with { X = x, Y = y };
        Guard("pointer", () => _panel.Pointer(forwarded));
        if (e.Kind == PointerKind.Up) _dragging = false;
        if (_closing || _gone) return;
        _overlay.SetCursor(_panel.Cursor);
        UpdateCaret();
    }

    private void TellPanelPointerLeft()
    {
        _inside = false;
        Guard("pointer", () => _panel.Pointer(new PointerEvent(PointerKind.Leave, PointerButton.None, -10000, -10000)));
    }

    private void OnKey(KeyEvent e)
    {
        if (_closing || _gone) return;
        Guard("key", () => _panel.Key(e));
        UpdateCaret();
    }

    private void OnText(string text)
    {
        if (_closing || _gone) return;
        Guard("text", () => _panel.Text(text));
        UpdateCaret();
    }

    private void OnComposition(CompositionEvent e)
    {
        if (_closing || _gone) return;
        Guard("composition", () => _panel.Composition(e));
        UpdateCaret();
    }

    private void OnFocusLost()
    {
        if (_closing || _gone) return;
        if (_clock.NowMs - _openedAt < SettleMs)
        {
            if (_refocused++ < MostRefocus) _overlay.Focus();
            return;
        }
        Dismissed?.Invoke();
    }

    private void OnLayerCloseRequested()
    {
        if (!_closing && !_gone) Dismissed?.Invoke();
    }

    private void OnPanelCloseRequested()
    {
        if (!_closing && !_gone) Dismissed?.Invoke();
    }

    private void OnAnnounced(string text) => Announced?.Invoke(text);

    // ------------------------------------------------------------------------------------------------------------------------------- closing

    /// <summary>Puts the panel away: it is told at once (so it writes down what it holds), and its picture fades out.</summary>
    public void Close()
    {
        if (_closing || _gone) return;
        _closing = true;
        Guard("close", _panel.Closed, failQuietly: true);
        UnhookPanel();
        // the fading picture is not something to click
        _overlay.SetInput(OverlayInput.None);
        _tween?.Cancel();
        _tween = _animator.Start(_progress, 0f, 0.12, Easing.InQuad, p => { _progress = p; MarkDirty(); }, Finish);
    }

    private void Finish()
    {
        if (_gone) return;
        _overlay.Hide();
        // not in the middle of a handler of the panel (a button that closes its own panel): a moment later
        _clock.Post(Release);
    }

    /// <summary>Puts the panel away at once and lets everything go (the host is opening another, or the desk is going away).</summary>
    public void Kill()
    {
        if (_gone) return;
        if (!_closing)
        {
            _closing = true;
            Guard("close", _panel.Closed, failQuietly: true);
        }
        Release();
    }

    private void UnhookPanel()
    {
        if (!_hooked) return;
        _hooked = false;
        _panel.Invalidated -= OnInvalidated;
        _panel.CloseRequested -= OnPanelCloseRequested;
        _panel.Announced -= OnAnnounced;
    }

    private void Release()
    {
        if (_gone) return;
        _gone = true;
        _tween?.Cancel();
        UnhookPanel();
        _overlay.Pointer -= OnPointer;
        _overlay.Key -= OnKey;
        _overlay.Text -= OnText;
        _overlay.Composition -= OnComposition;
        _overlay.FocusLost -= OnFocusLost;
        _overlay.CloseRequested -= OnLayerCloseRequested;
        try { _overlay.Hide(); } catch (Exception ex) { _s.Log.Warn("Panels", "hide.failed", ("error", ex.Message)); }
        try { _panel.Dispose(); } catch (Exception ex) { _s.Log.Error("Panels", "dispose.failed", ex, ("panel", _panel.Id.ToString())); }
        try { _overlay.Dispose(); } catch (Exception ex) { _s.Log.Error("Panels", "layer.dispose.failed", ex, ("panel", _panel.Id.ToString())); }
        Finished?.Invoke();
    }

    // ------------------------------------------------------------------------------------------------------------------------------- failures

    /// <summary>
    /// Runs something a panel does. A panel that fails is logged and put away rather than being allowed to bring the desk down (the exception would otherwise go up
    /// into Windows' own message loop).
    /// </summary>
    private bool Guard(string what, Action action, bool failQuietly = false)
    {
        try
        {
            action();
            return true;
        }
        catch (Exception ex)
        {
            _s.Log.Error("Panels", "panel.failed", ex, ("panel", _panel.Id.ToString()), ("while", what));
            if (!failQuietly && !_failed && !_closing)
            {
                _failed = true;
                _clock.Post(() => Dismissed?.Invoke());
            }
            return false;
        }
    }
}
