using System.Globalization;
using WalnutDesk.Components.Ui;
using WalnutDesk.Core.Data;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.Windows;
using WalnutDesk.Rendering.Drawing;
using WalnutDesk.Rendering.Text;
using WalnutDesk.Settings;

namespace WalnutDesk.Components.Panels;

/// <summary>
/// The memo pad: a stack of pages of plain text on a pale yellow pad. What is typed goes into the pad store as it is typed; the store writes it to disk a moment later
/// (and at once when the pad is put away), and the pad says whether what is on screen has been written. Pages are kept in a list at the side (when there is room), and
/// can be turned with the arrows or Ctrl+PageUp and Ctrl+PageDown, even while typing.
/// </summary>
public sealed class MemoPanel : PanelBase
{
    private static readonly Rgba PadColour = Rgba.FromHex(0xFBF3C4);

    private readonly TextBox _editor = new(multiline: true, maxLength: MemoStore.MaxLength)
    {
        Name = "Memo text",
        Font = LabelFont.Serif,
        LineSpacing = 1.5f,
        PaddingDp = 14f,
        Placeholder = "Write here. What you write is kept as you type.",
    };
    private readonly ListBox _pages = new() { Name = "Memo pages", RowHeightDp = 48f };
    private readonly Label _pagesHeading = new("Pages") { Font = LabelFont.SerifBold, SizeDp = 16f, Tone = Tone.Soft };
    private readonly Button _previous = new(string.Empty, Glyph.ChevronLeft) { Name = "Previous page" };
    private readonly Button _next = new(string.Empty, Glyph.ChevronRight) { Name = "Next page" };
    private readonly Label _pageLabel = new() { SizeDp = 14f, Align = TextAlign.Center, Font = LabelFont.SansBold };
    private readonly Button _new = new("New page", Glyph.Plus) { Hint = "Ctrl+N" };
    private readonly Button _delete = new("Delete page", Glyph.Trash);
    private readonly Button _copy = new("Copy all", Glyph.Page);
    private readonly Label _count = new() { SizeDp = 12f, Tone = Tone.Soft };
    private readonly Label _saved = new() { SizeDp = 12f, Tone = Tone.Soft, Align = TextAlign.Right };

    private IDisposable? _savedTimer;
    private bool _subscribed;
    private bool _syncing;
    private string _shownId = string.Empty;
    private string _savedText = string.Empty;
    private double _lastChangeMs;
    private bool _writeFailing;

    public MemoPanel(PanelServices services) : base(services, PanelId.Memo, "Memo Pad")
    {
        foreach (var w in new Widget[] { _previous, _pageLabel, _next, _new, _delete, _copy, _pagesHeading, _pages, _editor, _count, _saved }) Content.Add(w);
        Content.Add(CloseButton);       // moved to the end: the Tab key goes through the pad's own controls first

        _pages.NameOf = i => i >= 0 && i < Memo.Pages.Count ? MemoStore.TitleOf(Memo.Pages[i]) : string.Empty;
        _pages.PaintRow = PaintPageRow;
        _pages.SelectionChanged += i => { if (!_syncing && i >= 0) Memo.Select(i); };
        _pages.Activated += _ => Root.Focus(_editor, announce: false);
        _previous.Clicked += () => Turn(-1);
        _next.Clicked += () => Turn(+1);
        _new.Clicked += NewPage;
        _delete.Clicked += DeletePage;
        _copy.Clicked += CopyAll;
        _editor.TextChanged += OnEditorChanged;
        _editor.KeyFilter = PageKeys;
    }

    private MemoStore Memo => Services.Memo;

    /// <summary>The size of the writing on the pad, in dp (for tests: it follows the setting).</summary>
    internal float EditorSizeDp => _editor.SizeDp;

