using System.Numerics;
using WalnutDesk.Components.Ui;
using WalnutDesk.Core.Apps;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.Windows;
using WalnutDesk.Rendering.Drawing;
using WalnutDesk.Rendering.Materials;
using WalnutDesk.Rendering.Stage;
using WalnutDesk.Rendering.Stage.Furniture;
using WalnutDesk.Rendering.Text;
using WalnutDesk.Settings;

namespace WalnutDesk.Components.Panels;

/// <summary>
/// The bookshelf. The shelves hold a binder for each kind of program (Accessories, Development, Internet, Multimedia, Productivity, System Tools, Utilities, Games, and
/// Other for whatever fits none). A binder opens to a page of its programs; the ALL APPS index book lists every program from A to Z with thumb tabs and a search.
/// Everything shown was read from the Start Menu: nothing is invented, and an empty binder says it is empty.
/// </summary>
public sealed class BookshelfPanel : PanelBase
{
    private enum Page { Shelf, Binder, AllApps }

    private readonly List<BinderSpine> _spines = new();
    private readonly Button _allApps = new("ALL APPS", Glyph.Book, ButtonStyle.Primary) { Name = "All apps", Hint = "Control and F" };
    private readonly Label _shelfHint = new("Type to search every program.") { SizeDp = 13f, Tone = Tone.OnDark };
    private readonly Label _shelfEmpty = new() { Wrap = true, SizeDp = 15f, Tone = Tone.OnDark, Align = TextAlign.Center };

    private readonly IconGrid _grid = new() { CellWidthDp = 104f, CellHeightDp = 96f };
    private readonly TextBox _search = new() { Name = "Search all programs", Placeholder = "Search all programs", SizeDp = 15f };
    private readonly ListBox _list = new() { Name = "All programs", RowHeightDp = 44f };
    private readonly ThumbTabs _tabs = new() { Name = "Letters" };
    private readonly Label _empty = new() { Wrap = true, SizeDp = 14f, Tone = Tone.Soft };
    private readonly Button _back = new("Back to shelf", Glyph.ChevronLeft);
    private readonly Button _open = new("Open", Glyph.None, ButtonStyle.Primary);
    private readonly Button _pinToggle = new("Pin to drawer", Glyph.Pin);

    private Page _page = Page.Shelf;
    private AppCategory _binder = AppCategory.Other;
    private IReadOnlyList<AppEntry> _apps = Array.Empty<AppEntry>();
    private RectF _interior, _pageRect, _cabinet, _header, _base;
    private BookcasePlan? _plan;
    private RectF[] _planks = Array.Empty<RectF>();
    private PixelBuffer? _frameWood, _backWood, _plankWood;
    private (int W, int H) _woodSize;
    private bool _subscribed;

    public BookshelfPanel(PanelServices services) : base(services, PanelId.Bookshelf, "Bookshelf")
    {
        HeaderOnDark = true;
        foreach (var category in AppCategories.InShelfOrder)
        {
            var spine = new BinderSpine(category);
            spine.Opened += () => ShowBinder(spine.Category);
            _spines.Add(spine);
            Content.Add(spine);
        }
        foreach (var w in new Widget[] { _allApps, _shelfHint, _shelfEmpty, _grid, _search, _list, _tabs, _empty, _back, _open, _pinToggle }) Content.Add(w);

        _allApps.Clicked += () => ShowAllApps(string.Empty);
        _grid.PaintCell = PaintBinderCell;
        _grid.NameOf = i => i >= 0 && i < _apps.Count ? _apps[i].Name : string.Empty;
        _grid.Activated += i => Start(i);
        _grid.SelectionChanged += _ => UpdateButtons();
        _list.PaintRow = PaintAllAppsRow;
        _list.NameOf = i => i >= 0 && i < _apps.Count ? _apps[i].Name : string.Empty;
        _list.Activated += i => Start(i);
        _list.SelectionChanged += i => { if (i >= 0 && i < _apps.Count && _search.Text.Trim().Length == 0) _tabs.Active = LetterOf(_apps[i]); UpdateButtons(); };
        _tabs.Chosen += JumpToLetter;
        _search.TextChanged += RefreshAllApps;
        _search.Submitted += () => Start(Math.Max(0, _list.SelectedIndex));
        _back.Clicked += () => Back();
        _open.Clicked += () => Start(SelectedIndex);
        _pinToggle.Clicked += TogglePin;
        ApplyPage();
    }

    public override SizeI PreferredSize(float scale, SizeI available) => FitTo(scale, available, 920f, 660f, 560f, 460f);

    private int SelectedIndex => _page == Page.Binder ? _grid.SelectedIndex : _list.SelectedIndex;
    private AppEntry? Selected => SelectedIndex >= 0 && SelectedIndex < _apps.Count ? _apps[SelectedIndex] : null;
    private bool AllAppsAllowed => Services.Settings.Current.Bookshelf.ShowAllAppsBook;
    private AppIndex Index => Services.Apps.Index;

    // ------------------------------------------------------------------------------------------------------------------------------- life

    protected override void OnOpening()
    {
        Subscribe(true);
        if (!Services.Apps.HasLoaded) Services.Apps.Refresh();
        _search.Text = string.Empty;
        _page = Page.Shelf;
        ApplyPage();
        RefreshAll();
        Root.Focus(_spines.FirstOrDefault(s => s.Count > 0) ?? _spines[0], announce: false);
        Say(string.Empty);
    }

