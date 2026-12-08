using System.Numerics;
using WalnutDesk.Components.Ui;
using WalnutDesk.Core;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.Windows;
using WalnutDesk.Rendering.Drawing;
using WalnutDesk.Rendering.Text;
using WalnutDesk.Settings;

namespace WalnutDesk.Components.Panels;

/// <summary>
/// The Settings notebook. Down the left are the fourteen categories (Appearance, Graphics, Audio, Behaviour, Window integration, Keyboard shortcuts, Applications,
/// Drawer, Notifications, Calendar and notes, Accessibility, Startup, Diagnostics, About); the page of the chosen one is on the right and scrolls when it is taller
/// than the notebook. On a small screen the categories and the page take turns, with a Back button.
/// <para>
/// A setting takes effect the moment it is changed and is written down at once; there is no Apply button. What a page shows is read from the settings every time
/// they change, so the notebook never disagrees with the desk. Nothing here runs a command or opens a file: the one thing that reaches Windows is the start-up
/// entry, which is changed only by the switch that says so.
/// </para>
/// </summary>
public sealed partial class SettingsPanel : PanelBase
{
    /// <summary>Below this width (in dp) the categories and the page do not fit side by side.</summary>
    private const float CompactBelowDp = 660f;

    private sealed record PageInfo(string Title, string Blurb, Func<List<Row>> Build);

    private readonly ListBox _categories = new() { Name = "Categories", RowHeightDp = 35f };
    private readonly Button _reset = new("Reset all settings…") { SizeDp = 13f };
    private const string BackText = "Categories";
    private readonly Button _back = new(BackText, Glyph.ChevronLeft, ButtonStyle.Flat) { Name = "Back to the categories", SizeDp = 13f };
    private readonly Label _pageTitle = new() { Font = LabelFont.SerifBold, SizeDp = 21f };
    private readonly ScrollView _pageView = new();

    private readonly List<PageInfo> _pages;
    private readonly List<Row> _rows = new();
    private int _page;
    private bool _compact;
    private bool _onPage;
    private bool _subscribed;
    private RectF _nav;
    private RectF _pageArea;

    public SettingsPanel(PanelServices services) : base(services, PanelId.Settings, "Settings")
    {
        _pages = new List<PageInfo>
        {
            new("Appearance", "The wood of the desk and the lamp that lights it. The room is drawn again after each change, which can take a moment.", AppearanceRows),
            new("Graphics", "How hard the desk works to look good. It is drawn in software by your processor: it does not use the graphics card or any ray-tracing hardware.", GraphicsRows),
            new("Audio", "Small sounds of paper, wood and a bell. The program makes them itself; no recordings are used.", AudioRows),
            new("Behaviour", "How things move, and how often the Control Panel looks at the computer.", BehaviourRows),
            new("Window integration", "The paper drawn round your programs' windows. The programs are not changed: their own title bars and buttons stay as they are.", WindowRows),
            new("Keyboard shortcuts", "Keys that work from anywhere in Windows. A shortcut another program already uses is never taken from it.", ShortcutRows),
            new("Applications", "The bookshelf and the ALL APPS book. Programs are found by reading your Start Menu; nothing else on the computer is searched.", ApplicationRows),
            new("Drawer", "The drawer at the front of the desk, where pinned programs and folded windows are kept.", DrawerRows),
            new("Notifications", "The post box holds the desk's own messages, such as calendar reminders. It cannot show notifications from other programs: Windows does not give a program like this one a way to read them.", NotificationRows),
            new("Calendar and notes", "The clock, the calendar and the memo pad. What you write stays on this computer.", CalendarRows),
            new("Accessibility", "Making the desk easier to see and use.", AccessibilityRows),
            new("Startup", "When the desk starts and how it goes away. Nothing starts without your say-so.", StartupRows),
            new("Diagnostics", "What the desk knows about itself, for finding problems. Nothing here is sent anywhere.", DiagnosticsRows),
            new("About", "What this program is, and what it does and does not do.", AboutRows),
        };

        Content.Add(_back);
        Content.Add(_categories);
        Content.Add(_reset);
        Content.Add(_pageTitle);
        Content.Add(_pageView);

        _categories.Count = _pages.Count;
        _categories.NameOf = i => _pages[i].Title;
        _categories.PaintRow = PaintCategory;
        _categories.SelectionChanged += i =>
        {
            // side by side the page follows the selection; one at a time the page opens when the category is chosen
            if (!_compact && i >= 0) ShowPage(i, focusPage: false);
        };
        _categories.RowClicked += i => { if (_compact) OpenOnItsOwn(i); };
        _categories.Activated += i => { if (_compact) OpenOnItsOwn(i); else FocusPage(); };
        _categories.ExtraKey = (e, i) =>
        {
            if (e.VirtualKey != Keys.Right) return false;
            if (_compact) OpenOnItsOwn(i); else FocusPage();
            return true;
        };
        _reset.Clicked += AskReset;
        _back.Clicked += ShowList;
        _pageView.Name = "Settings page";
    }

