using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Windows;
using WalnutDesk.Rendering.Drawing;

namespace WalnutDesk.Components.Ui;

/// <summary>
/// A small slip of paper laid over a panel asking "are you sure?". While it is open it covers the panel, takes every click, and keeps the keyboard to itself: Enter or
/// Space press the button that has the keyboard (Cancel at first), Escape cancels. Used before the machine is locked, signed out, restarted or shut down.
/// </summary>
public sealed class ConfirmSheet : Widget
{
    private readonly Label _title = new() { Font = LabelFont.SerifBold, SizeDp = 18f };
    private readonly Label _message = new() { Wrap = true, SizeDp = 14f, Tone = Tone.Ink };
    private readonly Button _cancel = new("Cancel");
    private readonly Button _confirm = new("OK", style: ButtonStyle.Primary);
    private Action? _onConfirm;
    private Widget? _covered;
    private Widget? _returnFocus;
    private RectF _card;

    public ConfirmSheet()
    {
        Visible = false;
        Add(_title);
        Add(_message);
        Add(_cancel);
        Add(_confirm);
        _cancel.Clicked += () => Close(false);
        _confirm.Clicked += () => Close(true);
    }

    public bool IsOpen => Visible;
    protected override bool Hittable => true;
    public override string Role => "dialog";
    protected override string DefaultName => _title.Text;

    /// <summary>Raised after the sheet was answered (true for the confirming button).</summary>
    public event Action<bool>? Answered;

    /// <summary>Gives the sheet the area it covers (the whole panel). Call it whenever the panel is resized.</summary>
    public void Place(RectF area)
    {
        Bounds = area;
        if (Visible && Root is { } root) Arrange(root.Ui);
    }

    /// <summary>Lays the sheet over the panel. <paramref name="covered"/> is the widget under it, which is put out of reach of the keyboard while the sheet is up.</summary>
    public void Ask(Widget covered, string title, string message, string confirmText, bool dangerous, Action onConfirm)
    {
        if (Root is null) return;
        _covered = covered;
        _returnFocus = Root.Focused is { } f && f.IsWithin(covered) ? f : null;
        _covered.Enabled = false;
        _title.Text = title;
        _message.Text = message;
        _confirm.Text = confirmText;
        _confirm.Style = dangerous ? ButtonStyle.Danger : ButtonStyle.Primary;
        _onConfirm = onConfirm;
        Visible = true;
        Arrange(Root.Ui);
        Root.Focus(_cancel);
        Invalidate();
    }

    /// <summary>Puts the sheet away without answering (the panel is being closed, say).</summary>
    public void Dismiss()
    {
        if (!Visible) return;
        Visible = false;
        _onConfirm = null;
        _returnFocus = null;
        if (_covered is { } c) c.Enabled = true;
        _covered = null;
        Invalidate();
    }

    private void Close(bool confirmed)
    {
        var action = confirmed ? _onConfirm : null;
        var covered = _covered;
        var back = _returnFocus;
        Dismiss();
        // the keyboard goes back to what had it when the question was asked (the key that was pressed), or to the first thing on the panel
        if (covered is not null)
            Root?.Focus(back is { Focusable: true, Enabled: true, Visible: true } ? back : covered.Descendants().FirstOrDefault(w => w.Focusable && w.Enabled && w.Visible) ?? covered, announce: false);
        Answered?.Invoke(confirmed);
        action?.Invoke();
    }

    private void Arrange(UiContext ui)
    {
        var width = Math.Min(Bounds.Width - ui.Px(32f), ui.Px(420f));
        var inner = width - ui.Px(40f);
        var titleH = ui.LineHeight(ui.Theme.SerifBold, _title.SizeDp);
        var messageH = _message.HeightFor(ui, inner);
        var buttonH = Math.Max(ui.Px(36f), ui.LineHeight(ui.Theme.Sans, 14f) + ui.Px(14f));
        var height = ui.Px(20f) + titleH + ui.Px(10f) + messageH + ui.Px(20f) + buttonH + ui.Px(20f);
        _card = new RectF(Bounds.X + (Bounds.Width - width) / 2f, Bounds.Y + (Bounds.Height - height) / 2f, width, height);
        var y = _card.Y + ui.Px(20f);
        var x = _card.X + ui.Px(20f);
        _title.Bounds = new RectF(x, y, inner, titleH);
        y += titleH + ui.Px(10f);
        _message.Bounds = new RectF(x, y, inner, messageH);
        y += messageH + ui.Px(20f);
        var bw = Math.Min(ui.Px(130f), (inner - ui.Px(10f)) / 2f);
        _confirm.Bounds = new RectF(x + inner - bw, y, bw, buttonH);
        _cancel.Bounds = new RectF(x + inner - bw * 2f - ui.Px(10f), y, bw, buttonH);
    }

    public override bool OnPointer(PointerEvent e, UiContext ui) => true;

    public override bool OnKey(KeyEvent e, UiContext ui)
    {
        if (e.VirtualKey == Keys.Escape)
        {
            if (e.Down) Close(false);
            return true;
        }
        // nothing underneath hears the keyboard while the question is up
        return e.VirtualKey is not (Keys.Tab or Keys.Enter or Keys.Space);
    }

    protected override void PaintSelf(Canvas canvas, UiContext ui)
    {
        var t = ui.Theme;
        canvas.FillRect(Bounds, ui.Brush(t.Shadow), t.HighContrast ? 0.85f : 0.55f);
        canvas.DropShadow(_card, ui.Px(10f), 0f, ui.Px(6f), ui.Px(18f), t.Shadow.WithAlpha(0.5f));
        ui.FillRound(canvas, _card, 10f, t.Paper);
        ui.StrokeRound(canvas, _card, 10f, t.HighContrast ? 2f : 1f, t.HighContrast ? t.Ink : t.Rule);
    }
}