    protected override void OnClosed() => Subscribe(false);
    protected override void OnDispose() => Subscribe(false);

    private void Subscribe(bool on)
    {
        if (on == _subscribed) return;
        _subscribed = on;
        if (on)
        {
            Services.Apps.Changed += OnAppsChanged;
            Services.Apps.IconsChanged += OnIcons;
            Services.Drawer.Changed += OnPinsChanged;
            Services.Settings.Changed += OnSettings;
        }
        else
        {
            Services.Apps.Changed -= OnAppsChanged;
            Services.Apps.IconsChanged -= OnIcons;
            Services.Drawer.Changed -= OnPinsChanged;
            Services.Settings.Changed -= OnSettings;
        }
    }

    private void OnAppsChanged() => RefreshAll();
    private void OnIcons() => Root.RequestPaint();
    private void OnPinsChanged() { UpdateButtons(); Root.RequestPaint(); }

    private void OnSettings(DeskSettings before, DeskSettings after)
    {
        if (before.Bookshelf.ShowAllAppsBook != after.Bookshelf.ShowAllAppsBook)
        {
            if (!after.Bookshelf.ShowAllAppsBook && _page == Page.AllApps) _page = Page.Shelf;
            ApplyPage();
            Layout();
            Root.RequestPaint();
        }
    }

    /// <summary>Brings everything that depends on the Start Menu up to date.</summary>
    private void RefreshAll()
    {
        foreach (var spine in _spines) spine.Count = Index.In(spine.Category).Count;
        foreach (var spine in _spines) spine.Name = string.Empty;       // the name follows the count
        _shelfEmpty.Text = Index.Count > 0 ? string.Empty
            : Services.Apps.Failed ? "The Start Menu could not be read, so the shelves are empty."
            : !Services.Apps.HasLoaded ? "Reading the Start Menu…"
            : "No programs were found in the Start Menu.";
        if (_page == Page.Binder) FillBinder();
        else if (_page == Page.AllApps) RefreshAllApps();
        UpdateButtons();
        if (Size.Width > 1) Layout();
        Root.RequestPaint();
    }

    // ------------------------------------------------------------------------------------------------------------------------------- pages

    private void ShowBinder(AppCategory category)
    {
        _binder = category;
        _page = Page.Binder;
        ApplyPage();
        FillBinder();
        UpdateButtons();
        if (Size.Width > 1) Layout();
        Root.Focus(_apps.Count > 0 ? _grid : _back, announce: true);
        Say(string.Empty);
        Root.RequestPaint();
    }

    /// <summary>Turns straight to the ALL APPS book (what the nameplate on the desk opens). Does nothing when the person has switched that book off, or the shelf is not open.</summary>
    public void OpenAllApps()
    {
        if (!IsOpen) return;
        ShowAllApps(string.Empty);
    }

    private void ShowAllApps(string query)
    {
        if (!AllAppsAllowed) return;
        _page = Page.AllApps;
        ApplyPage();
        _search.Text = query;
        RefreshAllApps();
        if (Size.Width > 1) Layout();
        Root.Focus(_search, announce: true);
        Say(string.Empty);
        Root.RequestPaint();
    }

    private void ShowShelf()
    {
        var from = _page == Page.Binder ? _binder : (AppCategory?)null;
        _page = Page.Shelf;
        _search.Text = string.Empty;
        ApplyPage();
        if (Size.Width > 1) Layout();
        var spine = from is { } c ? _spines.First(s => s.Category == c) : _spines.FirstOrDefault(s => s.Count > 0) ?? _spines[0];
        Root.Focus(spine, announce: true);
        Say(string.Empty);
        Root.RequestPaint();
    }

    private void Back()
    {
        if (_page == Page.AllApps && _search.Text.Length > 0) { _search.Text = string.Empty; Root.Focus(_search, announce: false); return; }
        if (_page == Page.Shelf) RequestClose();
        else ShowShelf();
    }

    private void ApplyPage()
    {
        var shelf = _page == Page.Shelf;
        foreach (var s in _spines) s.Visible = shelf;
        _allApps.Visible = shelf && AllAppsAllowed;
        _shelfHint.Visible = shelf && AllAppsAllowed;
        _shelfEmpty.Visible = shelf;
        _grid.Visible = _page == Page.Binder;
        _search.Visible = _list.Visible = _tabs.Visible = _page == Page.AllApps;
        _empty.Visible = !shelf;
        _back.Visible = _open.Visible = _pinToggle.Visible = !shelf;
        TitleLabel.Text = _page switch { Page.Binder => AppCategories.Title(_binder), Page.AllApps => "ALL APPS", _ => "Bookshelf" };
        TitleLabel.Name = TitleLabel.Text;
        Root.CancelAction = Back;
    }

    private void FillBinder()
    {
        _apps = Index.In(_binder);
        _grid.Name = AppCategories.Title(_binder);
        _grid.Count = _apps.Count;
        if (_apps.Count > 0 && _grid.SelectedIndex < 0) _grid.Select(0, notify: false);
        _empty.Text = _apps.Count > 0 ? string.Empty
            : Index.Count == 0 && !Services.Apps.HasLoaded ? "Reading the Start Menu…"
            : $"The {AppCategories.Title(_binder)} binder is empty. Programs are filed by name; Settings, under Bookshelf, lets you file a program in any binder.";
        _empty.Visible = _apps.Count == 0;
        _grid.Visible = _apps.Count > 0;
    }