    public override SizeI PreferredSize(float scale, SizeI available)
    {
        // larger text needs a larger notebook (not in proportion: the pages scroll)
        var grow = Math.Max(1f, MathF.Sqrt(Theme.TextScale));
        return FitTo(scale, available, 940f, 660f, 540f, 440f, grow);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- life

    protected override void OnOpening()
    {
        Subscribe(true);
        _onPage = false;
        ShowPage(0, focusPage: false);
        Root.Focus(_categories, announce: false);
        Say(string.Empty);
    }

    protected override void OnClosed()
    {
        // what was typed into a field but not yet taken (the person pressed Escape) is taken now if it is good
        CommitRows();
        Subscribe(false);
    }

    protected override void OnDispose() => Subscribe(false);

    private void Subscribe(bool on)
    {
        if (on == _subscribed) return;
        _subscribed = on;
        if (on)
        {
            Services.Settings.Changed += OnSettingsChanged;
            Services.Folded.Changed += OnFoldedChanged;
        }
        else
        {
            Services.Settings.Changed -= OnSettingsChanged;
            Services.Folded.Changed -= OnFoldedChanged;
        }
    }

    private void OnSettingsChanged(DeskSettings before, DeskSettings after)
    {
        if (!IsOpen) return;
        RefreshRows();
        Root.RequestPaint();
    }

    // a window was folded or unfolded: what says whether there is anything to unfold changes with it
    private void OnFoldedChanged()
    {
        if (!IsOpen) return;
        RefreshRows();
        Root.RequestPaint();
    }

    private void CommitRows()
    {
        foreach (var row in _rows.ToList()) row.Commit();
    }

    /// <summary>Changes the settings (they are brought into range, written down and announced to the rest of the desk by the store).</summary>
    private void Edit(Func<DeskSettings, DeskSettings> change) => Services.Settings.Update(change);

    // ------------------------------------------------------------------------------------------------------------------------------- pages

    /// <summary>Puts a page on the right (making its rows afresh from the settings) and, if asked, gives the keyboard to its first control.</summary>
    private void ShowPage(int index, bool focusPage)
    {
        index = Math.Clamp(index, 0, _pages.Count - 1);
        CommitRows();
        var info = _pages[index];
        _page = index;
        _categories.Select(index, notify: false);
        MountRows(RowsOf(info));
        _pageTitle.Text = info.Title;
        _pageView.Name = info.Title + " settings";
        _pageView.Scroll.Set(0f);
        Layout();
        Announce(info.Title + ". " + info.Blurb);
        if (focusPage) FocusPage();
    }

    /// <summary>The rows of a page: what it is for (which scrolls away with the page, so that a long text never takes the room the settings need) and then the settings.</summary>
    private List<Row> RowsOf(PageInfo info)
    {
        var rows = info.Build();
        rows.Insert(0, new NoteRow(this, info.Blurb));
        return rows;
    }

    private void MountRows(List<Row> rows)
    {
        _pageView.Clear();
        _rows.Clear();
        foreach (var row in rows)
        {
            _rows.Add(row);
            foreach (var w in row.Widgets) _pageView.Add(w);
        }
        foreach (var row in _rows) row.Refresh();
    }

    /// <summary>Makes the page's rows afresh (a list of lines that changed) and keeps the place on the page and, if it can, the control that had the keyboard.</summary>
    private void RebuildPage()
    {
        var focused = Root.Focused is { } f && f.IsWithin(_pageView) ? (f.AccessibleName, f.Role) : default;
        var offset = _pageView.Scroll.Offset;
        CommitRows();
        MountRows(RowsOf(_pages[_page]));
        _pageView.Scroll.Set(offset);
        Layout();
        if (focused.AccessibleName is { Length: > 0 } name)
        {
            var again = _pageView.Descendants().FirstOrDefault(w => w.Focusable && w.Enabled && w.AccessibleName == name && w.Role == focused.Role);
            if (again is not null) Root.Focus(again, announce: false);
        }
    }

    private void OpenOnItsOwn(int index)
    {
        _onPage = true;
        ShowPage(index, focusPage: false);
        if (!FocusPage()) Root.Focus(_back);
    }

    private void ShowList()
    {
        _onPage = false;
        Layout();
        Root.Focus(_categories);
        Announce("Categories");
    }

    private bool FocusPage()
    {
        var first = _pageView.Descendants().FirstOrDefault(w => w.Focusable && w.Enabled && w.Visible);
        if (first is null) return false;
        Root.Focus(first);
        return true;
    }

    private void RelayoutPage()
    {
        if (!_pageView.Visible) return;
        _pageView.Relayout(Ui);
        _pageView.Invalidate();
    }

    protected override bool HandleKey(KeyEvent e)
    {
        if (e.Down && e.VirtualKey == Keys.Escape && _compact && _onPage)
        {
            ShowList();
            return true;
        }
        return false;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- layout

    protected override void Layout()
    {
        var inner = Lay.Inset(Area, Px(22f), Px(18f));
        var body = LayoutFrame(inner);
        // the list of categories is as wide as its longest name needs (larger writing needs a wider list) unless that leaves too little for the page
        var longest = _pages.Max(p => Ui.TextWidth(Theme.SansBold, 14f, p.Title));
        var navWanted = longest + Px(14f + 24f + 10f);
        var navW = Math.Max(Math.Clamp(body.Width * 0.27f, Px(190f), Px(250f)), navWanted);
        _compact = body.Width < Px(CompactBelowDp) || navW > body.Width * 0.42f;
        if (!_compact && _rows.Count > 0 && _categories.SelectedIndex >= 0 && _categories.SelectedIndex != _page)
        {
            // the notebook grew wide while a category was only picked out in the list: show its page now
            ShowPage(_categories.SelectedIndex, focusPage: false);
            return;
        }

        var showList = !_compact || !_onPage;
        var showPage = !_compact || _onPage;
        _categories.Visible = _reset.Visible = showList;
        _pageTitle.Visible = _pageView.Visible = showPage;
        _back.Visible = _compact && _onPage;

        var buttonH = Math.Max(Px(36f), Ui.LineHeight(Theme.Sans, 13f) + Px(16f));
        if (_compact)
        {
            _nav = showList ? body : default;
            _pageArea = showPage ? body : default;
        }
        else
        {
            _nav = new RectF(body.X, body.Y, navW, body.Height);
            _pageArea = RectF.FromLtrb(_nav.Right + Px(46f), body.Y, body.Right, body.Bottom);
        }

        if (showList)
        {
            var gap = Px(10f);
            _categories.Bounds = new RectF(_nav.X, _nav.Y, _nav.Width, Math.Max(Px(40f), _nav.Height - buttonH - gap));
            _reset.Bounds = new RectF(_nav.X, _nav.Bottom - buttonH, _nav.Width, buttonH);
        }

        if (showPage) LayoutPage(buttonH);
        Root.RequestPaint();
    }

    private void LayoutPage(float buttonH)
    {
        var area = _pageArea;
        var y = area.Y;
        var titleH = Ui.LineHeight(Theme.SerifBold, 21f) + Px(4f);
        if (_back.Visible)
        {
            var gap = Px(14f);
            var name = Ui.TextWidth(Theme.SerifBold, 21f, _pageTitle.Text);
            _back.Text = BackText;
            var backW = Math.Min(area.Width, WantedWidth(_back));
            if (backW + gap + name > area.Width)
            {
                // too long to sit beside the whole button: the button is cut down to its arrow (it keeps its name, for a screen reader)
                _back.Text = string.Empty;
                var arrowW = Math.Min(area.Width, WantedWidth(_back));
                if (arrowW + gap + name <= area.Width) backW = arrowW;
                else _back.Text = BackText;
            }
            if (backW + gap + name <= area.Width)
            {
                // the way back and the name of the page share a line (a small panel has no room to spare)
                var rowH = Math.Max(buttonH, titleH);
                _back.Bounds = new RectF(area.X, y + (rowH - buttonH) / 2f, backW, buttonH);
                _pageTitle.Bounds = new RectF(area.X + backW + gap, y + (rowH - titleH) / 2f, area.Width - backW - gap, titleH);
                y += rowH + Px(6f);
            }
            else
            {
                _back.Bounds = new RectF(area.X, y, backW, buttonH);
                y += buttonH + Px(6f);
                _pageTitle.Bounds = new RectF(area.X, y, area.Width, titleH);
                y += titleH + Px(6f);
            }
        }
        else
        {
            _pageTitle.Bounds = new RectF(area.X, y, area.Width, titleH);
            y += titleH + Px(6f);
        }
        // the page starts a little left of the text above it so that the ring round a control is not cut off at the edge
        _pageView.Bounds = RectF.FromLtrb(area.X - Px(4f), y, area.Right, Math.Max(y + 1f, area.Bottom));
        _pageView.LayoutContent = PlaceRows;
        _pageView.Relayout(Ui);
    }

    private float PlaceRows(RectF origin)
    {
        var x = origin.X + Px(4f);
        var width = Math.Max(Px(120f), origin.Width - Px(4f));
        var start = origin.Y + Px(4f);
        var y = start;
        foreach (var row in _rows) y += row.Place(x, y, width) + Px(14f);
        return y - origin.Y + Px(6f);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- painting

    private void PaintCategory(Canvas canvas, UiContext ui, int index, RectF row, bool selected, bool hovered)
    {
        var t = ui.Theme;
        var chevron = _compact ? ui.Px(26f) : 0f;
        var box = new RectF(row.X + ui.Px(14f), row.Y, Math.Max(1f, row.Width - ui.Px(24f) - chevron), row.Height);
        ui.DrawText(canvas, _pages[index].Title, selected ? t.SansBold : t.Sans, 14f, box, t.Ink, TextAlign.Left, VAlign.Middle, true);
        if (_compact)
        {
            var g = ui.Px(16f);
            Glyphs.Draw(canvas, Glyph.ChevronRight, new RectF(row.Right - ui.Px(30f), row.Y + (row.Height - g) / 2f, g, g), t.InkSoft);
        }
    }

    /// <summary>The paper, and (side by side) the binding of a notebook between the categories and the page: a strip of paper with the wire rings passing through it.</summary>
    protected override void PaintBackdrop(Canvas canvas)
    {
        base.PaintBackdrop(canvas);
        if (_compact || _nav.IsEmpty || _pageArea.IsEmpty) return;
        var t = Theme;
        var gapLeft = _nav.Right;
        var gapWidth = _pageArea.X - _nav.Right;
        if (t.HighContrast)
        {
            canvas.FillRect(new RectF(gapLeft + gapWidth / 2f - Math.Max(1f, Px(1f)), _nav.Y, Math.Max(2f, Px(2f)), _nav.Height), Ui.Brush(t.Ink));
            return;
        }
        var strip = new RectF(gapLeft + gapWidth * 0.2f, _nav.Y - Px(6f), gapWidth * 0.6f, _nav.Height + Px(12f));
        canvas.FillRect(strip, Ui.Brush(t.PaperShade), 0.7f);
        canvas.FillRect(new RectF(strip.X, strip.Y, Math.Max(1f, Px(1f)), strip.Height), Ui.Brush(t.Rule), 0.8f);
        canvas.FillRect(new RectF(strip.Right - Math.Max(1f, Px(1f)), strip.Y, Math.Max(1f, Px(1f)), strip.Height), Ui.Brush(t.Rule), 0.8f);

        var cx = strip.X + strip.Width / 2f;
        var step = Px(32f);
        var wire = new Rgba[] { Rgba.FromHex(0xE9E6E0), Rgba.FromHex(0xA9A59E), Rgba.FromHex(0x5E5B56) };
        for (var y = _nav.Y + Px(16f); y < _nav.Bottom - Px(8f); y += step)
        {
            canvas.FillCircle(cx, y, Px(3.4f), Ui.Brush(t.WoodDark), 0.75f);
            var bar = new RectF(cx - Px(14f), y - Px(2.4f), Px(28f), Px(4.8f));
            canvas.DropShadow(bar, bar.Height / 2f, 0f, Px(1.2f), Px(2.6f), t.Shadow.WithAlpha(0.35f));
            var shine = Brush.Linear(new Vector2(0, bar.Y), new Vector2(0, bar.Bottom), (0f, wire[0]), (0.45f, wire[1]), (1f, wire[2]));
            canvas.FillRoundRect(bar, bar.Height / 2f, shine);
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- resetting

    private void AskReset()
    {
        var startsWithWindows = Services.Actions.StartWithWindowsEnabled;
        var message = "Every setting goes back to how the desk came: the room, the lamp, shortcuts, sounds and the rest. Your accessibility settings are kept, and your calendar, notes, drawer and programs are not touched."
                      + (startsWithWindows ? " The desk will also stop starting when you sign in to Windows." : string.Empty);
        Ask("Reset all settings?", message, "Reset", true, DoReset);
    }

    private void DoReset()
    {
        Services.Settings.Update(s => DeskSettings.Defaults with
        {
            Startup = DeskSettings.Defaults.Startup with { FirstRunCompleted = s.Startup.FirstRunCompleted },
            Accessibility = s.Accessibility,
        });
        Services.Apps.Refile();
        if (Services.Actions.StartWithWindowsEnabled && !Services.Actions.SetStartWithWindows(false))
        {
            Say("The settings are back as they were, but Windows would not take the desk out of your start-up programs. You can turn it off in Windows Settings, under Apps, then Startup.", Tone.Danger);
            return;
        }
        Say("Every setting is back to how the desk came.");
    }
}
