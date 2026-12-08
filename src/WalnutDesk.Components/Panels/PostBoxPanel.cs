using System.Globalization;
using System.Numerics;
using WalnutDesk.Components.Ui;
using WalnutDesk.Core.Data;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.Windows;
using WalnutDesk.Rendering.Drawing;
using WalnutDesk.Rendering.Stage.Furniture;
using WalnutDesk.Rendering.Text;

namespace WalnutDesk.Components.Panels;

/// <summary>
/// The post box: the letters the desk itself has written (a reminder that is due, a shortcut it could not take, graphics it had to reduce). A list of letters on one side
/// and the chosen letter on the other. Choosing a letter reads it, so it is marked read; it can be put back as unread, dismissed, or all dismissed (after asking).
/// It says plainly what it is not: it does not show other programs' Windows notifications, because Windows does not let an ordinary program read them.
/// </summary>
public sealed class PostBoxPanel : PanelBase
{
    private readonly Label _summary = new() { SizeDp = 13f, Tone = Tone.OnDark };
    private readonly Label _off = new()
    {
        Wrap = true, SizeDp = 13f, Tone = Tone.DangerOnDark, MaxLines = 2,
        Text = "The post box is switched off in Settings. New letters are not kept.",
    };
    private readonly Button _openSettings = new("Open Settings", Glyph.Gear);
    private readonly Label _emptyTitle = new("The post box is empty") { Font = LabelFont.SerifBold, SizeDp = 20f, Align = TextAlign.Center };
    private readonly Label _empty = new()
    {
        Wrap = true, SizeDp = 14f, Tone = Tone.Soft, Align = TextAlign.Center,
        Text = "The desk puts its own messages here: a reminder that is due, a shortcut it could not take, a warning about the graphics.\n\n" +
               "It cannot show other programs' notifications. Windows does not let a desktop program read them, so those stay where Windows shows them.",
    };
    private readonly ListBox _list = new() { Name = "Letters", RowHeightDp = 62f };
    private readonly Label _choose = new("Choose a letter to read it.") { Wrap = true, SizeDp = 14f, Tone = Tone.Soft, Align = TextAlign.Center };
    private readonly Label _title = new() { Font = LabelFont.SerifBold, SizeDp = 20f, Wrap = true, MaxLines = 3 };
    private readonly Label _meta = new() { SizeDp = 13f, Tone = Tone.Soft, Wrap = true, MaxLines = 2 };
    private readonly Label _when = new() { SizeDp = 13f, Tone = Tone.Soft, Wrap = true, MaxLines = 2 };
    private readonly TextBox _text = new(multiline: true, maxLength: PostBox.BodyLength)
    {
        Name = "Letter text", ReadOnly = true, SizeDp = 14f, Placeholder = "This letter has no text beyond its title.",
    };
    private readonly Button _back = new(string.Empty, Glyph.ChevronLeft) { Name = "Back to the list of letters" };
    private readonly Button _toggle = new("Mark unread", Glyph.Letter);
    private readonly Button _dismiss = new("Dismiss", Glyph.Trash) { Hint = "Delete" };
    private readonly Button _markAll = new("Mark all read", Glyph.Check);
    private readonly Button _dismissAll = new("Dismiss all", Glyph.Trash);

    private RectF _box, _lid, _opening, _sheet, _flap, _plate;
    private PostBoxPlan? _plan;
    private List<Letter> _letters = new();
    private string? _selectedId;
    private string? _shownId;
    private int _lastIndex;
    private bool _syncing;
    private bool _refreshing;
    private bool _subscribed;
    private bool _letterShown;
    private bool _compact;
    private bool _offWanted;
    private IDisposable? _clockTimer;