    private void RefreshAllApps()
    {
        if (_page != Page.AllApps) return;
        var query = _search.Text.Trim();
        // the whole index runs A to Z and then the names that start with something else (as the thumb tabs do); a search lists the best matches first
        _apps = query.Length == 0 ? Index.Alphabetical().SelectMany(g => g.Apps).ToList() : Index.Search(query);
        _list.Count = _apps.Count;
        if (_apps.Count > 0) _list.JumpTo(0, notify: false);
        _tabs.Letters = query.Length > 0 ? Array.Empty<char>() : Index.Alphabetical().Select(g => g.Letter).ToList();
        _tabs.Visible = _page == Page.AllApps && query.Length == 0 && _tabs.Letters.Count > 0;
        _tabs.Active = _apps.Count > 0 && query.Length == 0 ? LetterOf(_apps[0]) : '\0';
        _empty.Text = _apps.Count > 0 ? string.Empty
            : Services.Apps.Failed && Index.Count == 0 ? "The Start Menu could not be read."
            : !Services.Apps.HasLoaded ? "Reading the Start Menu…"
            : Index.Count == 0 ? "No programs were found in the Start Menu."
            : $"No program matches “{query}”. Try fewer letters, or clear the search to see every program.";
        _empty.Visible = _apps.Count == 0;
        if (Size.Width > 1) Layout();
        UpdateButtons();
        Root.RequestPaint();
    }

    private static char LetterOf(AppEntry app) => NameText.IndexLetter(app.Name);

