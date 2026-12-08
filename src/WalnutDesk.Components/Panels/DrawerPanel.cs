using System.Numerics;
using WalnutDesk.Components.Ui;
using WalnutDesk.Core.Apps;
using WalnutDesk.Core.Data;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.Windows;
using WalnutDesk.Rendering.Drawing;
using WalnutDesk.Rendering.Materials;
using WalnutDesk.Rendering.Stage.Furniture;
using WalnutDesk.Rendering.Text;
using WalnutDesk.Settings;

namespace WalnutDesk.Components.Panels;

/// <summary>
/// The drawer: the programs the person pinned and the windows folded onto the desk. A drawer in a walnut frame with a felt bed and a brass pull. Pinned programs start
/// only if the Start Menu still lists them, so a pin can never be turned into something else. "Add programs" opens a list of the Start Menu to pin from.
/// </summary>
public sealed class DrawerPanel : PanelBase
{
    private enum View { Drawer, Picker }

    private readonly Label _foldedTitle = new("Folded on the desk") { Font = LabelFont.SerifBold, SizeDp = 16f, Tone = Tone.OnDark };
    private readonly Label _pinnedTitle = new("Pinned programs") { Font = LabelFont.SerifBold, SizeDp = 16f, Tone = Tone.OnDark };
    private readonly Label _foldedEmpty = new() { Wrap = true, SizeDp = 13f, Tone = Tone.OnDark, Text = "No windows are folded. A window you fold waits here until you open it." };
    private readonly Label _pinnedEmpty = new() { Wrap = true, SizeDp = 14f, Tone = Tone.OnDark, Text = "Nothing is pinned yet. Choose Add programs to pin the ones you use most." };
    private readonly IconGrid _folded = new() { Name = "Folded windows", CellWidthDp = 116f, CellHeightDp = 92f };
    private readonly IconGrid _pinned = new() { Name = "Pinned programs", CanReorder = true };
    private readonly Button _unfoldAll = new("Unfold all", style: ButtonStyle.OnDark) { SizeDp = 13f };
    private readonly Button _open = new("Open", style: ButtonStyle.OnDark);
    private readonly Button _earlier = new("Earlier", Glyph.ChevronLeft, ButtonStyle.OnDark) { Name = "Move earlier", Hint = "Control and Left arrow" };
    private readonly Button _later = new("Later", Glyph.ChevronRight, ButtonStyle.OnDark) { Name = "Move later", Hint = "Control and Right arrow" };
    private readonly Button _unpin = new("Unpin", Glyph.Unpin, ButtonStyle.OnDark) { Hint = "Delete" };
    private readonly Button _add = new("Add programs", Glyph.Plus, ButtonStyle.Primary) { Hint = "Control and N" };

    private readonly TextBox _search = new() { Name = "Search programs", Placeholder = "Search the Start Menu", SizeDp = 15f };
    private readonly ListBox _results = new() { Name = "Programs", RowHeightDp = 44f };
    private readonly Label _pickerHint = new() { SizeDp = 13f, Tone = Tone.OnDark, Text = "Choose a program and press Enter to pin it. Escape goes back to the drawer." };
    private readonly Label _pickerEmpty = new() { Wrap = true, SizeDp = 14f, Tone = Tone.OnDark };
    private readonly Button _pin = new("Pin to drawer", Glyph.Pin, ButtonStyle.Primary);
    private readonly Button _back = new("Back to drawer", Glyph.ChevronLeft, ButtonStyle.OnDark);

    private View _view = View.Drawer;
    private IReadOnlyList<AppEntry> _found = Array.Empty<AppEntry>();
    private RectF _outer, _felt, _board, _handle;
    private DrawerPlan? _plan;
    private PixelBuffer? _frameWood;
    private PixelBuffer? _boardWood;
    private (int W, int H) _woodSize;
    private bool _subscribed;

