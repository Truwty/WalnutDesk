using System.Numerics;
using System.Text;
using WalnutDesk.Core.Animation;
using WalnutDesk.Core.Data;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Scheduling;
using WalnutDesk.Core.Windows;
using WalnutDesk.Desktop.Paper;
using WalnutDesk.Rendering.Drawing;
using WalnutDesk.Rendering.Text;

namespace WalnutDesk.Desktop.Desk;

public sealed class LetterSlipServices
{
    public required IOverlayFactory Overlays { get; init; }
    public required IScheduler Scheduler { get; init; }
    public required Animator Animator { get; init; }
    public required Func<PaperStyle> Style { get; init; }
    public required FontLibrary Fonts { get; init; }

    /// <summary>The person's text-size setting (1 is normal): the slip grows with it.</summary>
    public Func<float> TextScale { get; init; } = () => 1f;

    public Func<IReadOnlyList<MonitorInfo>> Monitors { get; init; } = () => Array.Empty<MonitorInfo>();

    /// <summary>The screen to put the slip on (the one the person is working on); null puts it on the main screen.</summary>
    public Func<MonitorInfo?>? Where { get; init; }

    public ILog Log { get; init; } = NullLog.Instance;

    /// <summary>How long a slip stays when the pointer is not on it.</summary>
    public TimeSpan Stay { get; init; } = TimeSpan.FromSeconds(7);
}

/// <summary>
/// The small slip of paper that comes up in the lower right corner of the screen when a new letter reaches the post box (if the person has left that on). It is the
/// desk's own piece of paper, drawn by the desk: it is not a Windows notification and says nothing about any other program. It never takes the keyboard, it stays a few
/// seconds and fades, it waits while the pointer is on it, a click opens the post box, the cross (or a right click) puts it away, and a second letter arriving while it
/// is up replaces it and is counted ("and 2 more letters"). Where it is not drawn, the pointer goes to whatever is beneath it.
/// </summary>
public sealed class LetterSlips : IDisposable
{
    private const double FadeInSeconds = 0.18;
    private const double FadeOutSeconds = 0.35;
    private static readonly TimeSpan AfterLeaving = TimeSpan.FromMilliseconds(2500);

    private readonly LetterSlipServices _s;
    private IOverlay? _overlay;
    private PixelBuffer? _sprite;
    private RectI _bounds;
    private RectI _close;
    private Letter? _letter;
    private int _more;
    private float _opacity;
    private Tween? _tween;
    private IDisposable? _timer;
    private bool _fading;
    private bool _pointerOn;
    private bool _closeHot;
    private bool _pressedClose;
    private bool _pressedBody;
    private bool _disposed;

    public LetterSlips(LetterSlipServices services) => _s = services;

    /// <summary>The letter the slip shows now, or null when no slip is up.</summary>
    public Letter? Current => _letter;

    /// <summary>How many letters arrived while this slip was up, besides the one it shows.</summary>
    public int More => _more;

    public bool IsShowing => _letter is not null && _overlay is { IsDisposed: false, IsVisible: true };

    /// <summary>Where the slip is on the screen (empty when there is none).</summary>
    public RectI Bounds => IsShowing ? _bounds : RectI.Empty;

    /// <summary>The cross that puts the slip away, in the slip's own coordinates.</summary>
    public RectI CloseArea => _close;

    /// <summary>How solid the slip is now: 0 is invisible, 1 is fully drawn.</summary>
    public float Opacity => _opacity;

    /// <summary>The slip was clicked (not its cross): the host opens the post box.</summary>
    public event Action<Letter>? Clicked;

    // ------------------------------------------------------------------------------------------------------------------------------- coming and going

    /// <summary>Puts a slip up for a letter (or replaces the one that is up).</summary>
    public void Show(Letter letter)
    {
        if (_disposed) return;
        try
        {
            if (Choose() is not { } monitor) return;

            var live = _letter is not null && _overlay is { IsDisposed: false, IsVisible: true } && !_fading;
            _more = live ? _more + 1 : 0;
            _letter = letter;
            _tween?.Cancel();
            _fading = false;
            _pressedClose = false;
            _pressedBody = false;

            var overlay = EnsureOverlay();
            Compose(monitor);
            overlay.SetBounds(_bounds);
            if (!overlay.IsVisible) _opacity = 0f;
            Present();
            overlay.SetZ(ZPlacement.Top);
            if (!overlay.IsVisible) overlay.Show(activate: false);

            if (_opacity < 0.999f)
                _tween = _s.Animator.Start(_opacity, 1f, FadeInSeconds, Easing.OutQuad, v => { _opacity = v; Present(); });
            ArmTimer(_s.Stay);
        }
        catch (Exception ex)
        {
            _s.Log.Warn("Slips", "show.failed", ("error", ex.Message));
        }
    }

