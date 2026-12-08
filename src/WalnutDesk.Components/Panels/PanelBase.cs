using System.Numerics;
using WalnutDesk.Components.Furniture;
using WalnutDesk.Components.Ui;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.Windows;
using WalnutDesk.Rendering.Drawing;
using WalnutDesk.Rendering.Stage;
using WalnutDesk.Rendering.Stage.Furniture;

namespace WalnutDesk.Components.Panels;

/// <summary>
/// What every panel shares: the widgets and the input handling, the title and Close button, a line that says what just happened (and tells a screen reader), a paper
/// background, the blinking caret, and following the theme when the person changes contrast or text size. A panel only has to place its own widgets.
/// </summary>
public abstract class PanelBase : IDeskPanel
{
    private IDisposable? _blink;
    private bool _disposed;
    private SizeI _size = new(1, 1);
    private Tone _statusTone = Tone.Soft;

    protected PanelBase(PanelServices services, PanelId id, string title)
    {
        Services = services;
        Id = id;
        Title = title;
        Ui = new UiContext(services.Themes.Current, services.Clipboard, services.Scheduler, services.Animator);
        Surface = new Box { Bounds = new RectF(0, 0, 1, 1), TakesPointer = true };
        Content = new Box { Bounds = new RectF(0, 0, 1, 1), KeyHandler = e => HandleKey(e), TextHandler = t => HandleText(t) };
        Sheet = new ConfirmSheet();
        Surface.Add(Content);
        Surface.Add(Sheet);
        Root = new UiRoot(Ui, Surface) { CancelAction = RequestClose };
        Root.PaintRequested += () => Invalidated?.Invoke();
        Root.Announced += text => Announced?.Invoke(text);

        TitleLabel = Content.Add(new Label(title) { Font = LabelFont.SerifBold, SizeDp = 22f, Name = title });
        CloseButton = Content.Add(new Button(string.Empty, Glyph.Close, ButtonStyle.Flat) { Name = "Close " + title, Hint = "Escape" });
        CloseButton.Clicked += RequestClose;
        StatusLabel = Content.Add(new Label { SizeDp = 13f, Tone = Tone.Soft, Name = "Status" });
        services.Themes.Changed += OnThemeChanged;
        if (services.Furniture is { } studio) studio.Ready += OnFurnitureReady;
    }

    public PanelId Id { get; }
    public string Title { get; }

    protected PanelServices Services { get; }
    protected UiContext Ui { get; }
    protected UiRoot Root { get; }
    /// <summary>The whole panel (what the pointer lands on).</summary>
    protected Box Surface { get; }
    /// <summary>Everything except the confirmation sheet: the panel's widgets go here.</summary>
    protected Box Content { get; }
    protected ConfirmSheet Sheet { get; }
    protected Label TitleLabel { get; }
    protected Button CloseButton { get; }
    protected Label StatusLabel { get; }
    /// <summary>How the status line is coloured now (for tests: a warning on dark wood must be readable).</summary>
    internal Tone StatusTone => StatusLabel.Tone;
    protected Theme Theme => Ui.Theme;
    protected SizeI Size => _size;
    protected RectF Area => new(0, 0, _size.Width, _size.Height);
    protected float Px(float dp) => Ui.Px(dp);
    /// <summary>Whether the title and Close button are on dark wood (drawer, shelf) or on paper.</summary>
    protected bool HeaderOnDark { get; set; }

    public event Action? Invalidated;
    public event Action? CloseRequested;
    public event Action<string>? Announced;

    public CursorKind Cursor => Root.Cursor;
    public RectI? CaretRect => Root.CaretRect;
    public bool IsAnimating => Root.IsAnimating;
    public bool IsOpen { get; private set; }

    /// <summary>True while this panel's picture is a 3D drawing that carries its own shadow (see <see cref="IDeskPanel.DrawsOwnShadow"/>).</summary>
    public bool DrawsOwnShadow { get; private set; }