    public override SizeI PreferredSize(float scale, SizeI available)
    {
        var grow = Math.Max(1f, MathF.Sqrt(Theme.TextScale));
        return FitTo(scale, available, 940f, 640f, 520f, 420f, grow);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- life

    protected override void OnOpening()
    {
        if (!_subscribed)
        {
            _subscribed = true;
            Memo.Changed += OnMemoChanged;
            Services.Settings.Changed += OnSettings;
        }
        ApplySettings();
        _shownId = string.Empty;
        LoadCurrent();
        RefreshPages();
        UpdateLabels();
        _savedTimer?.Dispose();
        _savedTimer = Services.Scheduler.Every(TimeSpan.FromMilliseconds(500), UpdateSavedLabel);
        Root.Focus(_editor, announce: false);
        Say(string.Empty);
    }

    protected override void OnClosed()
    {
        if (_subscribed)
        {
            _subscribed = false;
            Memo.Changed -= OnMemoChanged;
            Services.Settings.Changed -= OnSettings;
        }
        _savedTimer?.Dispose();
        _savedTimer = null;
        Memo.Flush();               // putting the pad away writes it, however recently it was typed on
    }

    protected override void OnDispose() => OnClosed();

    private void OnSettings(DeskSettings before, DeskSettings after)
    {
        if (before.Time.MemoFontSize != after.Time.MemoFontSize || before.Time.MemoAutosaveSeconds != after.Time.MemoAutosaveSeconds || before.Time.Clock != after.Time.Clock)
        {
            ApplySettings();
            _pages.Invalidate();
            if (Size.Width > 1) Layout();
        }
    }

    private void ApplySettings()
    {
        var t = Services.Settings.Current.Time;
        _editor.SizeDp = Math.Clamp(t.MemoFontSize, 10, 48);
        Memo.SaveDelay = TimeSpan.FromSeconds(Math.Clamp(t.MemoAutosaveSeconds, 1, 60));
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the text and the pages

    private void LoadCurrent()
    {
        var page = Memo.Current;
        _shownId = page.Id;
        _syncing = true;
        try
        {
            _editor.Text = page.Text;
            _editor.Editor.SetCaret(_editor.Text.Length);
        }
        finally { _syncing = false; }
    }

    private void OnEditorChanged()
    {
        if (_syncing) return;
        Memo.SetText(_editor.Text);      // raises Changed, which refreshes the counts and the list
    }

    /// <summary>The pad changed: by typing here, or from somewhere else (another page chosen, the text replaced).</summary>
    private void OnMemoChanged()
    {
        _lastChangeMs = Ui.NowMs;
        if (Memo.Current.Id != _shownId) LoadCurrent();
        else if (Memo.Current.Text != _editor.Text)
        {
            _syncing = true;
            try { _editor.Text = Memo.Current.Text; }
            finally { _syncing = false; }
        }
        RefreshPages();
        UpdateLabels();
        Root.RequestPaint();
    }

    private void RefreshPages()
    {
        _syncing = true;
        try
        {
            _pages.Count = Memo.Pages.Count;
            _pages.Select(Memo.CurrentIndex, notify: false);
        }
        finally { _syncing = false; }
        _pages.Invalidate();
    }

    private void UpdateLabels()
    {
        var n = Memo.Pages.Count;
        var i = Memo.CurrentIndex;
        _pageLabel.Text = $"Page {i + 1} of {n}";
        _previous.Enabled = i > 0;
        _next.Enabled = i < n - 1;
        var text = Memo.Current.Text;
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        var chars = new StringInfo(text).LengthInTextElements;
        _count.Text = $"{words} {(words == 1 ? "word" : "words")}, {chars} {(chars == 1 ? "character" : "characters")}";
        UpdateSavedLabel();
    }

    private void UpdateSavedLabel()
    {
        string text;
        var tone = Tone.Soft;
        var failing = false;
        if (!Memo.HasUnsavedChanges) text = "Saved";
        else if (Ui.NowMs - _lastChangeMs > Memo.SaveDelay.TotalMilliseconds + 4000)
        {
            // the pad should have been written by now: the disk is refusing it. It is kept in memory and tried again, and the person is told rather than left to think it is safe
            text = "Not saved yet - trying again";
            tone = Tone.Danger;
            failing = true;
        }
        else text = "Saving...";
        if (text == _savedText) return;
        _savedText = text;
        _saved.Text = text;
        _saved.Tone = tone;
        _saved.Name = "Pad " + text.ToLowerInvariant();
        _saved.Invalidate();
        if (failing) Say("The pad could not be written to disk. It is kept and tried again.", Tone.Danger);
        else if (_writeFailing) Say("The memo pad is saved again.");
        _writeFailing = failing;
    }

    private void PaintPageRow(Canvas canvas, UiContext ui, int index, RectF row, bool selected, bool hovered)
    {
        if (index < 0 || index >= Memo.Pages.Count) return;
        var t = ui.Theme;
        var page = Memo.Pages[index];
        var text = Lay.Inset(row, ui.Px(14f), ui.Px(7f));       // the list has already drawn the row's background (selected, hovered)
        var half = text.Height / 2f;
        ui.DrawText(canvas, (index + 1) + ". " + MemoStore.TitleOf(page), selected ? t.SansBold : t.Sans, 13f, new RectF(text.X, text.Y, text.Width, half), t.Ink, TextAlign.Left, VAlign.Middle, true);
        ui.DrawText(canvas, WhenChanged(page.Modified), t.Sans, 11f, new RectF(text.X, text.Y + half, text.Width, half), t.InkSoft, TextAlign.Left, VAlign.Middle, true);
    }

    private string WhenChanged(DateTimeOffset when)
    {
        var now = Services.Now();
        var local = when.LocalDateTime;
        var clock = Services.Settings.Current.Time.Clock;
        return local.Date == now.Date ? "Today " + ClockText.Format(local, clock, Services.Culture) : local.ToString("d MMM yyyy", Services.Culture);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- what the person does

    private void Turn(int by)
    {
        var to = Math.Clamp(Memo.CurrentIndex + by, 0, Memo.Pages.Count - 1);
        if (to == Memo.CurrentIndex) return;
        Memo.Select(to);
        Services.Actions.Sound(DeskSound.Paper);
        Say($"Page {to + 1} of {Memo.Pages.Count}.");
        Root.Focus(_editor, announce: false);
    }

    private void NewPage()
    {
        if (!Memo.AddPage())
        {
            Say($"The pad is full ({MemoStore.MaxPages} pages). Delete a page first.", Tone.Danger);
            return;
        }
        Services.Actions.Sound(DeskSound.Paper);
        Say($"New page: page {Memo.CurrentIndex + 1} of {Memo.Pages.Count}.");
        Root.Focus(_editor, announce: false);
    }

    private void DeletePage()
    {
        var index = Memo.CurrentIndex;
        var id = Memo.Current.Id;
        void Remove()
        {
            var at = Memo.Pages.ToList().FindIndex(p => p.Id == id);
            if (at < 0) return;
            var only = Memo.Pages.Count == 1;
            Memo.DeletePage(at);
            Services.Actions.Sound(DeskSound.Paper);
            Say(only ? "The page was cleared (the pad always keeps one page)." : "Page deleted.");
            Root.Focus(_editor, announce: false);
        }

        if (Memo.Current.Text.Trim().Length == 0) { Remove(); return; }
        Ask("Delete this page?", "The page and everything written on it will be removed. This cannot be undone.", "Delete page", true, Remove);
    }

    private void CopyAll()
    {
        var text = Memo.Current.Text;
        if (text.Length == 0) Say("The page is empty.");
        else if (Services.Clipboard.SetText(text)) Say("Copied the whole page.");
        else Say("Windows would not let the text be copied.", Tone.Danger);
        Root.Focus(_editor, announce: false);          // back to the writing, as after every other button on the pad
    }

    /// <summary>Ctrl+PageUp and Ctrl+PageDown turn the page even while typing (the editor would otherwise use them to move the caret).</summary>
    private bool PageKeys(KeyEvent e)
    {
        if (!Keys.Ctrl(e) || Keys.Alt(e) || e.VirtualKey is not (Keys.PageUp or Keys.PageDown)) return false;
        if (e.Down) Turn(e.VirtualKey == Keys.PageUp ? -1 : +1);
        return true;
    }

    protected override bool HandleKey(KeyEvent e)
    {
        if (!e.Down) return false;
        if (Keys.Ctrl(e) && !Keys.Alt(e))
        {
            switch (e.VirtualKey)
            {
                case Keys.N: NewPage(); return true;
                case Keys.PageUp: Turn(-1); return true;
                case Keys.PageDown: Turn(+1); return true;
            }
        }
        return false;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- layout

    protected override void Layout()
    {
        var body = LayoutFrame(Lay.Inset(Area, Px(18f)));
        var gap = Px(10f);
        var buttonH = Math.Max(Px(36f), Ui.LineHeight(Theme.Sans, 14f) + Px(14f));
        var wide = body.Width >= Px(640f);
        _pagesHeading.Visible = _pages.Visible = wide;

        var main = body;
        if (wide)
        {
            var side = Math.Min(Px(240f), body.Width * 0.28f);
            var headingH = Math.Max(Px(24f), Ui.LineHeight(Theme.SerifBold, 16f));
            _pagesHeading.Bounds = new RectF(body.X, body.Y, side, headingH);
            _pages.Bounds = new RectF(body.X, body.Y + headingH + gap / 2f, side, Math.Max(1f, body.Height - headingH - gap / 2f));
            main = RectF.FromLtrb(body.X + side + gap * 1.5f, body.Y, body.Right, body.Bottom);
        }

        float Wide(Button b) => Math.Max(buttonH, Ui.TextWidth(Theme.Sans, b.SizeDp, b.Text) + Px(52f));
        var navW = Px(110f);
        var needed = buttonH * 2f + navW + gap * 2f + Wide(_new) + Wide(_delete) + Wide(_copy) + gap * 3f;
        var twoRows = needed > main.Width;
        var rowH = buttonH;
        var x = main.X;
        _previous.Bounds = new RectF(x, main.Y, buttonH, rowH);
        x += buttonH + gap / 2f;
        _pageLabel.Bounds = new RectF(x, main.Y, navW, rowH);
        x += navW + gap / 2f;
        _next.Bounds = new RectF(x, main.Y, buttonH, rowH);
        x += buttonH + gap;
        var y = main.Y;
        if (twoRows) { x = main.X; y += rowH + gap / 2f; }
        foreach (var b in new[] { _new, _delete, _copy })
        {
            var w = Math.Min(Wide(b), Math.Max(buttonH, main.Right - x));
            b.Bounds = new RectF(x, y, w, rowH);
            x += w + gap / 2f;
        }
        var top = y + rowH + gap;
        var footerH = Math.Max(Px(22f), Ui.LineHeight(Theme.Sans, 12f));
        _editor.Bounds = RectF.FromLtrb(main.X, top, main.Right, Math.Max(top + Px(60f), main.Bottom - footerH - gap / 2f));
        var footer = new RectF(main.X, _editor.Bounds.Bottom + gap / 2f, main.Width, footerH);
        // the longest thing the right-hand label ever says has to fit, however large the text is
        var savedW = Math.Min(footer.Width * 0.6f, Math.Max(footer.Width * 0.3f, Ui.TextWidth(Theme.Sans, 12f, "Not saved yet - trying again") + Px(8f)));
        _saved.Bounds = new RectF(footer.Right - savedW, footer.Y, savedW, footer.Height);
        _count.Bounds = new RectF(footer.X, footer.Y, Math.Max(1f, footer.Width - savedW - Px(8f)), footer.Height);
        _editor.Background = Theme.HighContrast ? null : PadColour;
    }
}