    /// <summary>Puts the slip away at once.</summary>
    public void Dismiss()
    {
        if (_disposed) return;
        _timer?.Dispose();
        _timer = null;
        _tween?.Cancel();
        Remove();
    }

    /// <summary>The screens, the settings or the paper changed: the slip is drawn again where it is, or put away when there is no screen.</summary>
    public void Restyle()
    {
        if (_disposed || !IsShowing || _letter is null) return;
        try
        {
            if (Choose() is not { } monitor)
            {
                Dismiss();
                return;
            }
            Compose(monitor);
            _overlay!.SetBounds(_bounds);
            Present();
        }
        catch (Exception ex)
        {
            _s.Log.Warn("Slips", "restyle.failed", ("error", ex.Message));
        }
    }

    private void ArmTimer(TimeSpan wait)
    {
        _timer?.Dispose();
        _timer = _s.Scheduler.After(wait, BeginFade);
    }

    private void BeginFade()
    {
        _timer = null;
        if (_disposed || _letter is null || _pointerOn || _fading) return;
        _fading = true;
        _tween?.Cancel();
        _tween = _s.Animator.Start(_opacity, 0f, FadeOutSeconds, Easing.InQuad, v => { _opacity = v; Present(); }, () =>
        {
            if (_fading) Remove();
        });
    }