    public abstract SizeI PreferredSize(float scale, SizeI available);

    /// <summary>Puts the panel's widgets in place for <see cref="Size"/> and the current scale. Called from <see cref="Resize"/> and whenever the theme changes.</summary>
    protected abstract void Layout();

    /// <summary>A key nothing on the panel used: the panel's own shortcuts. Return true when it was used.</summary>
    protected virtual bool HandleKey(KeyEvent e) => false;

    /// <summary>Text typed while nothing that takes text had the keyboard. Return true when it was used.</summary>
    protected virtual bool HandleText(string text) => false;

    protected virtual void OnOpening() { }

    /// <summary>Reads what the panel shows when it opens and lays itself out for it, without the rest of opening (see <see cref="IDeskPanel.Prepare"/>).</summary>
    protected virtual void OnPrepare() { }
    protected virtual void OnClosed() { }
    protected virtual void OnDispose() { }

    /// <summary>The panel's background: a sheet of paper by default. Wood and felt panels paint their own.</summary>
    protected virtual void PaintBackdrop(Canvas canvas)
    {
        var t = Theme;
        var shape = Area;
        var radius = Px(12f);
        if (t.HighContrast)
        {
            canvas.FillRoundRect(shape, radius, Ui.Brush(t.Paper));
            StrokeShape(canvas, shape, radius, 2f, t.Ink);
            return;
        }
        var top = Rgba.Lerp(t.Paper, Rgba.White, 0.25f);
        var brush = Brush.Linear(new Vector2(0, shape.Y), new Vector2(0, shape.Bottom), (0f, top), (0.08f, t.Paper), (1f, t.PaperShade));
        canvas.FillRoundRect(shape, radius, brush);
        StrokeShape(canvas, shape, radius, 1f, t.Rule);
    }

    private void StrokeShape(Canvas canvas, RectF shape, float radius, float widthDp, Rgba color) => Ui.StrokeRound(canvas, shape, radius / Ui.Scale, widthDp, color);

    // ------------------------------------------------------------------------------------------------------------------------------- the shared header and status line

    /// <summary>Places the title, the Close button and the status line, and returns the area left for the panel's own widgets.</summary>
    protected RectF LayoutFrame(RectF inner, bool statusLine = true)
    {
        var rows = Math.Max(Px(36f), Ui.LineHeight(Theme.SerifBold, 22f));
        var button = Math.Max(Px(34f), rows);
        var head = new RectF(inner.X, inner.Y, inner.Width, rows);
        CloseButton.Style = HeaderOnDark ? ButtonStyle.OnDark : ButtonStyle.Flat;
        CloseButton.Bounds = new RectF(head.Right - button, head.Y + (head.Height - button) / 2f, button, button);
        TitleLabel.Bounds = new RectF(head.X, head.Y, Math.Max(1f, head.Width - button - Px(8f)), head.Height);
        TitleLabel.Tone = HeaderOnDark ? Tone.OnDark : Tone.Ink;
        StatusLabel.Visible = statusLine;
        var statusH = statusLine ? Math.Max(Px(22f), Ui.LineHeight(Theme.Sans, 13f)) : 0f;
        StatusLabel.Bounds = new RectF(inner.X, inner.Bottom - statusH, inner.Width, statusH);
        StatusLabel.Tone = ToneOnPanel(_statusTone);
        var top = head.Bottom + Px(8f);
        var bottom = inner.Bottom - statusH - (statusLine ? Px(6f) : 0f);
        return RectF.FromLtrb(inner.X, top, inner.Right, Math.Max(top, bottom));
    }

    /// <summary>The colour a status message needs on this panel: on dark wood or metal the ordinary tones are swapped for ones that can be read there.</summary>
    private Tone ToneOnPanel(Tone tone) => HeaderOnDark ? tone switch { Tone.Soft => Tone.OnDark, Tone.Danger => Tone.DangerOnDark, _ => tone } : tone;