    public DrawerPanel(PanelServices services) : base(services, PanelId.Drawer, "Drawer")
    {
        HeaderOnDark = true;
        foreach (var w in new Widget[] { _foldedTitle, _pinnedTitle, _foldedEmpty, _pinnedEmpty, _folded, _pinned, _unfoldAll, _open, _earlier, _later, _unpin, _add, _search, _results, _pickerHint, _pickerEmpty, _pin, _back })
            Content.Add(w);
        _folded.SelectionColor = _pinned.SelectionColor = Theme.OnDark;
        _folded.PaintCell = PaintFolded;
        _folded.NameOf = i => i < Folds.Count ? Folds[i].Title : string.Empty;
        _pinned.PaintCell = PaintPinned;
        _pinned.NameOf = PinnedName;
        _folded.Activated += i => ReopenFolded(i);
        _pinned.Activated += i => LaunchPinned(i);
        _pinned.SelectionChanged += _ => UpdateButtons();
        _pinned.Moved += (from, to) =>
        {
            if (Services.Drawer.Move(from, to)) Say($"Moved {Pins[to].Name} to place {to + 1} of {Pins.Count}.");
        };
        _pinned.ExtraKey = PinnedKey;
        _unfoldAll.Clicked += UnfoldAll;
        _open.Clicked += () => LaunchPinned(_pinned.SelectedIndex);
        _earlier.Clicked += () => MoveSelected(-1);
        _later.Clicked += () => MoveSelected(1);
        _unpin.Clicked += UnpinSelected;
        _add.Clicked += () => SetView(View.Picker);
        _search.TextChanged += RefreshPicker;
        _search.Submitted += PinSelectedResult;
        _results.NameOf = i => i < _found.Count ? ResultName(_found[i]) : string.Empty;
        _results.PaintRow = PaintResult;
        _results.Activated += _ => PinSelectedResult();
        _pin.Clicked += PinSelectedResult;
        _back.Clicked += () => SetView(View.Drawer);
        SetView(View.Drawer, announce: false);
    }

    private IReadOnlyList<PinnedApp> Pins => Services.Drawer.Pinned;
    private IReadOnlyList<FoldedItem> Folds => Services.Folded.Items;

    public override SizeI PreferredSize(float scale, SizeI available) => FitTo(scale, available, 900f, 640f, 520f, 440f);

    // ------------------------------------------------------------------------------------------------------------------------------- life