    private void Remove()
    {
        _fading = false;
        _pointerOn = false;
        _closeHot = false;
        _pressedClose = false;
        _pressedBody = false;
        _letter = null;
        _more = 0;
        _opacity = 0f;
        _sprite = null;
        _close = RectI.Empty;
        if (_overlay is { IsDisposed: false } overlay) overlay.Hide();
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the pointer

    private void OnPointer(PointerEvent e)
    {
        if (_disposed || _letter is null) return;
        var inClose = _close.Inflate(3).Contains(e.X, e.Y);
        switch (e.Kind)
        {
            case PointerKind.Move:
                Hover(true, inClose);
                break;
            case PointerKind.Leave:
                Hover(false, false);
                break;
            case PointerKind.Down when e.Button == PointerButton.Left:
                _pressedClose = inClose;
                _pressedBody = !inClose;
                break;
            case PointerKind.Down when e.Button == PointerButton.Right:
                Dismiss();
                break;
            case PointerKind.Up when e.Button == PointerButton.Left:
            {
                var wasClose = _pressedClose;
                var wasBody = _pressedBody;
                _pressedClose = false;
                _pressedBody = false;
                if (wasClose && inClose) Dismiss();
                else if (wasBody && !inClose)
                {
                    var letter = _letter;
                    Dismiss();
                    if (letter is not null) Clicked?.Invoke(letter);
                }
                break;
            }
        }
    }

    private void Hover(bool on, bool closeHot)
    {
        var came = on && !_pointerOn;
        var left = !on && _pointerOn;
        var changed = closeHot != _closeHot;
        _pointerOn = on;
        _closeHot = closeHot;

        if (came)
        {
            // while the pointer is on the slip it stays, and one that was fading comes back
            _timer?.Dispose();
            _timer = null;
            if (_fading)
            {
                _tween?.Cancel();
                _fading = false;
                _tween = _s.Animator.Start(_opacity, 1f, 0.12, Easing.OutQuad, v => { _opacity = v; Present(); });
            }
        }
        if (left) ArmTimer(AfterLeaving);

        if (_overlay is { IsDisposed: false } overlay) overlay.SetCursor(on ? CursorKind.Hand : CursorKind.Arrow);
        if (changed && Choose() is { } monitor && _letter is not null)
        {
            Compose(monitor);
            Present();
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- putting it on the screen

    private IOverlay EnsureOverlay()
    {
        if (_overlay is { IsDisposed: false } existing) return existing;
        var overlay = _s.Overlays.Create(OverlayRole.Toast, "Letter slip");
        overlay.SetInput(OverlayInput.Drawn);
        overlay.Pointer += OnPointer;
        _overlay = overlay;
        return overlay;
    }

    private MonitorInfo? Choose()
    {
        var monitors = _s.Monitors();
        if (monitors.Count == 0) return null;
        if (_s.Where?.Invoke() is { } wanted && monitors.FirstOrDefault(m => m.Handle == wanted.Handle) is { } found) return found;
        return monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors[0];
    }

    private void Present()
    {
        if (_overlay is not { IsDisposed: false } overlay || _sprite is null) return;
        if (overlay.Bounds.Width != _sprite.Width || overlay.Bounds.Height != _sprite.Height) return;
        if (_opacity >= 0.999f)
        {
            overlay.Present(_sprite);
            return;
        }
        var frame = new PixelBuffer(_sprite.Width, _sprite.Height);
        frame.Composite(_sprite, 0, 0, _opacity);
        overlay.Present(frame);
    }

    /// <summary>Draws the slip for the letter and works out where it goes: the lower right corner of the work area, clear of the taskbar.</summary>
    private void Compose(MonitorInfo monitor)
    {
        var scale = PanelPlacement.ScaleFor(monitor.Dpi) * Math.Clamp(_s.TextScale(), 0.8f, 2.5f);
        var work = monitor.WorkArea;
        var gap = (int)MathF.Round(20f * scale);
        var margin = Math.Max(8, (int)MathF.Round(14f * scale));
        var width = Math.Clamp((int)MathF.Round(340f * scale), 120, Math.Max(120, work.Width - gap * 2));

        var (picture, close) = Paint(_letter!, _more, _closeHot, scale, width, margin, _s.Style());
        _sprite = picture;
        _close = close;

        var paperHeight = picture.Height - margin * 2;
        var x = work.Right - gap - width - margin;
        var y = work.Bottom - gap - paperHeight - margin;
        _bounds = new RectI(Math.Max(work.X, x), Math.Max(work.Y, y), picture.Width, picture.Height);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the picture

    private (PixelBuffer Picture, RectI Close) Paint(Letter letter, int more, bool closeHot, float s, int width, int margin, PaperStyle st)
    {
        var serifBold = _s.Fonts.Get(FontRole.SerifBold);
        var italic = _s.Fonts.Get(FontRole.SerifItalic);
        var sans = _s.Fonts.Get(FontRole.Sans);

        var pad = 14f * s;
        var tab = Math.Max(4f, 5f * s);
        var closeSize = 22f * s;
        var textLeft = tab + pad;
        var fullWidth = Math.Max(20f, width - textLeft - pad);
        var headWidth = Math.Max(20f, fullWidth - closeSize * 0.8f);

        var sourceSize = 10f * s;
        var titleSize = 15f * s;
        var bodySize = 12.5f * s;
        var moreSize = 11f * s;

        var source = Fit(sans, sourceSize, SourceLine(letter), headWidth, sourceSize * 0.12f);
        var title = TextRenderer.Fit(serifBold, titleSize, string.IsNullOrWhiteSpace(letter.Title) ? "A letter" : Flatten(letter.Title, 160), headWidth);
        var bodyText = string.IsNullOrWhiteSpace(letter.Body) ? string.Empty : Flatten(letter.Body, 300);
        var body = bodyText.Length == 0 ? Array.Empty<string>() : CardPainter.TwoLines(bodyText, sans, bodySize, fullWidth).Split('\n');
        var moreText = more switch { <= 0 => string.Empty, 1 => "and 1 more letter in the post box", _ => $"and {more} more letters in the post box" };
        if (moreText.Length > 0) moreText = TextRenderer.Fit(italic, moreSize, moreText, fullWidth);

        var lhSource = TextRenderer.LineHeight(sans, sourceSize);
        var lhTitle = TextRenderer.LineHeight(serifBold, titleSize);
        var lhBody = TextRenderer.LineHeight(sans, bodySize) * 1.08f;
        var lhMore = TextRenderer.LineHeight(italic, moreSize);
        var height = pad + lhSource + 3f * s + lhTitle
                     + (body.Length > 0 ? 4f * s + body.Length * lhBody : 0f)
                     + (moreText.Length > 0 ? 6f * s + lhMore : 0f)
                     + pad;
        var paperHeight = (int)MathF.Ceiling(height);

        var picture = new PixelBuffer(width + margin * 2, paperHeight + margin * 2);
        var canvas = new Canvas(picture);
        var rect = new RectF(margin, margin, width, paperHeight);
        var radius = Math.Max(3f, 5f * s);

        if (!st.HighContrast && st.Shadow > 0.01f)
        {
            var offset = rect.Height * 0.05f;
            canvas.DropShadow(rect, radius, st.ShadowDir.X * offset, st.ShadowDir.Y * offset, rect.Height * 0.09f, new Rgba(0, 0, 0, Math.Min(0.85f, 0.55f * st.Shadow)));
        }

        // a coloured tab down the left edge says what kind of letter it is; the paper is laid over the rest
        canvas.FillRoundRect(rect, radius, Brush.Solid(TabColor(letter.Kind, st)));
        var paper = new RectF(rect.X + tab, rect.Y, rect.Width - tab, rect.Height);
        canvas.FillRoundRect(paper, radius, Brush.Solid(st.Front));
        canvas.FillRect(new RectF(paper.X, paper.Y, radius + 1f, paper.Height), Brush.Solid(st.Front));
        canvas.StrokeRoundRect(rect.Inflate(-0.5f), radius, st.HighContrast ? 2f : 1f, Brush.Solid(st.HighContrast ? st.Ink : st.Edge));

        var x = rect.X + textLeft;
        var y = rect.Y + pad;
        TextRenderer.Draw(canvas, source, sans, sourceSize, x, y + TextRenderer.Ascent(sans, sourceSize), Brush.Solid(st.InkMuted), TextAlign.Left, 1f, sourceSize * 0.12f);
        y += lhSource + 3f * s;
        TextRenderer.Draw(canvas, title, serifBold, titleSize, x, y + TextRenderer.Ascent(serifBold, titleSize), Brush.Solid(st.Ink));
        y += lhTitle;
        if (body.Length > 0)
        {
            y += 4f * s;
            foreach (var line in body)
            {
                TextRenderer.Draw(canvas, line, sans, bodySize, x, y + TextRenderer.Ascent(sans, bodySize), Brush.Solid(st.Ink));
                y += lhBody;
            }
        }
        if (moreText.Length > 0)
        {
            y += 6f * s;
            TextRenderer.Draw(canvas, moreText, italic, moreSize, x, y + TextRenderer.Ascent(italic, moreSize), Brush.Solid(st.InkMuted));
        }

        // the cross in the top right corner
        var size = (int)MathF.Round(closeSize);
        var close = new RectI((int)MathF.Round(rect.Right - pad * 0.45f) - size, (int)MathF.Round(rect.Y + pad * 0.45f), size, size);
        var centre = new Vector2(close.X + close.Width / 2f, close.Y + close.Height / 2f);
        if (closeHot) canvas.FillCircle(centre.X, centre.Y, closeSize / 2f, Brush.Solid(st.Ink.WithAlpha(0.12f)));
        var arm = closeSize * 0.17f;
        var stroke = Math.Max(1.2f, 1.4f * s);
        var ink = Brush.Solid(closeHot ? st.Ink : st.InkMuted);
        canvas.Line(centre.X - arm, centre.Y - arm, centre.X + arm, centre.Y + arm, stroke, ink, LineCap.Round);
        canvas.Line(centre.X - arm, centre.Y + arm, centre.X + arm, centre.Y - arm, stroke, ink, LineCap.Round);

        return (picture, close);
    }

    private static string SourceLine(Letter letter)
    {
        var source = string.IsNullOrWhiteSpace(letter.Source) ? "POST BOX" : Flatten(letter.Source, 40).ToUpperInvariant();
        return letter.Count > 1 ? $"{source}  -  {letter.Count} TIMES" : source;
    }

    private static string Fit(Font font, float size, string text, float width, float spacing) =>
        TextRenderer.Measure(font, size, text, spacing) <= width ? text : TextRenderer.Fit(font, size, text, width);

    private static Rgba TabColor(LetterKind kind, PaperStyle st) => kind switch
    {
        LetterKind.Error => st.Accent,
        LetterKind.Warning => st.HighContrast ? st.Accent : Rgba.FromHex(0xC98A1B),
        _ => st.HighContrast ? st.Ink : Rgba.FromHex(0x8A6F3E),
    };

    /// <summary>One line of plain text: every run of white space (including new lines) becomes one space, and what is too long is cut.</summary>
    internal static string Flatten(string text, int most)
    {
        var sb = new StringBuilder(Math.Min(text.Length, most));
        var space = false;
        foreach (var ch in text)
        {
            if (char.IsWhiteSpace(ch) || char.IsControl(ch))
            {
                space = sb.Length > 0;
                continue;
            }
            if (space) { sb.Append(' '); space = false; }
            sb.Append(ch);
            if (sb.Length >= most) break;
        }
        return sb.ToString();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer?.Dispose();
        _timer = null;
        _tween?.Cancel();
        if (_overlay is not null)
        {
            _overlay.Pointer -= OnPointer;
            try { _overlay.Dispose(); }
            catch (Exception ex) { _s.Log.Warn("Slips", "dispose.failed", ("error", ex.Message)); }
        }
        _overlay = null;
        _sprite = null;
        _letter = null;
        _more = 0;
    }
}
