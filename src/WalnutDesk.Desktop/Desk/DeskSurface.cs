using System.Numerics;
using WalnutDesk.Core.Animation;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Scheduling;
using WalnutDesk.Core.Windows;
using WalnutDesk.Desktop.Paper;
using WalnutDesk.Desktop.Room;
using WalnutDesk.Components.Ui;
using WalnutDesk.Rendering.Drawing;
using WalnutDesk.Rendering.Text;
using WalnutDesk.Settings;

namespace WalnutDesk.Desktop.Desk;

/// <summary>Where the desk is in the stacking order of the screen.</summary>
public enum DeskLevel
{
    /// <summary>Not shown at all: the normal Windows desktop.</summary>
    Hidden,
    /// <summary>Just above the desktop and below every program's windows: the room shows wherever no window covers it.</summary>
    Behind,
    /// <summary>Above everything: the desk is looked at, with its furniture and folded windows, and the programs' windows are out of sight behind it.</summary>
    Forward,
}

public sealed class DeskSurfaceServices
{
    public required IOverlayFactory Overlays { get; init; }
    public required IScheduler Scheduler { get; init; }
    public required Animator Animator { get; init; }
    public required Func<DeskSettings> Settings { get; init; }
    public required Func<PaperStyle> Style { get; init; }
    public required FontLibrary Fonts { get; init; }
    public ILog Log { get; init; } = NullLog.Instance;

    /// <summary>How many pictures a second the graphics quality allows while something moves.</summary>
    public Func<int> MaxFramesPerSecond { get; init; } = () => 60;
}

/// <summary>
/// The desk on one monitor: a layer over the monitor's work area that shows the picture of the room, the folded windows lying on it, and a label for what the pointer is
/// over. It decides what a click on the desk means (a piece of furniture, a folded window, bare desk) and tells the host, which does the rest. It draws only when
/// something changed, and no more often than the graphics quality allows.
/// </summary>
public sealed class DeskSurface : IDisposable
{
    [Flags]
    private enum Dirt { None = 0, Base = 1, Labels = 2, Region = 4 }

    private readonly DeskSurfaceServices _s;
    private readonly IOverlay _overlay;
    private readonly CardPainter _painter;
    private readonly List<double> _presented = new();
    private MonitorInfo _monitor;
    private RoomFrame? _frame;
    private IReadOnlyList<CardInfo> _cards = Array.Empty<CardInfo>();
    private IReadOnlyList<PlacedCard> _placed = Array.Empty<PlacedCard>();
    private PixelBuffer? _base;
    private PixelBuffer? _final;
    private Dirt _dirt = Dirt.Base;
    private RectI _region;
    private bool _flushQueued;
    private double _lastPresent = double.MinValue / 4;
    private DeskLevel _level = DeskLevel.Hidden;
    private bool _disposed;

    // what the pointer and keyboard are doing
    private Vector2 _pointer;
    private bool _pointerIn;
    private DeskTarget _hoverTarget;
    private nint _hoverCard;
    private DeskTarget _pressedTarget;
    private nint _pressedCard;
    private DeskTarget _focusTarget;
    private nint _focusCard;
    private bool _keyboardUsed;
    private IDisposable? _edgeTimer;
    private bool _edgeFired;