    protected override void OnOpening()
    {
        Subscribe(true);
        _view = View.Drawer;
        _search.Text = string.Empty;
        if (!Services.Apps.HasLoaded) Services.Apps.Refresh();
        ApplyView();
        Refresh();
        Root.Focus(_pinned.Count > 0 ? _pinned : _add, announce: false);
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
            Services.Drawer.Changed += OnDataChanged;
            Services.Folded.Changed += OnDataChanged;
            Services.Apps.Changed += OnDataChanged;
            Services.Apps.IconsChanged += OnIcons;
            Services.Settings.Changed += OnSettings;
        }
        else
        {
            Services.Drawer.Changed -= OnDataChanged;
            Services.Folded.Changed -= OnDataChanged;
            Services.Apps.Changed -= OnDataChanged;
            Services.Apps.IconsChanged -= OnIcons;
            Services.Settings.Changed -= OnSettings;
        }
    }

    private void OnDataChanged() => Refresh();
    private void OnIcons() => Root.RequestPaint();
    private void OnSettings(DeskSettings before, DeskSettings after)
    {
        if (before.Drawer != after.Drawer) { Layout(); Root.RequestPaint(); }
    }

    private void Refresh()
    {
        var oldPinned = _pinned.SelectedIndex;
        _pinned.Count = Pins.Count;
        _folded.Count = Folds.Count;
        if (Pins.Count > 0) _pinned.Select(Math.Clamp(oldPinned, 0, Pins.Count - 1), notify: false);
        if (Folds.Count > 0 && _folded.SelectedIndex < 0) _folded.Select(0, notify: false);
        RefreshPicker();
        UpdateButtons();
        if (Size.Width > 1) Layout();
        Root.RequestPaint();
    }

    private void UpdateButtons()
    {
        var any = _pinned.SelectedIndex >= 0 && _pinned.SelectedIndex < Pins.Count;
        _open.Enabled = any;
        _unpin.Enabled = any;
        _earlier.Enabled = any && _pinned.SelectedIndex > 0;
        _later.Enabled = any && _pinned.SelectedIndex < Pins.Count - 1;
        _pin.Enabled = _results.SelectedIndex >= 0 && _results.SelectedIndex < _found.Count;
        Root.RequestPaint();
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the two views

    private void SetView(View view, bool announce = true)
    {
        _view = view;
        ApplyView();
        if (Size.Width > 1) Layout();
        if (view == View.Picker)
        {
            _search.Text = string.Empty;
            RefreshPicker();
            Root.Focus(_search, announce);
            Say(string.Empty);
        }
        else
        {
            Root.Focus(_pinned.Count > 0 ? _pinned : _add, announce);
        }
        Root.RequestPaint();
    }

    private void ApplyView()
    {
        var drawer = _view == View.Drawer;
        foreach (var w in new Widget[] { _foldedTitle, _pinnedTitle, _folded, _pinned, _unfoldAll, _open, _earlier, _later, _unpin, _add, _foldedEmpty, _pinnedEmpty }) w.Visible = drawer;
        foreach (var w in new Widget[] { _search, _results, _pickerHint, _pickerEmpty, _pin, _back }) w.Visible = !drawer;
        Root.CancelAction = drawer ? RequestClose : () => SetView(View.Drawer);
        TitleLabel.Text = drawer ? "Drawer" : "Add programs";
        TitleLabel.Name = TitleLabel.Text;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- doing things

    private AppEntry? Resolve(PinnedApp pin) => DrawerStore.Resolve(pin, Services.Apps.Index);

    private string PinnedName(int i)
    {
        if (i < 0 || i >= Pins.Count) return string.Empty;
        var pin = Pins[i];
        return Services.Apps.HasLoaded && !Services.Apps.Failed && Resolve(pin) is null ? pin.Name + ", not in the Start Menu any more" : pin.Name;
    }

    private void LaunchPinned(int index)
    {
        if (index < 0 || index >= Pins.Count) return;
        var pin = Pins[index];
        if (!Services.Apps.HasLoaded) { Say("Still reading the Start Menu. Try again in a moment."); return; }
        var app = Resolve(pin);
        if (app is null)
        {
            Say(Services.Apps.Failed ? "The Start Menu could not be read, so " + pin.Name + " cannot be started right now." : pin.Name + " is not in the Start Menu any more. Press Delete to unpin it.", Tone.Danger);
            return;
        }
        StartProgram(app, Services.Settings.Current.Drawer.CloseWhenLaunching);
    }

    private void ReopenFolded(int index)
    {
        if (index < 0 || index >= Folds.Count) return;
        var item = Folds[index];
        if (Services.Actions.ReopenFolded(item.Handle))
        {
            Services.Actions.Sound(DeskSound.Paper);
            Say("Unfolded " + TitleOrUntitled(item) + ".");
            if (Services.Settings.Current.Drawer.CloseWhenLaunching) RequestClose();
        }
        else Say(TitleOrUntitled(item) + " could not be unfolded. It may have been closed.", Tone.Danger);
    }

    private static string TitleOrUntitled(FoldedItem item) => string.IsNullOrWhiteSpace(item.Title) ? "the window" : item.Title;

    private void UnfoldAll()
    {
        var n = Services.Actions.RestoreAllWindows();
        Say(n == 0 ? "No windows were folded." : n == 1 ? "Unfolded 1 window." : $"Unfolded {n} windows.");
    }

    private void MoveSelected(int delta)
    {
        var from = _pinned.SelectedIndex;
        var to = from + delta;
        if (from < 0 || to < 0 || to >= Pins.Count) return;
        var name = Pins[from].Name;
        if (!Services.Drawer.Move(from, to)) return;
        _pinned.Select(to, notify: false);
        Say($"Moved {name} to place {to + 1} of {Pins.Count}.");
        UpdateButtons();
    }

    private void UnpinSelected()
    {
        var i = _pinned.SelectedIndex;
        if (i < 0 || i >= Pins.Count) return;
        var pin = Pins[i];
        if (!Services.Drawer.Unpin(pin)) return;
        Say("Removed " + pin.Name + " from the drawer.");
        if (Pins.Count > 0) _pinned.Select(Math.Min(i, Pins.Count - 1), notify: false);
        else Root.Focus(_add, announce: false);
        UpdateButtons();
    }

    private bool PinnedKey(KeyEvent e, int index)
    {
        switch (e.VirtualKey)
        {
            case Keys.Delete: UnpinSelected(); return true;
            case Keys.Left when Keys.Ctrl(e): MoveSelected(-1); return true;
            case Keys.Right when Keys.Ctrl(e): MoveSelected(1); return true;
        }
        return false;
    }

    protected override bool HandleKey(KeyEvent e)
    {
        if (!e.Down) return false;
        if (_view == View.Drawer)
        {
            if (e.VirtualKey == Keys.Insert || e.VirtualKey == Keys.N && Keys.Ctrl(e)) { SetView(View.Picker); return true; }
            return false;
        }
        if (e.VirtualKey == Keys.Down && Root.Focused == _search && _found.Count > 0)
        {
            if (_results.SelectedIndex < 0) _results.Select(0);
            Root.Focus(_results);
            return true;
        }
        return false;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the picker

    private void RefreshPicker()
    {
        var query = _search.Text.Trim();
        _found = Services.Apps.Index.Search(query);
        _results.Count = _found.Count;
        if (_found.Count > 0 && _results.SelectedIndex < 0) _results.Select(0, notify: false);
        _pickerEmpty.Text = _found.Count > 0 ? string.Empty
            : Services.Apps.Failed && Services.Apps.Index.Count == 0 ? "The Start Menu could not be read."
            : !Services.Apps.HasLoaded ? "Reading the Start Menu…"
            : Services.Apps.Index.Count == 0 ? "No programs were found in the Start Menu."
            : $"No program matches “{query}”.";
        _pickerEmpty.Visible = _view == View.Picker && _found.Count == 0;
        UpdateButtons();
    }

    private string ResultName(AppEntry app) => Services.Drawer.IsPinned(app) ? app.Name + ", already pinned" : app.Name;

    private void PinSelectedResult()
    {
        var i = _results.SelectedIndex;
        if (i < 0 || i >= _found.Count) { if (_found.Count > 0) i = 0; else return; }
        var app = _found[i];
        if (Services.Drawer.IsPinned(app)) { Say(app.Name + " is already in the drawer."); return; }
        if (Services.Drawer.Pin(app))
        {
            Services.Actions.Sound(DeskSound.Drawer);
            Say("Pinned " + app.Name + ".");
            _results.Invalidate();
        }
        else Say($"The drawer holds at most {DrawerStore.MaxPinned} programs. Unpin one first.", Tone.Danger);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- layout

    protected override void Layout()
    {
        // the drawer stands on the desk: a little room round it for its own shadow, walls about the felt, and the front board under it
        var wall = Px(24f);
        _outer = new RectF(Px(6f), Px(6f), Math.Max(1f, Size.Width - Px(12f)), Math.Max(1f, Size.Height - Px(6f) - Px(26f)));
        var boardH = Math.Max(Px(46f), Size.Height * 0.07f);
        _board = new RectF(_outer.X, _outer.Bottom - boardH, _outer.Width, boardH);
        _felt = RectF.FromLtrb(_outer.X + wall, _outer.Y + wall * 0.75f, _outer.Right - wall, Math.Max(_outer.Y + wall * 0.75f + 1f, _board.Y - Px(8f)));
        var handleW = Math.Min(_board.Width * 0.3f, Px(190f));
        var handleH = Math.Min(boardH * 0.34f, Px(14f));
        _handle = new RectF(_board.X + (_board.Width - handleW) / 2f, _board.Y + (_board.Height - handleH) / 2f, handleW, handleH);
        _plan = null;

        var body = LayoutFrame(Lay.Inset(_felt, Px(16f), Px(12f)));
        var rowH = Math.Max(Px(38f), Ui.LineHeight(Theme.Sans, 14f) + Px(14f));
        var gap = Px(8f);

        if (_view == View.Picker)
        {
            var rows = Lay.Rows(body, gap, rowH, Ui.LineHeight(Theme.Sans, 13f), -1, rowH);
            _search.Bounds = rows[0];
            _pickerHint.Bounds = rows[1];
            _results.Bounds = rows[2];
            _pickerEmpty.Bounds = new RectF(rows[2].X + Px(8f), rows[2].Y + Px(8f), Math.Max(1f, rows[2].Width - Px(16f)), Math.Max(1f, rows[2].Height - Px(16f)));
            var cols = Lay.Cols(rows[3], gap, -1, Px(170f), Px(160f));
            _pin.Bounds = cols[1];
            _back.Bounds = cols[2];
            return;
        }

        var titleH = Math.Max(Px(26f), Ui.LineHeight(Theme.SerifBold, 16f));
        var cellH = Ui.Px(_folded.CellHeightDp) * Math.Max(1f, Theme.TextScale * 0.9f);
        var foldedBody = Folds.Count == 0 ? Math.Max(Px(32f), Ui.WrappedHeight(_foldedEmpty.Text, Theme.Sans, 13f, Math.Max(10f, body.Width)) + Px(4f))
            : Math.Min(cellH * (Folds.Count > Math.Max(1, (int)(body.Width / Px(_folded.CellWidthDp))) ? 2 : 1) + Px(4f), body.Height * 0.38f);
        var parts = Lay.Rows(body, gap, titleH, foldedBody, titleH, -1, rowH);
        _foldedTitle.Bounds = new RectF(parts[0].X, parts[0].Y, Math.Max(1f, parts[0].Width - Px(130f)), parts[0].Height);
        _unfoldAll.Bounds = new RectF(parts[0].Right - Px(120f), parts[0].Y, Px(120f), parts[0].Height);
        _unfoldAll.Visible = Folds.Count > 1;
        _folded.Bounds = parts[1];
        _foldedEmpty.Bounds = parts[1];
        _foldedEmpty.Visible = Folds.Count == 0;
        _folded.Visible = Folds.Count > 0;
        _pinnedTitle.Bounds = parts[2];
        var iconDp = Services.Settings.Current.Drawer.IconSize;
        _pinned.CellWidthDp = Math.Max(92f, iconDp + 36f);
        _pinned.CellHeightDp = iconDp + 54f;
        _pinned.Bounds = parts[3];
        _pinnedEmpty.Bounds = new RectF(parts[3].X + Px(4f), parts[3].Y + Px(4f), Math.Max(1f, parts[3].Width - Px(8f)), Math.Max(1f, parts[3].Height - Px(8f)));
        _pinnedEmpty.Visible = Pins.Count == 0;
        _pinned.Visible = Pins.Count > 0;
        var buttons = Lay.Cols(parts[4], gap, -1, -1, -1, -1, -1.3f);
        _open.Bounds = buttons[0];
        _earlier.Bounds = buttons[1];
        _later.Bounds = buttons[2];
        _unpin.Bounds = buttons[3];
        _add.Bounds = buttons[4];
    }

    // ------------------------------------------------------------------------------------------------------------------------------- painting

    private void EnsureWood()
    {
        if (_frameWood is not null && _woodSize == (Size.Width, Size.Height)) return;
        _woodSize = (Size.Width, Size.Height);
        var settings = Services.Settings.Current.Room;
        var ppcm = 22f * Math.Max(0.6f, Ui.Scale);
        _frameWood = WoodSwatch.Render(Size.Width, Size.Height, ppcm, settings.Seed, (float)settings.WoodTone, (float)settings.Grain, GrainDirection.Vertical, 1.15f, 0.8f);
        _boardWood = WoodSwatch.Render((int)Math.Ceiling(_board.Width), (int)Math.Ceiling(_board.Height), ppcm, settings.Seed + 3, (float)settings.WoodTone, (float)settings.Grain, GrainDirection.Horizontal, 1.2f, 0.82f);
    }

    protected override void PaintBackdrop(Canvas canvas)
    {
        var t = Theme;
        var radius = Px(14f);
        if (t.HighContrast)
        {
            canvas.FillRoundRect(Area, radius, Ui.Brush(t.Paper));
            Ui.StrokeRound(canvas, Area, 14f, 2f, t.Ink);
            Ui.StrokeRound(canvas, _felt, 8f, 2f, t.Ink);
            Ui.StrokeRound(canvas, _board, 6f, 2f, t.Ink);
            PanelArt.BrassBar(canvas, Ui, _handle, t.Brass);
            return;
        }
        // the drawer is a solid 3D piece, drawn once in the background and kept; until it has come the flat drawing below stands in
        _plan ??= new DrawerPlan { Width = Size.Width, Height = Size.Height, Scale = Ui.Scale, Outer = _outer, Felt = _felt, Board = _board, Handle = _handle, Wood = RoomWood() };
        var plan = _plan;
        if (Furniture(plan.Signature(), () => DrawerSet.Create(plan)) is { } shot)
        {
            ShowShot(canvas, shot);
            return;
        }
        EnsureWood();
        canvas.FillRoundRect(Area, radius, PanelArt.PictureBrush(_frameWood!, 0, 0));
        // the lip of the drawer: a darker line at the edge and a light one on top
        Ui.StrokeRound(canvas, Area, 14f, 1.5f, t.WoodDark);
        canvas.StrokeRoundRect(Area.Inflate(-Px(1.5f)), radius - Px(1.5f), Math.Max(1f, Px(1f)), Ui.Brush(Rgba.White), 0.14f);

        // the felt bed, darker toward the edges where it dips below the frame
        var feltRadius = Px(8f);
        var felt = Brush.Linear(new Vector2(0, _felt.Y), new Vector2(0, _felt.Bottom), (0f, t.Felt.Scaled(0.78f)), (0.12f, t.Felt), (1f, t.Felt.Scaled(0.92f)));
        canvas.FillRoundRect(_felt, feltRadius, felt);
        var weave = Math.Max(2, (int)Px(3f));
        canvas.PushClip(_felt.Outer());
        for (var y = (int)_felt.Y; y < _felt.Bottom; y += weave * 2) canvas.FillRect(new RectF(_felt.X, y, _felt.Width, 1f), Ui.Brush(Rgba.Black), 0.045f);
        canvas.PopClip();
        canvas.StrokeRoundRect(_felt.Inflate(-Px(1f)), feltRadius, Px(2f), Ui.Brush(Rgba.Black), 0.45f);

        // the front board and its brass pull
        canvas.FillRoundRect(_board, Px(6f), PanelArt.PictureBrush(_boardWood!, (int)_board.X, (int)_board.Y));
        Ui.StrokeRound(canvas, _board, 6f, 1f, t.WoodDark);
        canvas.StrokeRoundRect(_board.Inflate(-Px(1.5f)), Px(5f), Math.Max(1f, Px(1f)), Ui.Brush(Rgba.White), 0.12f);
        PanelArt.BrassBar(canvas, Ui, _handle, t.Brass);
    }

    private void PaintPinned(Canvas canvas, UiContext ui, int index, RectF cell, bool selected, bool hovered)
    {
        if (index >= Pins.Count) return;
        var pin = Pins[index];
        var app = Services.Apps.HasLoaded ? Resolve(pin) : null;
        var missing = Services.Apps.HasLoaded && !Services.Apps.Failed && app is null;
        var size = ui.Px(Services.Settings.Current.Drawer.IconSize);
        var icon = new RectF(cell.X + (cell.Width - size) / 2f, cell.Y + ui.Px(9f), size, size);
        var picture = app is null ? null : Services.Apps.Icon(app, (int)Math.Round(size));
        if (picture is not null) canvas.DrawScaled(picture, icon.Rounded());
        else PanelArt.LetterTile(canvas, ui, icon, pin.Name, dim: missing);
        var t = ui.Theme;
        var color = missing ? t.OnDark.WithAlpha(0.78f) : t.OnDark;
        ui.DrawWrapped(canvas, pin.Name, t.Sans, 12f, new RectF(cell.X + ui.Px(5f), icon.Bottom + ui.Px(6f), cell.Width - ui.Px(10f), cell.Bottom - icon.Bottom - ui.Px(8f)), color, 1.15f, 2, TextAlign.Center);
    }

    private void PaintFolded(Canvas canvas, UiContext ui, int index, RectF cell, bool selected, bool hovered)
    {
        if (index >= Folds.Count) return;
        var item = Folds[index];
        var sheet = new RectF(cell.X + (cell.Width - ui.Px(40f)) / 2f, cell.Y + ui.Px(8f), ui.Px(40f), ui.Px(46f));
        PanelArt.FoldedSheet(canvas, ui, sheet);
        ui.DrawWrapped(canvas, item.Title.Length == 0 ? "Untitled" : item.Title, ui.Theme.Sans, 12f,
            new RectF(cell.X + ui.Px(5f), sheet.Bottom + ui.Px(6f), cell.Width - ui.Px(10f), cell.Bottom - sheet.Bottom - ui.Px(8f)), ui.Theme.OnDark, 1.15f, 2, TextAlign.Center);
    }

    private void PaintResult(Canvas canvas, UiContext ui, int index, RectF row, bool selected, bool hovered)
    {
        if (index >= _found.Count) return;
        var app = _found[index];
        var t = ui.Theme;
        if (selected) ui.FillRound(canvas, Lay.Inset(row, ui.Px(2f), ui.Px(1f)), 6f, t.OnDark, t.HighContrast ? 0.3f : 0.2f);
        else if (hovered) ui.FillRound(canvas, Lay.Inset(row, ui.Px(2f), ui.Px(1f)), 6f, t.OnDark, 0.1f);
        var size = Math.Min(row.Height - ui.Px(10f), ui.Px(30f));
        var icon = new RectF(row.X + ui.Px(10f), row.Y + (row.Height - size) / 2f, size, size);
        var picture = Services.Apps.Icon(app, (int)Math.Round(size));
        if (picture is not null) canvas.DrawScaled(picture, icon.Rounded());
        else PanelArt.LetterTile(canvas, ui, icon, app.Name);
        var pinned = Services.Drawer.IsPinned(app);
        var right = row.Right - ui.Px(12f);
        var tag = pinned ? "Pinned" : AppCategories.Title(Services.Apps.Index.CategoryOf(app));
        var tagW = Math.Min(ui.Px(150f), ui.TextWidth(t.Sans, 12f, tag) + ui.Px(6f));
        if (pinned) Glyphs.Draw(canvas, Glyph.Check, new RectF(right - tagW - ui.Px(20f), row.Y + (row.Height - ui.Px(14f)) / 2f, ui.Px(14f), ui.Px(14f)), t.OnDark);
        ui.DrawText(canvas, tag, t.Sans, 12f, new RectF(right - tagW, row.Y, tagW, row.Height), t.OnDark.WithAlpha(0.85f), TextAlign.Right);
        var nameX = icon.Right + ui.Px(12f);
        ui.DrawText(canvas, app.Name, t.Sans, 14f, new RectF(nameX, row.Y, Math.Max(1f, right - tagW - ui.Px(28f) - nameX), row.Height), t.OnDark);
    }
}