    private void JumpToLetter(char letter)
    {
        var i = -1;
        for (var k = 0; k < _apps.Count; k++) if (LetterOf(_apps[k]) == letter) { i = k; break; }
        if (i < 0) return;
        _list.JumpTo(i);
        _tabs.Active = letter;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- doing things

    private void UpdateButtons()
    {
        var app = Selected;
        _open.Enabled = app is not null;
        _pinToggle.Enabled = app is not null;
        var pinned = app is not null && Services.Drawer.IsPinned(app);
        _pinToggle.Text = pinned ? "Unpin from drawer" : "Pin to drawer";
        _pinToggle.Glyph = pinned ? Glyph.Unpin : Glyph.Pin;
        _pinToggle.Name = _pinToggle.Text;
        Root.RequestPaint();
    }

    private void Start(int index)
    {
        if (index < 0 || index >= _apps.Count) return;
        StartProgram(_apps[index], Services.Settings.Current.Bookshelf.CloseWhenLaunching);
    }

    private void TogglePin()
    {
        var app = Selected;
        if (app is null) return;
        if (Services.Drawer.IsPinned(app))
        {
            Services.Drawer.Unpin(app);
            Say("Removed " + app.Name + " from the drawer.");
        }
        else if (Services.Drawer.Pin(app))
        {
            Services.Actions.Sound(DeskSound.Drawer);
            Say("Pinned " + app.Name + " to the drawer.");
        }
        else Say($"The drawer holds at most {Core.Data.DrawerStore.MaxPinned} programs. Unpin one first.", Tone.Danger);
        UpdateButtons();
    }

    protected override bool HandleKey(KeyEvent e)
    {
        if (!e.Down) return false;
        if (e.VirtualKey == Keys.F && Keys.Ctrl(e) && AllAppsAllowed)
        {
            ShowAllApps(_page == Page.AllApps ? _search.Text : string.Empty);
            return true;
        }
        switch (_page)
        {
            case Page.Shelf when e.VirtualKey is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Home or Keys.End:
                return MoveAmongSpines(e.VirtualKey);
            case Page.AllApps when e.VirtualKey == Keys.Down && Root.Focused == _search && _apps.Count > 0:
                if (_list.SelectedIndex < 0) _list.Select(0);
                Root.Focus(_list);
                return true;
            case Page.AllApps when e.VirtualKey == Keys.Up && Root.Focused == _list && _list.SelectedIndex == 0:
                Root.Focus(_search);
                return true;
            case Page.AllApps when e.VirtualKey is Keys.Left or Keys.Right && Root.Focused == _list && _tabs.Visible:
                Root.Focus(_tabs);
                return true;
        }
        return false;
    }

    private bool MoveAmongSpines(int key)
    {
        var current = _spines.FindIndex(s => s == Root.Focused);
        if (current < 0) return false;
        var perRow = Math.Max(1, (_spines.Count + 1) / 2);
        var next = key switch
        {
            Keys.Left => current - 1,
            Keys.Right => current + 1,
            Keys.Up => current - perRow,
            Keys.Down => current + perRow,
            Keys.Home => 0,
            _ => _spines.Count - 1,
        };
        if (key == Keys.Down && next >= _spines.Count) next = _spines.Count - 1;
        next = Math.Clamp(next, 0, _spines.Count - 1);
        if (next == current) return true;
        Root.Focus(_spines[next]);
        return true;
    }

    /// <summary>Typing anywhere on the shelf or in a binder starts a search of every program (as in the Start Menu).</summary>
    protected override bool HandleText(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Any(char.IsControl) || !AllAppsAllowed) return false;
        if (_page != Page.AllApps)
        {
            ShowAllApps(string.Empty);
            return _search.OnText(text, Ui);
        }
        if (Root.Focused != _search)
        {
            Root.Focus(_search, announce: false);
            return _search.OnText(text, Ui);
        }
        return false;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- layout

    protected override void Layout()
    {
        // the case stands on the desk: room below it for its own shadow, two side posts, a top board that carries the title and a bottom board
        _cabinet = new RectF(Px(8f), Px(10f), Math.Max(1f, Size.Width - Px(16f)), Math.Max(1f, Size.Height - Px(10f) - Px(26f)));
        var post = Px(26f);
        _interior = RectF.FromLtrb(_cabinet.X + post, _cabinet.Y + Px(8f), Math.Max(_cabinet.X + post + 1f, _cabinet.Right - post), Math.Max(_cabinet.Y + Px(9f), _cabinet.Bottom - Px(24f)));
        _plan = null;
        var body = LayoutFrame(Lay.Inset(_interior, Px(16f), Px(12f)));
        _header = new RectF(_cabinet.X, _cabinet.Y, _cabinet.Width, Math.Max(Px(20f), body.Y - Px(6f) - _cabinet.Y));
        _base = RectF.FromLtrb(_cabinet.X, Math.Min(_cabinet.Bottom - Px(8f), _interior.Bottom - Px(4f)), _cabinet.Right, _cabinet.Bottom);
        var rowH = Math.Max(Px(38f), Ui.LineHeight(Theme.Sans, 14f) + Px(14f));
        var gap = Px(8f);

        if (_page == Page.Shelf)
        {
            var footer = AllAppsAllowed ? rowH : 0f;
            var shelves = new RectF(body.X, body.Y, body.Width, Math.Max(1f, body.Height - footer - (footer > 0 ? gap : 0f)));
            var rows = Lay.Rows(shelves, Px(10f), -1, -1);
            var plankH = Math.Max(Px(12f), Px(14f));
            _planks = new[] { new RectF(rows[0].X - Px(10f), rows[0].Bottom - plankH, rows[0].Width + Px(20f), plankH), new RectF(rows[1].X - Px(10f), rows[1].Bottom - plankH, rows[1].Width + Px(20f), plankH) };
            var perRow = (_spines.Count + 1) / 2;
            for (var r = 0; r < 2; r++)
            {
                var first = r * perRow;
                var n = Math.Min(perRow, _spines.Count - first);
                var spineW = Math.Min(Px(122f), (rows[r].Width - (perRow - 1) * Px(10f)) / perRow);
                var spineH = Math.Max(Px(60f), rows[r].Height - plankH - Px(16f));
                var total = n * spineW + (n - 1) * Px(10f);
                var x = rows[r].X + (rows[r].Width - total) / 2f;
                for (var i = 0; i < n; i++)
                {
                    _spines[first + i].Bounds = new RectF(x, rows[r].Bottom - plankH - spineH, spineW, spineH);
                    x += spineW + Px(10f);
                }
            }
            _shelfEmpty.Bounds = new RectF(shelves.X + Px(40f), shelves.Y + shelves.Height * 0.3f, Math.Max(1f, shelves.Width - Px(80f)), Math.Max(1f, shelves.Height * 0.4f));
            var foot = new RectF(body.X, body.Bottom - footer, body.Width, footer);
            _allApps.Bounds = new RectF(foot.Right - Px(180f), foot.Y, Px(180f), foot.Height);
            _shelfHint.Bounds = new RectF(foot.X, foot.Y, Math.Max(1f, foot.Width - Px(196f)), foot.Height);
            _pageRect = new RectF(0, 0, 0, 0);
            return;
        }

        _planks = Array.Empty<RectF>();
        _pageRect = Lay.Inset(body, Px(8f));
        var leftMargin = Px(_page == Page.Binder ? 34f : 30f);
        var page = RectF.FromLtrb(_pageRect.X + leftMargin, _pageRect.Y + Px(14f), _pageRect.Right - Px(16f), _pageRect.Bottom - Px(12f));
        var actions = new RectF(page.X, page.Bottom - rowH, page.Width, rowH);
        var cols = Lay.Cols(actions, gap, Px(150f), -1, Px(190f), Px(110f));
        _back.Bounds = cols[0];
        _pinToggle.Bounds = cols[2];
        _open.Bounds = cols[3];
        var above = RectF.FromLtrb(page.X, page.Y, page.Right, actions.Y - gap);
        if (_page == Page.Binder)
        {
            _grid.Bounds = above;
            _empty.Bounds = new RectF(above.X + Px(8f), above.Y + Px(8f), Math.Max(1f, above.Width - Px(16f)), Math.Max(1f, above.Height - Px(16f)));
        }
        else
        {
            _search.Bounds = new RectF(above.X, above.Y, above.Width, rowH);
            var listArea = RectF.FromLtrb(above.X, above.Y + rowH + gap, above.Right, above.Bottom);
            var tabW = _tabs.Visible ? Px(36f) : 0f;
            _tabs.Bounds = new RectF(listArea.Right - tabW, listArea.Y, tabW, listArea.Height);
            _list.Bounds = new RectF(listArea.X, listArea.Y, Math.Max(1f, listArea.Width - tabW - (tabW > 0 ? Px(6f) : 0f)), listArea.Height);
            _empty.Bounds = new RectF(listArea.X + Px(8f), listArea.Y + Px(8f), Math.Max(1f, listArea.Width - Px(16f)), Math.Max(1f, listArea.Height - Px(16f)));
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- painting

    private void EnsureWood()
    {
        if (_frameWood is not null && _woodSize == (Size.Width, Size.Height)) return;
        _woodSize = (Size.Width, Size.Height);
        var s = Services.Settings.Current.Room;
        var ppcm = 22f * Math.Max(0.6f, Ui.Scale);
        _frameWood = WoodSwatch.Render(Size.Width, Size.Height, ppcm, s.Seed, (float)s.WoodTone, (float)s.Grain, GrainDirection.Vertical, 1.15f, 0.8f);
        _backWood = WoodSwatch.Render((int)Math.Ceiling(_interior.Width), (int)Math.Ceiling(_interior.Height), ppcm, s.Seed + 11, (float)s.WoodTone * 0.8f, (float)s.Grain, GrainDirection.Vertical, 1.0f, 0.7f, 0.55f);
        _plankWood = WoodSwatch.Render(Size.Width, (int)Math.Ceiling(Px(16f)), ppcm, s.Seed + 5, (float)s.WoodTone, (float)s.Grain, GrainDirection.Horizontal, 1.25f, 0.85f, 1.0f);
    }

    protected override void PaintBackdrop(Canvas canvas)
    {
        var t = Theme;
        var radius = Px(14f);
        if (t.HighContrast)
        {
            canvas.FillRoundRect(Area, radius, Ui.Brush(t.Paper));
            Ui.StrokeRound(canvas, Area, 14f, 2f, t.Ink);
            foreach (var plank in _planks) canvas.FillRect(plank, Ui.Brush(t.Ink));
            if (_page != Page.Shelf) { Ui.FillRound(canvas, _pageRect, 6f, t.Paper); Ui.StrokeRound(canvas, _pageRect, 6f, 2f, t.Ink); }
            return;
        }
        // the bookcase is a solid 3D piece, drawn once in the background and kept; until it has come the flat drawing below stands in
        var shelf = _page == Page.Shelf;
        foreach (var spine in _spines) spine.Mounted = false;
        _plan ??= MakePlan();
        var plan = _plan;
        if (Furniture(plan.Signature(), () => BookcaseSet.Create(plan)) is { } shot)
        {
            ShowShot(canvas, shot);
            if (shelf) foreach (var spine in _spines) spine.Mounted = true;
            else PaintPage(canvas);
            return;
        }

        EnsureWood();
        canvas.FillRoundRect(Area, radius, PanelArt.PictureBrush(_frameWood!, 0, 0));
        Ui.StrokeRound(canvas, Area, 14f, 1.5f, t.WoodDark);
        canvas.StrokeRoundRect(Area.Inflate(-Px(1.5f)), radius - Px(1.5f), Math.Max(1f, Px(1f)), Ui.Brush(Rgba.White), 0.14f);
        canvas.FillRoundRect(_interior, Px(8f), PanelArt.PictureBrush(_backWood!, (int)_interior.X, (int)_interior.Y));
        canvas.StrokeRoundRect(_interior.Inflate(-Px(1f)), Px(8f), Px(2f), Ui.Brush(Rgba.Black), 0.5f);

        foreach (var plank in _planks)
        {
            canvas.DropShadow(plank, Px(2f), 0f, Px(4f), Px(8f), Rgba.Black.WithAlpha(0.6f));
            canvas.FillRoundRect(plank, Px(2f), PanelArt.PictureBrush(_plankWood!, (int)plank.X, (int)plank.Y - 0));
            canvas.FillRect(new RectF(plank.X, plank.Y, plank.Width, Math.Max(1f, Px(1.5f))), Ui.Brush(Rgba.White), 0.3f);
        }

        if (_page == Page.Shelf) return;
        PaintPage(canvas);
    }

    /// <summary>Where the parts of the case are on this panel's picture, for the 3D furniture to be built round them.</summary>
    private BookcasePlan MakePlan()
    {
        var shelf = _page == Page.Shelf;
        var binders = shelf ? _spines.Select(s => s.Bounds).ToArray() : Array.Empty<RectF>();
        return new BookcasePlan
        {
            Width = Size.Width,
            Height = Size.Height,
            Scale = Ui.Scale,
            Cabinet = _cabinet,
            Header = _header,
            Base = _base,
            Opening = RectF.FromLtrb(_interior.X, _header.Bottom, _interior.Right, _base.Y),
            Planks = shelf ? _planks : Array.Empty<RectF>(),
            Binders = binders,
            Plates = binders.Select(r => BinderSpine.PlateOf(Ui, r)).ToArray(),
            Covers = shelf ? _spines.Select(s => { var c = BinderSpine.Colour(s.Category); return StageMaterials.Linear(c.R, c.G, c.B); }).ToArray() : Array.Empty<Vector3>(),
            Wood = RoomWood(),
        };
    }

    private void PaintPage(Canvas canvas)
    {
        var t = Theme;
        if (_page == Page.Binder)
        {
            // the fan of pages behind the top one
            var centre = _pageRect.Center;
            foreach (var (angle, dx, dy, shade) in new[] { (3.4f, 6f, 4f, 0.86f), (-2.6f, -4f, 6f, 0.92f), (1.3f, 3f, 2f, 0.97f) })
            {
                var fan = Rotated(centre + new Vector2(Px(dx), Px(dy)), _pageRect.Width - Px(4f), _pageRect.Height - Px(4f), angle * MathF.PI / 180f);
                canvas.Fill(fan, Ui.Brush(t.Paper.Scaled(shade)));
                canvas.Stroke(fan, Math.Max(1f, Px(1f)), Ui.Brush(t.Rule));
            }
        }
        canvas.DropShadow(_pageRect, Px(6f), 0f, Px(3f), Px(8f), Rgba.Black.WithAlpha(0.5f));
        var paper = Brush.Linear(new Vector2(_pageRect.X, 0), new Vector2(_pageRect.Right, 0), (0f, t.PaperShade), (0.05f, t.Paper), (1f, Rgba.Lerp(t.Paper, Rgba.White, 0.2f)));
        canvas.FillRoundRect(_pageRect, Px(6f), paper);
        Ui.StrokeRound(canvas, _pageRect, 6f, 1f, t.Rule);

        if (_page == Page.Binder)
        {
            // three binder rings through the left edge
            for (var i = 0; i < 3; i++)
            {
                var y = _pageRect.Y + _pageRect.Height * (0.2f + i * 0.3f);
                var ring = new RectF(_pageRect.X - Px(8f), y - Px(14f), Px(22f), Px(28f));
                canvas.StrokeRoundRect(ring, Px(10f), Math.Max(2f, Px(3f)), Ui.Brush(Rgba.FromHex(0x9A9A94)));
                canvas.FillCircle(_pageRect.X + Px(6f), y, Px(3.5f), Ui.Brush(Rgba.FromHex(0x55554F)));
            }
        }
        else
        {
            // the spine of the index book with its stitching
            var spine = new RectF(_pageRect.X, _pageRect.Y, Px(18f), _pageRect.Height);
            var leather = BinderSpine.Colour(AppCategory.Games);
            canvas.FillRoundRect(spine, Px(6f), Brush.Linear(new Vector2(spine.X, 0), new Vector2(spine.Right, 0), (0f, leather.Scaled(0.7f)), (1f, leather.Scaled(1.15f))));
            for (var y = spine.Y + Px(14f); y < spine.Bottom - Px(10f); y += Px(14f)) canvas.FillRect(new RectF(spine.X + Px(8f), y, Px(2f), Px(7f)), Ui.Brush(t.Brass), 0.9f);
        }
    }

    private static VectorPath Rotated(Vector2 centre, float w, float h, float angle)
    {
        var c = MathF.Cos(angle);
        var s = MathF.Sin(angle);
        Vector2 P(float x, float y) => centre + new Vector2(x * c - y * s, x * s + y * c);
        var a = P(-w / 2, -h / 2);
        var b = P(w / 2, -h / 2);
        var d = P(w / 2, h / 2);
        var e = P(-w / 2, h / 2);
        var path = new VectorPath();
        path.MoveTo(a.X, a.Y);
        path.LineTo(b.X, b.Y);
        path.LineTo(d.X, d.Y);
        path.LineTo(e.X, e.Y);
        return path.Close();
    }

    private void PaintBinderCell(Canvas canvas, UiContext ui, int index, RectF cell, bool selected, bool hovered)
    {
        if (index >= _apps.Count) return;
        var app = _apps[index];
        var size = ui.Px(48f);
        var icon = new RectF(cell.X + (cell.Width - size) / 2f, cell.Y + ui.Px(9f), size, size);
        var picture = Services.Apps.Icon(app, (int)Math.Round(size));
        if (picture is not null) canvas.DrawScaled(picture, icon.Rounded());
        else PanelArt.LetterTile(canvas, ui, icon, app.Name);
        if (Services.Drawer.IsPinned(app)) Glyphs.Draw(canvas, Glyph.Pin, new RectF(icon.Right - ui.Px(6f), icon.Y - ui.Px(4f), ui.Px(16f), ui.Px(16f)), ui.Theme.Accent);
        ui.DrawWrapped(canvas, app.Name, ui.Theme.Sans, 12f, new RectF(cell.X + ui.Px(5f), icon.Bottom + ui.Px(6f), cell.Width - ui.Px(10f), cell.Bottom - icon.Bottom - ui.Px(8f)), ui.Theme.Ink, 1.15f, 2, TextAlign.Center);
    }

    private void PaintAllAppsRow(Canvas canvas, UiContext ui, int index, RectF row, bool selected, bool hovered)
    {
        if (index >= _apps.Count) return;
        var app = _apps[index];
        var t = ui.Theme;
        var alphabetical = _search.Text.Trim().Length == 0;
        var gutter = alphabetical ? ui.Px(40f) : ui.Px(8f);
        if (alphabetical && (index == 0 || LetterOf(_apps[index - 1]) != LetterOf(app)))
            ui.DrawText(canvas, LetterOf(app).ToString(), t.SerifBold, 20f, new RectF(row.X + ui.Px(10f), row.Y, ui.Px(28f), row.Height), t.Accent, TextAlign.Center);
        var size = Math.Min(row.Height - ui.Px(10f), ui.Px(30f));
        var icon = new RectF(row.X + gutter + ui.Px(4f), row.Y + (row.Height - size) / 2f, size, size);
        var picture = Services.Apps.Icon(app, (int)Math.Round(size));
        if (picture is not null) canvas.DrawScaled(picture, icon.Rounded());
        else PanelArt.LetterTile(canvas, ui, icon, app.Name);
        var right = row.Right - ui.Px(12f);
        var binder = AppCategories.Title(Index.CategoryOf(app));
        var binderW = Math.Min(ui.Px(140f), ui.TextWidth(t.Sans, 12f, binder) + ui.Px(6f));
        ui.DrawText(canvas, binder, t.Sans, 12f, new RectF(right - binderW, row.Y, binderW, row.Height), t.InkSoft, TextAlign.Right);
        var pinned = Services.Drawer.IsPinned(app);
        var nameRight = right - binderW - ui.Px(10f) - (pinned ? ui.Px(20f) : 0f);
        if (pinned) Glyphs.Draw(canvas, Glyph.Pin, new RectF(right - binderW - ui.Px(26f), row.Y + (row.Height - ui.Px(14f)) / 2f, ui.Px(14f), ui.Px(14f)), t.Accent);
        var nameX = icon.Right + ui.Px(12f);
        ui.DrawText(canvas, app.Name, t.Sans, 14f, new RectF(nameX, row.Y, Math.Max(1f, nameRight - nameX), row.Height), t.Ink);
    }
}

/// <summary>One binder standing on the shelf: a coloured spine with a label plate. It rises a little when pointed at or when it has the keyboard.</summary>
internal sealed class BinderSpine : Widget
{
    public BinderSpine(AppCategory category) { Category = category; }

    public AppCategory Category { get; }
    public int Count { get; set; }

    /// <summary>True while the case's 3D picture shows this binder (its cover, bands and label plate): only the writing, and a glow or a shading, are drawn here.</summary>
    public bool Mounted { get; set; }

    /// <summary>The label plate on a binder whose front is <paramref name="r"/>.</summary>
    public static RectF PlateOf(UiContext ui, RectF r)
    {
        var plateH = Math.Min(r.Height * 0.5f, ui.Px(62f));
        return new RectF(r.X + ui.Px(7f), r.Y + Math.Min(ui.Px(26f), r.Height * 0.14f), r.Width - ui.Px(14f), plateH);
    }
    public string Title => AppCategories.Title(Category);
    public event Action? Opened;

    public override string Role => "button";
    protected override string DefaultName => Count == 0 ? Title + ", empty" : Count == 1 ? Title + ", 1 program" : $"{Title}, {Count} programs";
    public override bool Focusable => true;
    protected override bool Hittable => true;
    public override CursorKind Cursor => CursorKind.Hand;

    public static Rgba Colour(AppCategory c) => c switch
    {
        AppCategory.Accessories => Rgba.FromHex(0x7A3E2B),
        AppCategory.Development => Rgba.FromHex(0x2F4F6E),
        AppCategory.Internet => Rgba.FromHex(0x2F5D62),
        AppCategory.Multimedia => Rgba.FromHex(0x6B3F63),
        AppCategory.Productivity => Rgba.FromHex(0x3E6B3A),
        AppCategory.SystemTools => Rgba.FromHex(0x55504A),
        AppCategory.Utilities => Rgba.FromHex(0x8A5A1F),
        AppCategory.Games => Rgba.FromHex(0x7B2D3A),
        _ => Rgba.FromHex(0x484848),
    };

    public override bool OnPointer(PointerEvent e, UiContext ui)
    {
        if (e.Button != PointerButton.Left && e.Kind != PointerKind.Move) return false;
        switch (e.Kind)
        {
            case PointerKind.Down:
            case PointerKind.DoubleClick:
            case PointerKind.Move:
                return true;
            case PointerKind.Up:
                if (Bounds.Contains(e.X, e.Y)) Opened?.Invoke();
                return true;
        }
        return false;
    }

    public override bool OnKey(KeyEvent e, UiContext ui)
    {
        if (e.VirtualKey is not (Keys.Enter or Keys.Space)) return false;
        if (e.Down && !e.Repeat) Opened?.Invoke();
        return true;
    }

    protected override void PaintSelf(Canvas canvas, UiContext ui)
    {
        var t = ui.Theme;
        var raised = (Hovered || Focused) && !Mounted ? ui.Px(8f) : 0f;
        var r = new RectF(Bounds.X, Bounds.Y - raised, Bounds.Width, Bounds.Height);
        var op = Count == 0 ? 0.72f : 1f;
        var plate = PlateOf(ui, r);
        if (Mounted && !t.HighContrast)
        {
            // the binder is solid in the picture: pointing at it lights it, and one with nothing in it is shaded down
            canvas.PushClip(r.Outer());
            if (Count == 0) canvas.FillRoundRect(r, ui.Px(6f), ui.Brush(Rgba.Black), 0.34f);
            if (Hovered || Focused) canvas.FillRoundRect(r, ui.Px(6f), Brush.Linear(new Vector2(0, r.Y), new Vector2(0, r.Bottom), (0f, Rgba.White.WithAlpha(0.30f)), (1f, Rgba.White.WithAlpha(0.06f))));
            canvas.PopClip();
        }
        else if (t.HighContrast)
        {
            ui.FillRound(canvas, r, 5f, t.Paper);
            ui.StrokeRound(canvas, r, 5f, 2f, t.Ink);
        }
        else
        {
            var colour = Colour(Category);
            canvas.DropShadow(r, ui.Px(5f), ui.Px(3f), ui.Px(2f), ui.Px(8f), Rgba.Black.WithAlpha(0.55f));
            canvas.FillRoundRect(r, ui.Px(5f), Brush.Linear(new Vector2(r.X, 0), new Vector2(r.Right, 0), (0f, colour.Scaled(1.22f)), (0.5f, colour), (1f, colour.Scaled(0.68f))), op);
            var line = Math.Max(1f, ui.Px(1.5f));
            foreach (var y in new[] { r.Y + ui.Px(10f), r.Y + ui.Px(14f), r.Bottom - ui.Px(14f), r.Bottom - ui.Px(10f) })
                canvas.FillRect(new RectF(r.X + ui.Px(4f), y, r.Width - ui.Px(8f), line), ui.Brush(t.Brass), 0.85f * op);
            ui.FillRound(canvas, plate, 3f, t.Paper, op);
            ui.StrokeRound(canvas, plate, 3f, 1f, t.Brass, op);
        }
        var inner = Lay.Inset(plate, ui.Px(4f), ui.Px(4f));
        var textColor = t.Ink;
        var heading = ui.DrawWrapped(canvas, Title, t.SerifBold, 12.5f, new RectF(inner.X, inner.Y, inner.Width, inner.Height), textColor, 1.1f, 2, TextAlign.Center);
        var count = Count == 0 ? "empty" : Count == 1 ? "1 program" : Count + " programs";
        ui.DrawText(canvas, count, t.Sans, 11f, new RectF(inner.X, inner.Y + heading + ui.Px(2f), inner.Width, Math.Max(1f, inner.Bottom - inner.Y - heading - ui.Px(2f))), t.InkSoft, TextAlign.Center, VAlign.Top);
        if (Focused && Root is { } root && root.FocusRingsVisible) ui.FocusRing(canvas, r, 6f);
    }
}

/// <summary>The thumb index down the edge of the ALL APPS book: one tab for each letter that has programs. Pointing at a tab (or arrowing along them) turns to that letter.</summary>
internal sealed class ThumbTabs : Widget
{
    private IReadOnlyList<char> _letters = Array.Empty<char>();

    public IReadOnlyList<char> Letters
    {
        get => _letters;
        set { _letters = value; Invalidate(); }
    }

    public char Active { get; set; }
    public event Action<char>? Chosen;

    public override string Role => "tab list";
    public override string ValueText => Active == '\0' ? string.Empty : Active.ToString();
    public override bool Focusable => true;
    protected override bool Hittable => true;
    public override CursorKind Cursor => CursorKind.Hand;

    private float TabHeight(UiContext ui) => _letters.Count == 0 ? 0f : Math.Min(Bounds.Height / _letters.Count, ui.Px(30f));

    private int TabAt(float y, UiContext ui)
    {
        var h = TabHeight(ui);
        if (h <= 0f) return -1;
        var i = (int)Math.Floor((y - Bounds.Y) / h);
        return i >= 0 && i < _letters.Count ? i : -1;
    }

    private void Choose(int index)
    {
        if (index < 0 || index >= _letters.Count) return;
        Active = _letters[index];
        Invalidate();
        Chosen?.Invoke(Active);
    }

    public override bool OnPointer(PointerEvent e, UiContext ui)
    {
        if (e.Button != PointerButton.Left && e.Kind != PointerKind.Move) return false;
        switch (e.Kind)
        {
            case PointerKind.Down:
            case PointerKind.DoubleClick:
                Choose(TabAt(e.Y, ui));
                return true;
            case PointerKind.Move when e.Button == PointerButton.Left || Pressed:
                Choose(TabAt(e.Y, ui));
                return true;
            case PointerKind.Move:
            case PointerKind.Up:
                return true;
        }
        return false;
    }

    public override bool OnKey(KeyEvent e, UiContext ui)
    {
        if (!e.Down || _letters.Count == 0) return false;
        var i = Math.Max(0, _letters.ToList().IndexOf(Active));
        switch (e.VirtualKey)
        {
            case Keys.Up: Choose(Math.Max(0, i - 1)); return true;
            case Keys.Down: Choose(Math.Min(_letters.Count - 1, i + 1)); return true;
            case Keys.Home: Choose(0); return true;
            case Keys.End: Choose(_letters.Count - 1); return true;
        }
        return false;
    }

    protected override void PaintSelf(Canvas canvas, UiContext ui)
    {
        var t = ui.Theme;
        var h = TabHeight(ui);
        for (var i = 0; i < _letters.Count; i++)
        {
            var active = _letters[i] == Active;
            var tab = new RectF(Bounds.X + (active ? 0f : ui.Px(6f)), Bounds.Y + i * h + ui.Px(1f), Bounds.Width - (active ? 0f : ui.Px(6f)), Math.Max(1f, h - ui.Px(2f)));
            ui.FillRound(canvas, tab, 5f, active ? t.Accent : t.PaperShade);
            ui.StrokeRound(canvas, tab, 5f, 1f, active ? t.Accent : t.FieldRule);
            ui.DrawText(canvas, _letters[i].ToString(), active ? t.SansBold : t.Sans, Math.Clamp(h / ui.Scale * 0.5f, 9f, 14f), tab, active ? t.OnAccent : t.Ink, TextAlign.Center);
        }
        if (Focused && Root is { } root && root.FocusRingsVisible) ui.FocusRing(canvas, Bounds, 6f);
    }
}