    /// <summary>Shows what just happened in the status line and says it to a screen reader.</summary>
    protected void Say(string text, Tone tone = Tone.Soft)
    {
        _statusTone = tone;
        StatusLabel.Text = text;
        StatusLabel.Tone = ToneOnPanel(tone);
        StatusLabel.Name = text.Length > 0 ? text : "Status";
        StatusLabel.Invalidate();
        if (text.Length > 0) Announced?.Invoke(text);
    }

    /// <summary>Says something to a screen reader without changing what the status line shows (moving through a grid of days, say).</summary>
    protected void Announce(string text)
    {
        if (text.Length > 0) Announced?.Invoke(text);
    }

    /// <summary>How wide a button wants to be to show its glyph and its whole text.</summary>
    protected float WantedWidth(Button b)
    {
        var glyph = b.Glyph == Glyph.None ? 0f : Ui.FontPx(b.SizeDp) * 1.25f + (b.Text.Length == 0 ? 0f : Px(6f));
        return Math.Max(Px(34f), (b.Text.Length == 0 ? 0f : Ui.TextWidth(Theme.FontFor(b.Font), b.SizeDp, b.Text)) + glyph + Px(24f));
    }

    /// <summary>Asks "are you sure?" on a slip of paper over the panel.</summary>
    protected void Ask(string title, string message, string confirmText, bool dangerous, Action onConfirm)
    {
        Sheet.Place(Area);
        Sheet.Ask(Content, title, message, confirmText, dangerous, onConfirm);
        Announced?.Invoke(title + ". " + message);
    }

    protected void RequestClose() => CloseRequested?.Invoke();

    /// <summary>
    /// Starts a program from the Start Menu and says in words how it went. Returns true when it started (and the panel has been asked to close, if that was wanted).
    /// </summary>
    protected bool StartProgram(Core.Apps.AppEntry app, bool closeWhenStarted)
    {
        var result = Services.Actions.Launch(app);
        switch (result.Outcome)
        {
            case LaunchOutcome.Started:
                Services.Actions.Sound(DeskSound.Click);
                Say("Started " + app.Name + ".");
                if (closeWhenStarted) RequestClose();
                return true;
            case LaunchOutcome.NotFound:
                Say(app.Name + " could not be found. It may have been moved or removed.", Tone.Danger);
                return false;
            case LaunchOutcome.Refused:
                Say("Windows would not start " + app.Name + (string.IsNullOrWhiteSpace(result.Detail) ? "." : ": " + result.Detail), Tone.Danger);
                return false;
            default:
                Say(app.Name + " did not start" + (string.IsNullOrWhiteSpace(result.Detail) ? "." : ": " + result.Detail), Tone.Danger);
                return false;
        }
    }