    public DeskSurface(DeskSurfaceServices services, MonitorInfo monitor)
    {
        _s = services;
        _monitor = monitor;
        _painter = new CardPainter(() => _s.Fonts.Get(FontRole.SerifBold), () => _s.Fonts.Get(FontRole.Sans));
        _overlay = _s.Overlays.Create(OverlayRole.Desk, "Desk - " + monitor.Name);
        Camera = new CameraRig(_s.Animator, () => Invalidate(Dirt.Base));
        Camera.Fit(SizeOf(monitor));
        _overlay.SetInput(OverlayInput.Opaque);
        _overlay.SetBounds(monitor.WorkArea);
        _overlay.Pointer += OnPointer;
        _overlay.Key += OnKey;
        _overlay.FocusLost += OnFocusLost;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- what others may use

    public MonitorInfo Monitor => _monitor;
    public string Slot => _monitor.Name;
    public RectI Bounds => _monitor.WorkArea;
    public SizeI Size => SizeOf(_monitor);
    public DeskLevel Level => _level;
    public CameraRig Camera { get; }
    public RoomFrame? Frame => _frame;
    public nint OverlayHandle => _overlay.Handle;
    public IReadOnlyList<PlacedCard> Cards => _placed;

    /// <summary>What the pointer is over now (bare desk when it is over nothing, or is not on the desk).</summary>
    public DeskTarget Hover => _hoverTarget;
    public nint HoverCard => _hoverCard;

    /// <summary>What the keyboard has selected (a ring is drawn round it once the keyboard has been used).</summary>
    public DeskTarget Focused => _focusTarget;
    public nint FocusedCard => _focusCard;

    /// <summary>Something on the desk was clicked, or chosen with the keyboard.</summary>
    public event Action<DeskTarget>? Activated;

    /// <summary>A folded window's card was clicked.</summary>
    public event Action<CardInfo>? CardActivated;

    /// <summary>Bare desk was clicked, or Escape pressed, while the desk is forward: the person is done looking at the desk.</summary>
    public event Action? Dismissed;

    /// <summary>The pointer was held against the bottom edge of the desk.</summary>
    public event Action? EdgePulled;

    /// <summary>The desk lost the keyboard while it was forward (another window was chosen).</summary>
    public event Action? Abandoned;

    /// <summary>A picture was put on the screen (for the frame counter and for tests).</summary>
    public int Presents { get; private set; }

    // ------------------------------------------------------------------------------------------------------------------------------- changing it

    public void SetLevel(DeskLevel level)
    {
        if (_disposed || _level == level) return;
        _level = level;
        switch (level)
        {
            case DeskLevel.Hidden:
                Camera.Stop();
                ClearPointer();
                _overlay.Hide();
                break;
            case DeskLevel.Behind:
                _overlay.SetZ(ZPlacement.Bottom);
                _focusTarget = DeskTarget.None;
                _focusCard = 0;
                _keyboardUsed = false;
                _dirt |= Dirt.Base | Dirt.Labels;
                _overlay.Show(activate: false);
                Flush(force: true);
                break;
            case DeskLevel.Forward:
                _overlay.SetZ(ZPlacement.Top);
                _dirt |= Dirt.Base | Dirt.Labels;
                _overlay.Show(activate: true);
                Flush(force: true);
                _overlay.Focus();
                break;
        }
    }

    /// <summary>Gives the desk the keyboard again when it is in front (after a panel is put away, say). Nothing happens when it is not in front.</summary>
    public void Focus()
    {
        if (_disposed || _level != DeskLevel.Forward) return;
        _overlay.Focus();
    }

    /// <summary>Puts the layer in its place in the stacking order again (Explorer restarted, or the screens changed).</summary>
    public void Reassert()
    {
        if (_disposed) return;
        if (_level == DeskLevel.Behind) _overlay.SetZ(ZPlacement.Bottom);
        else if (_level == DeskLevel.Forward) _overlay.SetZ(ZPlacement.Top);
    }

    /// <summary>The monitor moved, changed size, or changed what part of it is free of the taskbar.</summary>
    public void SetMonitor(MonitorInfo monitor)
    {
        if (_disposed) return;
        var resized = SizeOf(monitor) != SizeOf(_monitor);
        _monitor = monitor;
        _overlay.SetBounds(monitor.WorkArea);
        if (resized)
        {
            Camera.Fit(SizeOf(monitor));
            _base = null;
            _final = null;
            RelayCards();
            ClearPointer();
            Invalidate(Dirt.Base | Dirt.Labels);
        }
    }

    /// <summary>The picture of the room to show (a coarse draft, then the real thing).</summary>
    public void SetFrame(RoomFrame frame)
    {
        if (_disposed) return;
        _frame = frame;
        Invalidate(Dirt.Base | Dirt.Labels);
    }

    /// <summary>The console's display was drawn again in this part of the picture (screen pixels).</summary>
    public void ConsoleChanged(RoomFrame frame, RectI area)
    {
        if (_disposed || !ReferenceEquals(frame, _frame)) return;
        if (_level == DeskLevel.Hidden) return;
        if (!Camera.IsAtRest || _base is null || _placed.Any(c => c.Bounds.Inflate(2f).Outer().IntersectsWith(area)))
        {
            Invalidate(Dirt.Base);
            return;
        }
        _region = _dirt.HasFlag(Dirt.Region) ? _region.Union(area) : area;
        Invalidate(Dirt.Region);
    }

    /// <summary>The folded windows to lay on the desk (none when the person has switched the cards off).</summary>
    public void SetCards(IReadOnlyList<CardInfo> cards)
    {
        if (_disposed) return;
        var shown = _s.Settings().Paper.ShowFoldedCards ? cards : Array.Empty<CardInfo>();
        if (shown.SequenceEqual(_cards)) return;
        _cards = shown;
        RelayCards();
        if (_hoverCard != 0 && _placed.All(c => c.Info.Handle != _hoverCard)) _hoverCard = 0;
        if (_focusCard != 0 && _placed.All(c => c.Info.Handle != _focusCard)) { _focusCard = 0; _focusTarget = DeskTarget.None; }
        Invalidate(Dirt.Base | Dirt.Labels);
    }

    /// <summary>The settings or the paper style changed: everything is drawn again.</summary>
    public void Restyle()
    {
        if (_disposed) return;
        RelayCards();
        Invalidate(Dirt.Base | Dirt.Labels);
    }

    /// <summary>Looks at a thing on the desk: the camera moves in towards it (and stays until <see cref="LookAtDesk"/>).</summary>
    public void LookAt(DeskTarget target)
    {
        if (Live is not { } frame || target == DeskTarget.None) return;
        var bounds = DeskTargets.Bounds(frame, target);
        if (bounds.IsEmpty) return;
        Camera.Focus(bounds);
    }

    /// <summary>Looks at the whole desk again.</summary>
    public void LookAtDesk() => Camera.Rest();

    private void RelayCards() => _placed = CardLayout.Place(_cards, Size);

    /// <summary>
    /// The picture, when it was drawn for the size the screen is now. A picture of another size (the screen has just changed) is still stretched over the screen so
    /// that something is shown, but it is never used to find what is under the pointer.
    /// </summary>
    private RoomFrame? Live => _frame is not null && _frame.Screen == Size ? _frame : null;

    private static SizeI SizeOf(MonitorInfo m) => new(Math.Max(1, m.WorkArea.Width), Math.Max(1, m.WorkArea.Height));

    // ------------------------------------------------------------------------------------------------------------------------------- drawing

    private void Invalidate(Dirt dirt)
    {
        if (_disposed) return;
        _dirt |= dirt;
        if (_level == DeskLevel.Hidden || _flushQueued) return;
        _flushQueued = true;
        var gap = 1000 / Math.Max(1, _s.MaxFramesPerSecond());
        var since = _s.Scheduler.NowMs - _lastPresent;
        if (since >= gap) _s.Scheduler.Post(() => Flush(force: false));
        else _s.Scheduler.After(TimeSpan.FromMilliseconds(Math.Max(1, gap - since)), () => Flush(force: false));
    }

    private void Flush(bool force)
    {
        _flushQueued = false;
        if (_disposed || _level == DeskLevel.Hidden) return;
        if (_dirt == Dirt.None && !force) return;
        try
        {
            Compose();
        }
        catch (Exception ex)
        {
            // a failure to draw must never stop the desk: the next change tries again
            _s.Log.Error("Desk", "draw.failed", ex, ("screen", Slot));
        }
    }

    /// <summary>
    /// What is under the pointer may have changed without the pointer moving (the camera moved, a card was unfolded, a new picture arrived): it is looked at again
    /// whenever the desk is drawn, so the label and the hand always match what is shown.
    /// </summary>
    private void Rehover()
    {
        if (!_pointerIn) return;
        var (target, card) = Hit(_pointer);
        if (target == _hoverTarget && card == _hoverCard) return;
        if (card != _hoverCard) _dirt |= Dirt.Base;
        _dirt |= Dirt.Labels;
        _hoverTarget = target;
        _hoverCard = card;
        _overlay.SetCursor(target != DeskTarget.None || card != 0 ? CursorKind.Hand : CursorKind.Arrow);
    }

    private void Compose()
    {
        Rehover();
        var size = Size;
        if (_base is null || _base.Width != size.Width || _base.Height != size.Height)
        {
            _base = new PixelBuffer(size.Width, size.Height);
            _final = null;
            _dirt |= Dirt.Base | Dirt.Labels;
        }

        if (_dirt.HasFlag(Dirt.Base))
        {
            PaintRoom(_base, null);
            PaintCards(_base);
        }
        else if (_dirt.HasFlag(Dirt.Region))
        {
            PaintRoom(_base, _region);
        }
        _dirt = Dirt.None;

        var labels = LabelsNeeded();
        PixelBuffer output = _base;
        if (labels)
        {
            if (_final is null || _final.Width != size.Width || _final.Height != size.Height) _final = new PixelBuffer(size.Width, size.Height);
            Array.Copy(_base.Pixels, _final.Pixels, _base.Pixels.Length);
            PaintLabels(_final);
            output = _final;
        }
        _overlay.Present(output);
        Presents++;
        var now = _s.Scheduler.NowMs;
        _lastPresent = now;
        _presented.Add(now);
        while (_presented.Count > 0 && now - _presented[0] > 1000) _presented.RemoveAt(0);
    }

    private bool LabelsNeeded() =>
        _s.Settings().Performance.ShowFrameRate || (_pointerIn && (_hoverTarget != DeskTarget.None || _hoverCard != 0)) || (_keyboardUsed && (_focusTarget != DeskTarget.None || _focusCard != 0));

    private void PaintRoom(PixelBuffer target, RectI? area)
    {
        if (_frame is null)
        {
            PaintBare(target);
            return;
        }
        var picture = _frame.Image.Picture;
        var sx = picture.Width / (float)Math.Max(1, target.Width);
        var sy = picture.Height / (float)Math.Max(1, target.Height);
        var v = Camera.Visible;
        Resampler.Fill(picture, new RectF(v.X * sx, v.Y * sy, v.Width * sx, v.Height * sy), target, area);
    }

    /// <summary>What the desk looks like before its picture is ready: plain dark wood.</summary>
    private static void PaintBare(PixelBuffer target)
    {
        var w = target.Width;
        var h = target.Height;
        for (var y = 0; y < h; y++)
        {
            var t = y / (float)Math.Max(1, h - 1);
            var r = (byte)(0x3A + (0x6B - 0x3A) * t);
            var g = (byte)(0x24 + (0x4A - 0x24) * t);
            var b = (byte)(0x17 + (0x2E - 0x17) * t);
            var px = 0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | b;
            Array.Fill(target.Pixels, px, y * w, w);
        }
    }

    private void PaintCards(PixelBuffer target)
    {
        if (_placed.Count == 0) return;
        var canvas = new Canvas(target);
        var style = _s.Style();
        var zoom = Camera.Zoom;
        foreach (var card in _placed)
        {
            var centre = Camera.ToScreen(card.Center);
            var w = (int)MathF.Round(card.Width);
            var h = (int)MathF.Round(card.Height);
            var hovered = _pointerIn && card.Info.Handle == _hoverCard;
            var sprite = _painter.Get(card.Info, w, h, style, hovered);
            var m = Matrix3x2.CreateTranslation(-sprite.Width / 2f, -sprite.Height / 2f) * Matrix3x2.CreateScale(zoom) * Matrix3x2.CreateRotation(card.Angle) * Matrix3x2.CreateTranslation(centre);
            canvas.DrawTransformed(sprite, m);
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- labels

    private void PaintLabels(PixelBuffer target)
    {
        var canvas = new Canvas(target);
        var style = _s.Style();
        if (_keyboardUsed) PaintFocusRing(canvas, style);
        if (_pointerIn)
        {
            var text = HoverText();
            if (text.Length > 0) PaintTag(canvas, style, text, _pointer + new Vector2(16f, 20f));
        }
        if (_s.Settings().Performance.ShowFrameRate) PaintFrameRate(canvas, style);
    }

    private string HoverText()
    {
        if (_hoverCard != 0)
        {
            var card = _placed.FirstOrDefault(c => c.Info.Handle == _hoverCard);
            return card.Info is null ? string.Empty : "Unfold: " + (string.IsNullOrWhiteSpace(card.Info.Title) ? "Untitled" : card.Info.Title.Trim());
        }
        return DeskTargets.Label(_hoverTarget);
    }

    private void PaintFocusRing(Canvas canvas, PaperStyle style)
    {
        RectF box;
        if (_focusCard != 0)
        {
            var card = _placed.FirstOrDefault(c => c.Info.Handle == _focusCard);
            box = card.Info is null ? default : ToScreen(card.Bounds);
        }
        else if (_focusTarget != DeskTarget.None && Live is { } frame) box = ToScreen(DeskTargets.Bounds(frame, _focusTarget));
        else return;
        if (box.IsEmpty) return;
        var ring = style.HighContrast ? Rgba.Black : style.Accent;
        canvas.StrokeRoundRect(box.Inflate(4f), 6f, 3.5f, Brush.Solid(Rgba.White.WithAlpha(0.9f)));
        canvas.StrokeRoundRect(box.Inflate(4f), 6f, 2f, Brush.Solid(ring));
    }

    private RectF ToScreen(RectF room)
    {
        if (room.IsEmpty) return room;
        var a = Camera.ToScreen(new Vector2(room.X, room.Y));
        var z = Camera.Zoom;
        return new RectF(a.X, a.Y, room.Width * z, room.Height * z);
    }

    private void PaintTag(Canvas canvas, PaperStyle style, string text, Vector2 at)
    {
        var font = _s.Fonts.Get(FontRole.SansBold);
        var size = Math.Clamp(Size.Height / 62f, 12f, 20f);
        var maxWidth = Math.Min(Size.Width * 0.5f, size * 28f);
        var shown = TextRenderer.Fit(font, size, text, maxWidth);
        var w = TextRenderer.Measure(font, size, shown) + size * 1.4f;
        var h = size * 1.9f;
        var x = Math.Clamp(at.X, 4f, Math.Max(4f, Size.Width - w - 4f));
        var y = Math.Clamp(at.Y, 4f, Math.Max(4f, Size.Height - h - 4f));
        var box = new RectF(x, y, w, h);
        if (!style.HighContrast) canvas.DropShadow(box, 4f, 0f, 2f, 7f, new Rgba(0, 0, 0, 0.45f));
        canvas.FillRoundRect(box, 4f, Brush.Solid(style.HighContrast ? Rgba.White : style.Front));
        canvas.StrokeRoundRect(box.Inflate(-0.5f), 4f, style.HighContrast ? 2f : 1f, Brush.Solid(style.HighContrast ? Rgba.Black : style.Edge));
        TextRenderer.DrawCentered(canvas, shown, font, size, box, Brush.Solid(style.Ink));
    }

    private void PaintFrameRate(Canvas canvas, PaperStyle style)
    {
        var fps = _presented.Count;
        var detail = _frame is null ? "no room yet" : _frame.FromCache ? "room from disk" : _frame.IsDraft ? "draft room" : $"room drawn in {_frame.RenderTime.TotalSeconds:0.0} s";
        PaintTag(canvas, style, $"{fps} pictures in the last second - {detail}", new Vector2(10f, 10f));
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the pointer

    private (DeskTarget Target, nint Card) Hit(Vector2 screenPoint)
    {
        var room = Camera.ToRoom(screenPoint);
        if (CardLayout.At(_placed, room) is { } card) return (DeskTarget.None, card.Info.Handle);
        return (RoomHits.At(Live, room), 0);
    }

    private void OnPointer(PointerEvent e)
    {
        if (_disposed || _level == DeskLevel.Hidden) return;
        var at = new Vector2(e.X, e.Y);
        switch (e.Kind)
        {
            case PointerKind.Move:
                _pointer = at;
                _pointerIn = true;
                var (target, card) = Hit(at);
                SetHover(target, card);
                WatchEdge(e.Y);
                if (LabelsNeeded() && (_hoverTarget != DeskTarget.None || _hoverCard != 0)) Invalidate(Dirt.Labels);
                break;
            case PointerKind.Leave:
                ClearPointer();
                break;
            case PointerKind.Down when e.Button == PointerButton.Left:
                (_pressedTarget, _pressedCard) = Hit(at);
                break;
            case PointerKind.Up when e.Button == PointerButton.Left:
                {
                    var (t, c) = Hit(at);
                    var pressedT = _pressedTarget;
                    var pressedC = _pressedCard;
                    _pressedTarget = DeskTarget.None;
                    _pressedCard = 0;
                    if (c != 0 && c == pressedC)
                    {
                        var info = _placed.First(p => p.Info.Handle == c).Info;
                        CardActivated?.Invoke(info);
                    }
                    else if (c == 0 && pressedC == 0 && t != DeskTarget.None && t == pressedT) Activated?.Invoke(t);
                    else if (c == 0 && pressedC == 0 && t == DeskTarget.None && pressedT == DeskTarget.None && _level == DeskLevel.Forward) Dismissed?.Invoke();
                    break;
                }
        }
    }

    private void SetHover(DeskTarget target, nint card)
    {
        _overlay.SetCursor(target != DeskTarget.None || card != 0 ? CursorKind.Hand : CursorKind.Arrow);
        if (target == _hoverTarget && card == _hoverCard) return;
        var cardChanged = card != _hoverCard;
        _hoverTarget = target;
        _hoverCard = card;
        Invalidate(cardChanged ? Dirt.Base | Dirt.Labels : Dirt.Labels);
    }

    private void ClearPointer()
    {
        var changed = _pointerIn || _hoverTarget != DeskTarget.None || _hoverCard != 0;
        var cardChanged = _hoverCard != 0;
        _pointerIn = false;
        _hoverTarget = DeskTarget.None;
        _hoverCard = 0;
        _pressedTarget = DeskTarget.None;
        _pressedCard = 0;
        _edgeTimer?.Dispose();
        _edgeTimer = null;
        _edgeFired = false;
        if (changed && _level != DeskLevel.Hidden) Invalidate(cardChanged ? Dirt.Base | Dirt.Labels : Dirt.Labels);
    }

    /// <summary>Holding the pointer against the bottom edge of the desk pulls the drawer out, when the person has chosen that.</summary>
    private void WatchEdge(int y)
    {
        var atEdge = y >= Size.Height - 2 && _s.Settings().Drawer.OpenOnScreenEdge;
        if (!atEdge)
        {
            _edgeTimer?.Dispose();
            _edgeTimer = null;
            _edgeFired = false;
            return;
        }
        if (_edgeTimer is not null || _edgeFired) return;
        _edgeTimer = _s.Scheduler.After(TimeSpan.FromMilliseconds(350), () =>
        {
            _edgeTimer = null;
            if (_disposed || _level == DeskLevel.Hidden) return;
            _edgeFired = true;
            EdgePulled?.Invoke();
        });
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the keyboard

    private IReadOnlyList<(DeskTarget Target, nint Card)> KeyOrder()
    {
        var order = new List<(DeskTarget, nint)>();
        if (Live is { } frame)
            foreach (var t in DeskTargets.TabOrder)
                if (!DeskTargets.Bounds(frame, t).IsEmpty) order.Add((t, 0));
        foreach (var c in _placed) order.Add((DeskTarget.None, c.Info.Handle));
        return order;
    }

    private void OnKey(KeyEvent e)
    {
        if (_disposed || !e.Down || _level != DeskLevel.Forward) return;
        switch (e.VirtualKey)
        {
            case Keys.Escape:
                Dismissed?.Invoke();
                break;
            case Keys.Tab:
                MoveFocus(Keys.Shifted(e) ? -1 : 1);
                break;
            case Keys.Right or Keys.Down:
                MoveFocus(1);
                break;
            case Keys.Left or Keys.Up:
                MoveFocus(-1);
                break;
            case Keys.Enter or Keys.Space:
                if (_focusCard != 0)
                {
                    var card = _placed.FirstOrDefault(c => c.Info.Handle == _focusCard);
                    if (card.Info is not null) CardActivated?.Invoke(card.Info);
                }
                else if (_focusTarget != DeskTarget.None) Activated?.Invoke(_focusTarget);
                break;
        }
    }

    private void MoveFocus(int step)
    {
        _keyboardUsed = true;
        var order = KeyOrder();
        if (order.Count == 0)
        {
            _focusTarget = DeskTarget.None;
            _focusCard = 0;
        }
        else
        {
            var at = -1;
            for (var i = 0; i < order.Count; i++)
                if (order[i].Target == _focusTarget && order[i].Card == _focusCard && (_focusTarget != DeskTarget.None || _focusCard != 0)) at = i;
            var next = at < 0 ? (step >= 0 ? 0 : order.Count - 1) : (at + step + order.Count) % order.Count;
            (_focusTarget, _focusCard) = order[next];
        }
        Invalidate(Dirt.Labels);
    }

    private void OnFocusLost()
    {
        if (_disposed) return;
        if (_level == DeskLevel.Forward) Abandoned?.Invoke();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _edgeTimer?.Dispose();
        Camera.Stop();
        _overlay.Pointer -= OnPointer;
        _overlay.Key -= OnKey;
        _overlay.FocusLost -= OnFocusLost;
        _overlay.Dispose();
    }
}