    public PostBoxPanel(PanelServices services) : base(services, PanelId.Post, "Post Box")
    {
        HeaderOnDark = true;
        foreach (var w in new Widget[] { _summary, _off, _openSettings, _emptyTitle, _empty, _list, _choose, _title, _meta, _when, _back, _text, _toggle, _dismiss, _markAll, _dismissAll }) Content.Add(w);
        Content.Add(CloseButton);       // the Tab key goes through the box's own controls first

        _list.NameOf = RowName;
        _list.PaintRow = PaintLetter;
        _list.SelectionChanged += OnListSelection;
        _list.Activated += _ => Root.Focus(_text, announce: false);
        _list.ExtraKey = (e, _) =>
        {
            if (e.VirtualKey != Keys.Delete || Keys.Ctrl(e) || Keys.Alt(e)) return false;
            DismissSelected();
            return true;
        };
        _back.Clicked += BackToList;
        _toggle.Clicked += ToggleRead;
        _dismiss.Clicked += DismissSelected;
        _markAll.Clicked += MarkAllRead;
        _dismissAll.Clicked += AskDismissAll;
        _openSettings.Clicked += () => Services.Actions.Open(PanelId.Settings);
    }

    private PostBox Post => Services.Post;

    public override SizeI PreferredSize(float scale, SizeI available)
    {
        var grow = Math.Max(1f, MathF.Sqrt(Theme.TextScale));
        return FitTo(scale, available, 900f, 600f, 500f, 400f, grow);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- life

    protected override void OnOpening()
    {
        if (!_subscribed)
        {
            _subscribed = true;
            Post.Changed += OnPostChanged;
            Post.Arrived += OnArrived;
            Services.Settings.Changed += OnSettings;
        }
        _selectedId = null;          // opening the box reads nothing: a letter is read when it is chosen
        _shownId = null;
        _letters = Post.Letters.ToList();
        Refresh();
        Root.Focus(_list.Visible ? _list : CloseButton, announce: false);
        _clockTimer?.Dispose();
        _clockTimer = Services.Scheduler.Every(TimeSpan.FromSeconds(30), Refresh);         // "3 minutes ago" goes on being true
        Say(string.Empty);
    }

    protected override void OnClosed()
    {
        if (_subscribed)
        {
            _subscribed = false;
            Post.Changed -= OnPostChanged;
            Post.Arrived -= OnArrived;
            Services.Settings.Changed -= OnSettings;
        }
        _clockTimer?.Dispose();
        _clockTimer = null;
    }

    protected override void OnDispose() => OnClosed();

    private void OnSettings(WalnutDesk.Settings.DeskSettings before, WalnutDesk.Settings.DeskSettings after)
    {
        if (before.Post.Enabled != after.Post.Enabled || before.Time.Clock != after.Time.Clock) Refresh();
    }

    private void OnArrived(Letter letter)
    {
        Say("New letter: " + letter.Title + ".");
        if (letter.Id == _selectedId) Post.MarkRead(letter.Id);        // it is on the page in front of the person: it is being read
    }

    private void OnPostChanged()
    {
        if (_refreshing) return;
        _letters = Post.Letters.ToList();
        if (_selectedId is not null && _letters.All(l => l.Id != _selectedId))
        {
            // the letter being read is gone (dismissed here or elsewhere): the one that took its place is shown, or nothing when the box is empty
            _selectedId = _letters.Count == 0 ? null : _letters[Math.Min(_lastIndex, _letters.Count - 1)].Id;
            if (_selectedId is not null)
            {
                _refreshing = true;
                try { Post.MarkRead(_selectedId); }
                finally { _refreshing = false; }
                _letters = Post.Letters.ToList();
            }
        }
        Refresh();
    }

    // ------------------------------------------------------------------------------------------------------------------------------- showing it

    private Letter? Selected => _selectedId is null ? null : _letters.FirstOrDefault(l => l.Id == _selectedId);

    private DateTimeOffset Now => new(Services.Now());

    private string Ago(Letter l) => ClockText.Ago(l.Time, Now, Services.Culture);

    private string FullTime(Letter l)
    {
        var local = l.Time.LocalDateTime;
        return local.ToString("ddd d MMM yyyy", Services.Culture) + ", " + ClockText.Format(local, Services.Settings.Current.Time.Clock, Services.Culture);
    }

    private static string KindWord(Letter l) => l.Kind switch { LetterKind.Warning => "Warning", LetterKind.Error => "Error", _ => string.Empty };

    private string RowName(int i)
    {
        if (i < 0 || i >= _letters.Count) return string.Empty;
        var l = _letters[i];
        var parts = new List<string>();
        if (!l.Read) parts.Add("Unread");
        if (KindWord(l).Length > 0) parts.Add(KindWord(l));
        parts.Add(l.Title);
        parts.Add(Ago(l));
        if (l.Count > 1) parts.Add(l.Count + " times");
        return string.Join(". ", parts);
    }

    private void Refresh()
    {
        var index = _selectedId is null ? -1 : _letters.FindIndex(l => l.Id == _selectedId);
        if (index >= 0) _lastIndex = index;
        _syncing = true;
        try
        {
            _list.Count = _letters.Count;
            if (index >= 0) _list.Select(index, notify: false);
            else _list.ClearSelection(notify: false);
        }
        finally { _syncing = false; }

        var letter = index >= 0 ? _letters[index] : null;
        var none = _letters.Count == 0;
        _letterShown = letter is not null;
        _list.Visible = !none;
        _empty.Visible = _emptyTitle.Visible = none;
        _choose.Visible = !none && letter is null;
        _title.Visible = _meta.Visible = _when.Visible = _text.Visible = _toggle.Visible = _dismiss.Visible = letter is not null;
        var on = Services.Settings.Current.Post.Enabled;
        _offWanted = !on;

        if (letter is not null)
        {
            _title.Text = letter.Title;
            _title.Name = (KindWord(letter).Length > 0 ? KindWord(letter) + ": " : string.Empty) + letter.Title;
            var kind = KindWord(letter);
            _meta.Text = (kind.Length > 0 ? kind + " from " : "From ") + letter.Source + ", " + Ago(letter) + ".";
            _when.Text = letter.Count > 1
                ? $"This happened {letter.Count} times. The latest, {FullTime(letter)}, is shown."
                : "Arrived " + FullTime(letter) + ".";
            if (_shownId != letter.Id || _text.Text != letter.Body)
            {
                _text.Text = letter.Body;
                _text.ShowFromStart();
            }
            _shownId = letter.Id;
            _toggle.Text = letter.Read ? "Mark unread" : "Mark read";
            _toggle.Glyph = letter.Read ? Glyph.Letter : Glyph.Check;
        }
        else _shownId = null;

        var unread = Post.Unread;
        _markAll.Enabled = unread > 0;
        _dismissAll.Enabled = !none;
        _summary.Text = none ? "No letters."
            : unread == 0 ? $"{_letters.Count} {(_letters.Count == 1 ? "letter" : "letters")}, all read."
            : $"{unread} unread of {_letters.Count} {(_letters.Count == 1 ? "letter" : "letters")}.";

        if (Size.Width > 1) Layout();
        KeepTheKeyboardSomewhereUsable();
        Root.RequestPaint();
    }

    /// <summary>A button that was just pressed may have gone (the last letter was dismissed) or been put out of use (everything is read): the keyboard moves on rather than being left on it.</summary>
    private void KeepTheKeyboardSomewhereUsable()
    {
        if (Sheet.IsOpen || Root.Focused is not { } f || f == CloseButton) return;
        if (f.Visible && f.Enabled) return;
        Root.Focus(_list.Visible ? _list : _letterShown && _text.Visible ? _text : CloseButton, announce: false);
    }

    private void PaintLetter(Canvas canvas, UiContext ui, int index, RectF row, bool selected, bool hovered)
    {
        if (index < 0 || index >= _letters.Count) return;
        var t = ui.Theme;
        var l = _letters[index];
        var inner = Lay.Inset(row, ui.Px(12f), ui.Px(7f));
        var half = inner.Height / 2f;

        var dot = ui.Px(9f);
        if (!l.Read) canvas.FillCircle(inner.X + dot / 2f, inner.Y + inner.Height / 2f, dot / 2f, ui.Brush(t.Accent));
        var iconBox = ui.Px(20f);
        var iconX = inner.X + dot + ui.Px(8f);
        var icon = new RectF(iconX, inner.Y + (inner.Height - iconBox) / 2f, iconBox, iconBox);
        var iconColour = l.Kind switch
        {
            LetterKind.Error => t.Danger,
            LetterKind.Warning => t.HighContrast ? t.Ink : Rgba.FromHex(0x8A5200),
            _ => t.InkSoft,
        };
        Glyphs.Draw(canvas, l.Kind == LetterKind.Info ? Glyph.Letter : Glyph.Warning, icon, iconColour);

        var ago = Ago(l);
        var badge = l.Count > 1 ? "\u00D7" + l.Count.ToString(CultureInfo.InvariantCulture) : string.Empty;
        var agoW = ui.TextWidth(t.Sans, 11f, ago) + ui.Px(6f);
        var badgeW = badge.Length == 0 ? 0f : ui.TextWidth(t.SansBold, 11f, badge) + ui.Px(14f);

        // first line: the title (it is what matters, so it gets the room) and, when the same thing has happened again, how many times
        // second line: the first line of the text and, at the right, how long ago
        var textX = iconX + iconBox + ui.Px(10f);
        var titleW = Math.Max(1f, inner.Right - badgeW - (badgeW > 0f ? ui.Px(10f) : 0f) - textX);
        var lineW = Math.Max(1f, inner.Right - agoW - ui.Px(10f) - textX);
        ui.DrawText(canvas, l.Title, l.Read ? t.Sans : t.SansBold, 14f, new RectF(textX, inner.Y, titleW, half), t.Ink, TextAlign.Left, VAlign.Middle, true);
        if (badge.Length > 0)
        {
            var pillH = Math.Min(half - ui.Px(2f), ui.Px(20f));
            var pill = new RectF(inner.Right - badgeW, inner.Y + (half - pillH) / 2f, badgeW, pillH);
            ui.StrokeRound(canvas, pill, pill.Height / ui.Scale / 2f, 1f, t.InkSoft);
            ui.DrawText(canvas, badge, t.SansBold, 11f, pill, t.InkSoft, TextAlign.Center, VAlign.Middle, false);
        }
        var snippet = l.Body.Split('\n').Select(s => s.Trim()).FirstOrDefault(s => s.Length > 0) ?? l.Source;
        ui.DrawText(canvas, snippet, t.Sans, 12f, new RectF(textX, inner.Y + half, lineW, half), t.InkSoft, TextAlign.Left, VAlign.Middle, true);
        ui.DrawText(canvas, ago, t.Sans, 11f, new RectF(inner.Right - agoW, inner.Y + half, agoW, half), t.InkSoft, TextAlign.Right, VAlign.Middle, true);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- what the person does

    private void OnListSelection(int index)
    {
        if (_syncing || index < 0 || index >= _letters.Count) return;
        _selectedId = _letters[index].Id;
        Post.MarkRead(_selectedId);        // what is shown is read; raises Changed (and so Refresh) when it was not read yet
        Refresh();
    }

    /// <summary>On a panel too short for the list and a letter together only one is shown at a time: this goes from the letter back to the list.</summary>
    private void BackToList()
    {
        _selectedId = null;
        Refresh();
        Root.Focus(_list.Visible ? _list : CloseButton, announce: false);
    }

    private void ToggleRead()
    {
        var l = Selected;
        if (l is null) return;
        if (l.Read) { Post.MarkUnread(l.Id); Say("Marked unread."); }
        else { Post.MarkRead(l.Id); Say("Marked read."); }
    }

    private void DismissSelected()
    {
        var l = Selected;
        if (l is null) return;
        if (!Post.Dismiss(l.Id)) return;
        Services.Actions.Sound(DeskSound.Paper);
        Say("Letter dismissed.");
    }

    private void MarkAllRead()
    {
        if (Post.MarkAllRead()) Say("All letters marked read.");
    }

    private void AskDismissAll()
    {
        var n = _letters.Count;
        if (n == 0) return;
        Ask("Dismiss all letters?", $"All {n} {(n == 1 ? "letter" : "letters")} will be removed from the post box. This cannot be undone.", "Dismiss all", true, () =>
        {
            Post.DismissAll();
            Services.Actions.Sound(DeskSound.Paper);
            Say("The post box is empty.");
        });
    }

    // ------------------------------------------------------------------------------------------------------------------------------- layout

    protected override void Layout()
    {
        // the box stands on the desk: a little room below it for its shadow, a thick lid on top that carries the title, and the flap folded down at its foot
        _box = new RectF(Px(10f), Px(6f), Math.Max(1f, Size.Width - Px(20f)), Math.Max(1f, Size.Height - Px(6f) - Px(24f)));
        var headRows = Math.Max(Px(36f), Ui.LineHeight(Theme.SerifBold, 22f));
        _lid = new RectF(_box.X, _box.Y, _box.Width, Px(12f) + headRows + Px(12f));
        _plan = null;
        var body = LayoutFrame(new RectF(_box.X + Px(30f), _box.Y + Px(12f), Math.Max(1f, _box.Width - Px(60f)), Math.Max(1f, _box.Height - Px(12f) - Px(10f))));
        // the title is written on a dark plate set into the lid
        var plateH = Math.Min(_lid.Height - Px(8f), Ui.LineHeight(Theme.SerifBold, 22f) + Px(10f));
        var plateW = Math.Min(Math.Max(1f, TitleLabel.Bounds.Width + Px(16f)), Ui.TextWidth(Theme.SerifBold, 22f, Title) + Px(26f));
        _plate = new RectF(TitleLabel.Bounds.X - Px(12f), _lid.Y + (_lid.Height - plateH) / 2f, plateW, plateH);
        var gap = Px(10f);
        var lineH = Math.Max(Px(22f), Ui.LineHeight(Theme.Sans, 13f));
        var buttonH = Math.Max(Px(36f), Ui.LineHeight(Theme.Sans, 14f) + Px(14f));
        float W(Button b) => Math.Max(buttonH, Ui.TextWidth(Theme.Sans, b.SizeDp, b.Text) + Px(52f));

        // what the panel must keep, and what it gives up first when the screen is small: the switched-off note, then the summary line, then the two bulk buttons
        var rowPx = Px(62f) * Math.Max(1f, Theme.TextScale * 0.9f);
        var needArea = Math.Max(2f * rowPx, buttonH + gap + Ui.LineHeight(Theme.SerifBold, 20f, 1.3f) + Px(30f));
        var summaryH = 0f;                                  // the summary stands on the lid beside the title, so it takes no room from the letters
        var bottomH = buttonH + gap;
        var settingsW = Math.Min(W(_openSettings), body.Width * 0.5f);
        var offTextW = Math.Max(1f, body.Width - settingsW - gap);
        var offTextH = _off.HeightFor(Ui, offTextW);
        var offH = Math.Max(offTextH, buttonH);
        var bannerH = offH + gap;
        bool showBanner = _offWanted, showSummary = true, showBottom = true;
        float Free() => body.Height - Px(12f) - (showSummary ? summaryH : 0f) - (showBanner ? bannerH : 0f) - (showBottom ? bottomH : 0f);
        if (Free() < needArea) showBanner = false;
        if (Free() < needArea) showSummary = false;
        if (Free() < needArea) showBottom = false;
        _summary.Visible = showSummary;
        _off.Visible = _openSettings.Visible = showBanner;
        _markAll.Visible = _dismissAll.Visible = showBottom;

        var y = body.Y;
        if (showSummary)
        {
            var titleRight = TitleLabel.Bounds.X + Math.Min(TitleLabel.Bounds.Width, Ui.TextWidth(Theme.SerifBold, 22f, Title) + Px(24f));
            var room = CloseButton.Bounds.X - Px(12f) - titleRight;
            _summary.Visible = room > Px(120f);
            _summary.Align = TextAlign.Right;
            _summary.Bounds = new RectF(titleRight, TitleLabel.Bounds.Y, Math.Max(1f, room), TitleLabel.Bounds.Height);
            // the title's own box ends where the summary begins, so the two never overlap
            if (_summary.Visible) TitleLabel.Bounds = new RectF(TitleLabel.Bounds.X, TitleLabel.Bounds.Y, Math.Max(1f, titleRight - TitleLabel.Bounds.X), TitleLabel.Bounds.Height);
        }
        if (showBanner)
        {
            _off.Bounds = new RectF(body.X, y + (offH - offTextH) / 2f, offTextW, offTextH);
            _openSettings.Bounds = new RectF(body.Right - settingsW, y + (offH - buttonH) / 2f, settingsW, buttonH);
            y += bannerH;
        }
        var bottom = body.Bottom;
        if (showBottom)
        {
            bottom -= bottomH;
            var keys = Lay.RowOf(new RectF(body.X, bottom + gap, body.Width, buttonH), gap / 2f, buttonH, W(_markAll), W(_dismissAll));
            _markAll.Bounds = keys[0];
            _dismissAll.Bounds = keys[1];
        }
        // the letters stand in the opening with the tops of a few more behind them
        var peek = Px(12f);
        y += peek;
        var areaTop = Math.Min(y, bottom);
        var area = RectF.FromLtrb(body.X, areaTop, body.Right, Math.Max(areaTop, bottom));
        _opening = RectF.FromLtrb(area.X - Px(16f), area.Y - peek - Px(8f), area.Right + Px(16f), area.Bottom + Px(2f));
        _sheet = RectF.FromLtrb(area.X - Px(8f), area.Y - Px(3f), area.Right + Px(8f), area.Bottom - Px(2f));
        _flap = RectF.FromLtrb(_box.X + Px(12f), (showBottom ? bottom + gap - Px(8f) : body.Bottom + Px(4f)), _box.Right - Px(12f), _box.Bottom);

        var none = _letters.Count == 0;
        _emptyTitle.Visible = none;
        if (none)
        {
            var inset = Math.Min(Px(24f), area.Width / 6f);
            var w = Math.Max(1f, area.Width - inset * 2f);
            var titleH = Math.Min(area.Height, Ui.LineHeight(Theme.SerifBold, 20f, 1.3f));
            var textH = Math.Max(0f, Math.Min(area.Height - titleH - gap, _empty.HeightFor(Ui, w)));
            var total = titleH + (textH > 0f ? gap + textH : 0f);
            var top = area.Y + Math.Max(0f, (area.Height - total) / 2f);
            _emptyTitle.Bounds = new RectF(area.X + inset, top, w, titleH);
            _empty.Visible = textH >= Ui.LineHeight(Theme.Sans, 14f, 1.3f);           // not squeezed to a sliver on a very short panel
            _empty.Bounds = new RectF(area.X + inset, top + titleH + gap, w, textH);
        }
        else _empty.Visible = false;

        var side = area.Width >= Px(520f);
        // stacked, the list needs two rows and the letter a title, some text and its buttons; on a panel too short for both, one is shown at a time
        _compact = !side && !none && area.Height < Px(124f) + gap + Px(120f);
        _back.Visible = _compact && _letterShown;
        RectF listArea, detail;
        if (_compact)
        {
            _list.Visible = !_letterShown && _letters.Count > 0;
            listArea = area;
            detail = _letterShown ? area : new RectF(area.X, area.Y, 0f, 0f);
        }
        else if (side)
        {
            var lw = Math.Max(Px(240f), area.Width * 0.44f);
            listArea = new RectF(area.X, area.Y, lw, area.Height);
            detail = RectF.FromLtrb(area.X + lw + gap * 1.5f, area.Y, area.Right, area.Bottom);
        }
        else
        {
            var lh = Math.Clamp(area.Height * 0.4f, Px(124f), Math.Max(Px(124f), area.Height - gap - Px(120f)));
            listArea = new RectF(area.X, area.Y, area.Width, lh);
            detail = RectF.FromLtrb(area.X, area.Y + lh + gap, area.Right, area.Bottom);
        }
        _list.Bounds = listArea;
        LayoutDetail(detail, gap, buttonH, W);
        KeepTheKeyboardSomewhereUsable();
    }

    // ------------------------------------------------------------------------------------------------------------------------------- painting

    protected override void PaintBackdrop(Canvas canvas)
    {
        var t = Theme;
        if (t.HighContrast)
        {
            base.PaintBackdrop(canvas);
            return;
        }

        // the box is a solid 3D piece, drawn once in the background and kept; until it has come a flat red drawing of it stands in
        _plan ??= new PostBoxPlan { Width = Size.Width, Height = Size.Height, Scale = Ui.Scale, Box = _box, Lid = _lid, Opening = _opening, Flap = _flap, Plate = _plate };
        var plan = _plan;
        if (Furniture(plan.Signature(), () => PostBoxSet.Create(plan)) is { } shot) ShowShot(canvas, shot);
        else PaintFlatBox(canvas);

        PaintLetterStack(canvas);
    }

    private void PaintFlatBox(Canvas canvas)
    {
        var red = Rgba.FromHex(0x8E2A1F);
        canvas.DropShadow(_box, Px(12f), 0f, Px(6f), Px(14f), Rgba.Black.WithAlpha(0.5f));
        canvas.FillRoundRect(_box, Px(10f), Brush.Linear(new Vector2(_box.X, 0), new Vector2(_box.Right, 0), (0f, red.Scaled(1.1f)), (0.5f, red), (1f, red.Scaled(0.78f))));
        canvas.FillRoundRect(_lid, Px(14f), Brush.Linear(new Vector2(0, _lid.Y), new Vector2(0, _lid.Bottom), (0f, red.Scaled(1.25f)), (1f, red.Scaled(0.9f))));
        canvas.FillRoundRect(_plate.Inflate(Px(2f)), Px(6f), Ui.Brush(Rgba.FromHex(0xB8923A)));
        canvas.FillRoundRect(_plate, Px(4f), Ui.Brush(Rgba.FromHex(0x1E1514)));
        canvas.FillRoundRect(_opening, Px(3f), Ui.Brush(Rgba.FromHex(0x1E1514)));
        canvas.FillRoundRect(_flap, Px(8f), Brush.Linear(new Vector2(0, _flap.Y), new Vector2(0, _flap.Bottom), (0f, red.Scaled(1.15f)), (1f, red.Scaled(0.85f))));
    }

    /// <summary>The letters in the opening: the tops of a few more stand up behind the sheet the list and the chosen letter are on.</summary>
    private void PaintLetterStack(Canvas canvas)
    {
        var t = Theme;
        canvas.PushClip(_opening.Outer());
        var back = new[] { (6f, 0.84f, 11f), (4f, 0.90f, 7.5f), (2f, 0.95f, 4f) };
        foreach (var (inset, shade, lift) in back)
        {
            var sheet = RectF.FromLtrb(_sheet.X + Px(inset), _sheet.Y - Px(lift), _sheet.Right - Px(inset), _sheet.Bottom);
            canvas.FillRoundRect(sheet, Px(2f), Ui.Brush(t.Paper.Scaled(shade)));
            canvas.StrokeRoundRect(sheet, Px(2f), Math.Max(1f, Px(1f)), Ui.Brush(t.Rule));
        }
        canvas.DropShadow(_sheet, Px(2f), 0f, Px(2f), Px(6f), Rgba.Black.WithAlpha(0.45f));
        var paper = Brush.Linear(new Vector2(0, _sheet.Y), new Vector2(0, _sheet.Bottom), (0f, Rgba.Lerp(t.Paper, Rgba.White, 0.25f)), (0.08f, t.Paper), (1f, t.PaperShade));
        canvas.FillRoundRect(_sheet, Px(2f), paper);
        canvas.StrokeRoundRect(_sheet, Px(2f), Math.Max(1f, Px(1f)), Ui.Brush(t.Rule));
        canvas.PopClip();
    }

    private void LayoutDetail(RectF d, float gap, float buttonH, Func<Button, float> W)
    {
        if (d.Width < 1f || d.Height < 1f)
        {
            _choose.Bounds = _title.Bounds = _meta.Bounds = _when.Bounds = _text.Bounds = _toggle.Bounds = _dismiss.Bounds = _back.Bounds = new RectF(d.X, d.Y, 0f, 0f);
            _choose.Visible = _title.Visible = _meta.Visible = _when.Visible = _text.Visible = _toggle.Visible = _dismiss.Visible = _back.Visible = false;
            return;
        }
        if (!_letterShown)
        {
            var h = Math.Min(d.Height, _choose.HeightFor(Ui, d.Width));
            _choose.Bounds = new RectF(d.X, d.Y + (d.Height - h) / 2f, d.Width, h);
            return;
        }

        var keys = _back.Visible
            ? Lay.RowOf(new RectF(d.X, d.Bottom - buttonH, d.Width, buttonH), gap / 2f, buttonH, buttonH, W(_toggle), W(_dismiss))
            : Lay.RowOf(new RectF(d.X, d.Bottom - buttonH, d.Width, buttonH), gap / 2f, buttonH, W(_toggle), W(_dismiss));
        var first = _back.Visible ? 1 : 0;
        if (_back.Visible) _back.Bounds = keys[0];
        _toggle.Bounds = keys[first];
        _dismiss.Bounds = keys[first + 1];
        var limit = keys[0].Y - gap;
        var minText = Math.Max(Px(48f), Ui.LineHeight(Theme.Sans, 14f, 1.4f) * 2f + Px(16f));

        // what the pane shows, in order of how much it matters; when there is too little room things are dropped from the end of the list until the writing has some
        var level = 0;
        float titleH = 0, metaH = 0, whenH = 0;
        for (; level <= 3; level++)
        {
            _title.MaxLines = level >= 2 ? 1 : 3;
            titleH = _title.HeightFor(Ui, d.Width);
            metaH = level >= 3 ? 0f : _meta.HeightFor(Ui, d.Width);
            whenH = level >= 1 ? 0f : _when.HeightFor(Ui, d.Width);
            var heads = titleH + Px(4f) + (metaH > 0 ? metaH + Px(2f) : 0f) + (whenH > 0 ? whenH + Px(2f) : 0f);
            if (d.Y + heads + gap / 2f + minText <= limit) break;
        }
        level = Math.Min(level, 3);
        _meta.Visible = metaH > 0f;
        _when.Visible = whenH > 0f;

        var y = d.Y;
        _title.Bounds = new RectF(d.X, y, d.Width, titleH);
        y += titleH + Px(4f);
        if (metaH > 0f) { _meta.Bounds = new RectF(d.X, y, d.Width, metaH); y += metaH + Px(2f); }
        else _meta.Bounds = new RectF(d.X, y, 0f, 0f);
        if (whenH > 0f) { _when.Bounds = new RectF(d.X, y, d.Width, whenH); y += whenH + Px(2f); }
        else _when.Bounds = new RectF(d.X, y, 0f, 0f);
        y += gap / 2f;
        var textH = limit - y;
        if (textH < Px(30f)) { _text.Visible = false; _text.Bounds = new RectF(d.X, y, 0f, 0f); }
        else { _text.Visible = true; _text.Bounds = new RectF(d.X, y, d.Width, textH); }
    }
}