    /// <summary>
    /// Clamps a preferred size (in dp) to the room there is (in pixels), keeping a margin to the screen's edges. <paramref name="grow"/> is how much larger writing
    /// asks the panel to be (1 = not at all): it enlarges the panel but not the margin, which belongs to the screen's scale alone.
    /// </summary>
    protected static SizeI FitTo(float scale, SizeI available, float widthDp, float heightDp, float minWidthDp = 360f, float minHeightDp = 300f, float grow = 1f)
    {
        var maxW = Math.Max(1, available.Width - (int)(48 * scale));
        var maxH = Math.Max(1, available.Height - (int)(48 * scale));
        var w = (int)Math.Round(widthDp * scale * grow);
        var h = (int)Math.Round(heightDp * scale * grow);
        w = Math.Min(w, maxW);
        h = Math.Min(h, maxH);
        // when the screen is small, shrink below the usual minimum rather than not fit at all
        return new SizeI(Math.Max(Math.Min((int)(minWidthDp * scale * grow), maxW), w), Math.Max(Math.Min((int)(minHeightDp * scale * grow), maxH), h));
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the panel contract

    public void Resize(SizeI size, float scale)
    {
        _size = new SizeI(Math.Max(1, size.Width), Math.Max(1, size.Height));
        Ui.Scale = Math.Clamp(scale, 0.5f, 6f);
        Surface.Bounds = Area;
        Content.Bounds = Area;
        Sheet.Place(Area);
        Layout();
        KeepSheetOnTop();
        Root.RequestPaint();
    }

    private void KeepSheetOnTop()
    {
        if (Sheet.IsOpen || Surface.Children[^1] == Sheet) return;
        Surface.Remove(Sheet);
        Surface.Add(Sheet);
    }

    public void Paint(PixelBuffer target)
    {
        target.Clear();
        var canvas = new Canvas(target);
        _shotShown = false;
        PaintBackdrop(canvas);
        DrawsOwnShadow = _shotShown;
        Root.Paint(canvas);
        // the glass and gleams that lie over the controls (the scope's glass, the sheen on a bezel) are drawn after them
        PaintOverlay(canvas);
    }

    private bool _shotShown;

    /// <summary>
    /// The 3D drawing of the furniture this panel stands on, if it is ready (otherwise null, and it is started: the panel then paints its flat drawing, and paints again
    /// when <see cref="FurnitureStudio.Ready"/> says the picture has come). <paramref name="key"/> must name everything the picture depends on.
    /// </summary>
    protected FurnitureShot? Furniture(string key, Func<StageScene> build)
    {
        if (Theme.HighContrast || Services.Furniture is not { } studio) return null;
        return studio.Get(Id.ToString(), Size.Width + "x" + Size.Height + "@" + Ui.Scale.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "|" + key, build);
    }

    /// <summary>The wood the person chose for the room (Settings, Appearance), for furniture made of wood to be made of: the flat drawings of the panels use the same.</summary>
    protected WoodFinish RoomWood()
    {
        var room = Services.Settings.Current.Room;
        return new WoodFinish(room.Seed, (float)room.WoodTone, (float)room.Grain);
    }

    /// <summary>Lays a furniture picture over the panel's whole area and notes that the panel now carries its own shadow.</summary>
    protected void ShowShot(Canvas canvas, FurnitureShot shot)
    {
        canvas.Draw(shot.Picture, 0, 0);
        _shotShown = true;
    }

    /// <summary>Drawn over the widgets (glass, reflections). Nothing by default.</summary>
    protected virtual void PaintOverlay(Canvas canvas) { }

    private void OnFurnitureReady()
    {
        if (_disposed) return;
        Root.RequestPaint();
    }

    public bool Pointer(PointerEvent e) => Root.Pointer(e);
    public bool Key(KeyEvent e) => Root.Key(e);
    public bool Text(string text) => Root.Text(text);
    public bool Composition(CompositionEvent e) => Root.Composition(e);
    public IReadOnlyList<AccessibleNode> Accessible() => Root.Accessible();

    public void Prepare()
    {
        if (_disposed || IsOpen) return;
        OnPrepare();
    }

    public void Opening()
    {
        if (_disposed) return;
        IsOpen = true;
        _blink?.Dispose();
        _blink = Services.Scheduler.Every(TimeSpan.FromMilliseconds(265), BlinkTick);
        OnOpening();
        Root.RequestPaint();
    }

    public void Closed()
    {
        IsOpen = false;
        _blink?.Dispose();
        _blink = null;
        Sheet.Dismiss();
        OnClosed();
    }

    private void BlinkTick()
    {
        var changed = false;
        foreach (var w in Root.Root.Descendants())
            if (w is TextBox box && box.Visible && box.BlinkChanged(Ui.NowMs)) changed = true;
        if (changed) Root.RequestPaint();
    }

    private void OnThemeChanged()
    {
        if (_disposed) return;
        Ui.Theme = Services.Themes.Current;
        if (_size.Width > 1) { Layout(); KeepSheetOnTop(); }
        Root.RequestPaint();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Services.Themes.Changed -= OnThemeChanged;
        if (Services.Furniture is { } studio) studio.Ready -= OnFurnitureReady;
        _blink?.Dispose();
        OnDispose();
    }
}
