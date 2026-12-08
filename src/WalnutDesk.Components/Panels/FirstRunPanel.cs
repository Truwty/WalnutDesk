using WalnutDesk.Components.Ui;
using WalnutDesk.Core;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.Input;
using WalnutDesk.Core.Windows;
using WalnutDesk.Rendering.Drawing;
using WalnutDesk.Rendering.Text;
using WalnutDesk.Settings;

namespace WalnutDesk.Components.Panels;

/// <summary>
/// The welcome page, shown the first time the desk starts and whenever the person asks for it (Settings, under Startup). It says in plain words what the desk is, how to
/// use it and how to leave it, lists the shortcut keys the person actually has, asks the three questions that are theirs to answer (does the desk start with Windows, is
/// there an icon in the notification area, are there sounds) and says honestly what the desk cannot do.
/// <para>
/// Nothing is decided for the person: starting with Windows is off until they turn it on, and the page only counts as seen when they choose "Start using the desk".
/// "Not now" (and the Close button, and Escape) put it away and leave it to come back the next time the desk starts.
/// </para>
/// </summary>
public sealed class FirstRunPanel : PanelBase
{
    private const string StartText = "Start using the desk";
    private const string LaterText = "Not now";
    private const string DoneText = "Done";

    private readonly ScrollView _page = new() { Name = "Welcome" };
    private readonly Button _start = new(StartText, Glyph.Check, ButtonStyle.Primary) { Name = StartText };
    private readonly Button _later = new(LaterText) { Name = LaterText, Hint = "This page comes back the next time the desk starts" };
    private readonly List<Block> _blocks = new();
    private readonly ShortcutsBlock _shortcuts;
    private readonly ChoiceBlock _startup;
    private readonly ChoiceBlock _tray;
    private readonly ChoiceBlock _sounds;
    private bool _first = true;
    private bool _subscribed;
    private float _headRule;
    private float _footRule;

    public FirstRunPanel(PanelServices services) : base(services, PanelId.FirstRun, "Welcome")
    {
        var name = Branding.ShortName;

        _shortcuts = new ShortcutsBlock(new[]
        {
            "The drawer: pinned programs and folded windows",
            "The bookshelf: all your programs, in binders",
            "The post box: the desk's own messages",
            "The Control Panel: volume, network, lamp and power",
            "The memo pad: a page for quick notes",
        });
        _startup = new ChoiceBlock("Start with Windows",
            "Off unless you turn it on. It adds the desk to your own list of start-up programs (Windows Settings, Apps, Startup). That needs no administrator rights and affects no other account.",
            () => Services.Actions.StartWithWindowsEnabled, SetStartup);
        _tray = new ChoiceBlock("Icon in the notification area",
            "The icon opens the desk and has the Quit command. Without it, starting the program again brings the desk back.",
            () => Services.Settings.Current.Startup.ShowTrayIcon,
            on => ChangeSetting("Icon in the notification area", on, s => s with { Startup = s.Startup with { ShowTrayIcon = on } }));
        _sounds = new ChoiceBlock("Small sounds",
            "Paper, wood and a bell, made by the program itself; no recordings are used. Off unless you turn it on.",
            () => Services.Settings.Current.Audio.Enabled,
            on =>
            {
                ChangeSetting("Small sounds", on, s => s with { Audio = s.Audio with { Enabled = on } });
                if (on) Services.Actions.Sound(DeskSound.Paper);              // a sample, so that the person hears what they have switched on
            });

        _blocks.Add(new TextBlock(new Label("A desk for your Windows programs") { Font = LabelFont.SerifBold, SizeDp = 21f, Wrap = true, Spacing = 1.2f }, 0f));
        _blocks.Add(new TextBlock(new Label(
            name + " lays your programs out as sheets of paper on a walnut desk lit by one lamp. They are your real programs, running just as they always did: the desk only " +
            "draws a room behind them and a sheet of paper round each window. Windows itself is not replaced, and you can leave the desk whenever you like.") { Wrap = true }, 10f));

        _blocks.Add(Heading("Using the desk"));
        _blocks.Add(new BulletBlock("Each program's window gets a margin of paper. Drag the paper above a window to move it, and the paper at its edges to resize it. The program itself is not " +
                                    "changed: its own title bar and buttons stay as they are.", 8f));
        _blocks.Add(new BulletBlock("Point at the top right corner of a sheet and it lifts to show three printed lines. Fold puts the window away on the desk (it is only minimised). " +
                                    "Unfold opens it out to fill the screen, and Refold puts it back. Discard asks the program to close; the program may ask whether to save first.", 8f));
        _blocks.Add(new BulletBlock("A window that fills the screen has no paper round it, only a small corner at its lower right. Folded windows lie on the desk and wait in the drawer: " +
                                    "click one to unfold it.", 8f));
        _blocks.Add(new TextBlock(new Label("These keys work from anywhere in Windows:") { Wrap = true }, 14f));
        _blocks.Add(_shortcuts);
        _blocks.Add(new TextBlock(new Label(
            "If another program already uses one of these keys, the desk leaves it alone and tells you in the post box. You can choose other keys in Settings, under Keyboard " +
            "shortcuts. Settings itself is in the menu of the desk's icon in the notification area, and in the post box.") { Wrap = true, SizeDp = 13f, Tone = Tone.Soft }, 8f));

        _blocks.Add(Heading("Leaving"));
        _blocks.Add(new TextBlock(new Label(
            "Choose Quit from the menu of the desk's icon in the notification area, or in Settings, under Startup. Windows folded onto the desk are unfolded first (you can change " +
            "that in Settings), your programs keep running, and your ordinary desktop is just as it was. Win+L and Ctrl+Alt+Delete always work: the desk never takes them.") { Wrap = true }, 8f));

        _blocks.Add(Heading("Your choices"));
        _blocks.Add(_startup.Spaced(8f));
        _blocks.Add(_tray.Spaced(4f));
        _blocks.Add(_sounds.Spaced(4f));

        _blocks.Add(Heading("What it cannot do"));
        _blocks.Add(new BulletBlock("It cannot show notifications from other programs: Windows gives a program like this no way to read them. The post box holds only the desk's own " +
                                    "messages, such as your calendar reminders.", 8f));
        _blocks.Add(new BulletBlock("Programs that run as administrator, and full-screen programs such as games, are left alone: they get no paper.", 8f));
        _blocks.Add(new BulletBlock("While the desk is showing it covers your wallpaper and the icons on your desktop. Put the desk away from the icon's menu to see them again.", 8f));
        _blocks.Add(new BulletBlock("The room is drawn by your processor, not by the graphics card and not with ray-tracing hardware. How much detail it has is yours to choose in " +
                                    "Settings, under Graphics.", 8f));
        _blocks.Add(new BulletBlock("Nothing is sent anywhere. The desk has no account and no tracking, and it makes no network connections of its own.", 8f));
        _blocks.Add(new TextBlock(new Label("All of this is also in Settings, under About.") { Wrap = true, SizeDp = 13f, Tone = Tone.Soft }, 12f));

        Content.Add(_page);
        foreach (var block in _blocks)
            foreach (var w in block.Widgets) _page.Add(w);
        Content.Add(_start);
        Content.Add(_later);
        _start.Clicked += Begin;
        _later.Clicked += Postpone;
        _page.LayoutContent = PlaceBlocks;
    }

    private static TextBlock Heading(string text) => new(new Label(text) { Font = LabelFont.SerifBold, SizeDp = 17f, Wrap = true, Spacing = 1.2f }, 22f);

    public override SizeI PreferredSize(float scale, SizeI available)
    {
        // larger text needs a larger page (not in proportion: the page scrolls)
        var grow = Math.Max(1f, MathF.Sqrt(Theme.TextScale));
        return FitTo(scale, available, 620f, 720f, 400f, 420f, grow);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- life

    protected override void OnOpening()
    {
        _first = !Services.Settings.Current.Startup.FirstRunCompleted;
        _start.Text = _first ? StartText : DoneText;
        _start.Name = _start.Text;
        Subscribe(true);
        RefreshAll();
        _page.Scroll.Set(0f);
        if (Size.Width > 1) Layout();
        Root.Focus(_start, announce: false);
        Say(string.Empty);
        Announce("Welcome. A desk for your Windows programs. Read down the page, then choose " + _start.Text + ".");
    }

    protected override void OnClosed() => Subscribe(false);
    protected override void OnDispose() => Subscribe(false);

    private void Subscribe(bool on)
    {
        if (on == _subscribed) return;
        _subscribed = on;
        if (on) Services.Settings.Changed += OnSettingsChanged;
        else Services.Settings.Changed -= OnSettingsChanged;
    }

    private void OnSettingsChanged(DeskSettings before, DeskSettings after)
    {
        if (!IsOpen) return;
        RefreshAll();
        if (Size.Width > 1) RelayoutPage();
        Root.RequestPaint();
    }

    /// <summary>Makes what the page shows agree with the settings and with Windows (the start-up entry is what Windows says it is, not what was remembered).</summary>
    private void RefreshAll()
    {
        _shortcuts.Show(Services.Settings.Current.Hotkeys);
        foreach (var block in _blocks) block.Refresh();
    }

    private void RelayoutPage()
    {
        _page.Relayout(Ui);
        _page.Invalidate();
    }

    // ------------------------------------------------------------------------------------------------------------------------------- what the person chooses

    private void ChangeSetting(string name, bool on, Func<DeskSettings, DeskSettings> change)
    {
        Services.Settings.Update(change);
        Say($"{name}: {(on ? "on" : "off")}.");
    }

    private void SetStartup(bool on)
    {
        if (!Services.Actions.SetStartWithWindows(on))
        {
            RefreshAll();
            Say(on ? "Windows would not add the desk to your start-up programs."
                   : "Windows would not take the desk out of your start-up programs. You can turn it off in Windows Settings, under Apps, then Startup.", Tone.Danger);
            return;
        }
        Services.Settings.Update(s => s with { Startup = s.Startup with { StartWithWindows = on } });
        Say(on ? "The desk will start when you sign in to Windows." : "The desk will not start when you sign in to Windows.");
    }

    /// <summary>"Start using the desk": the page has been seen, so it will not appear by itself again.</summary>
    private void Begin()
    {
        if (!Services.Settings.Current.Startup.FirstRunCompleted)
            Services.Settings.Update(s => s with { Startup = s.Startup with { FirstRunCompleted = true } });
        Services.Actions.Sound(DeskSound.Click);
        RequestClose();
    }

    /// <summary>"Not now": put away, and shown again the next time the desk starts.</summary>
    private void Postpone()
    {
        Services.Actions.Sound(DeskSound.Click);
        RequestClose();
    }

    // The arrow keys, Page Up and Page Down, Home and End read down the page from the buttons too (the page's own controls pass them on by themselves).
    protected override bool HandleKey(KeyEvent e) => _page.Visible && _page.OnKey(e, Ui);

    // ------------------------------------------------------------------------------------------------------------------------------- layout

    protected override void Layout()
    {
        var inner = Lay.Inset(Area, Px(26f), Px(20f));
        var body = LayoutFrame(inner);
        _headRule = body.Y - Px(6f);

        // the buttons stay at the foot of the sheet while the page above them scrolls
        var buttonH = Math.Max(Px(38f), Ui.LineHeight(Theme.Sans, 14f) + Px(18f));
        var gap = Px(10f);
        var startW = Math.Min(body.Width, WantedWidth(_start));
        var laterW = Math.Min(body.Width, WantedWidth(_later));
        var asked = _first;
        var together = !asked || startW + gap + laterW <= body.Width;
        var rows = together ? buttonH : buttonH * 2f + gap;
        if (!together && body.Height - rows - Px(12f) < Area.Height * 0.4f)
        {
            // too little room left for the page: "Not now" gives way (the Close button and Escape do the same, and the page comes back all the same)
            asked = false;
            rows = buttonH;
        }
        _later.Visible = asked;
        var top = body.Bottom - rows;
        if (together)
        {
            if (asked)
            {
                _later.Bounds = new RectF(body.Right - laterW, top, laterW, buttonH);
                _start.Bounds = new RectF(body.Right - laterW - gap - startW, top, startW, buttonH);
            }
            else _start.Bounds = new RectF(body.Right - startW, top, startW, buttonH);
        }
        else
        {
            _start.Bounds = new RectF(body.X, top, body.Width, buttonH);
            if (asked) _later.Bounds = new RectF(body.X, top + buttonH + gap, body.Width, buttonH);
        }

        var pageBottom = Math.Max(body.Y + 1f, top - Px(12f));
        _footRule = pageBottom + Px(5f);
        // the page starts a little left of the text so that the ring round a switch is not cut off at the edge
        _page.Bounds = RectF.FromLtrb(body.X - Px(4f), body.Y, body.Right, pageBottom);
        RelayoutPage();
        Root.RequestPaint();
    }

    private float PlaceBlocks(RectF origin)
    {
        var x = origin.X + Px(4f);
        var width = Math.Max(Px(120f), origin.Width - Px(4f));
        var y = origin.Y + Px(4f);
        var first = true;
        foreach (var block in _blocks)
        {
            if (!first) y += Px(block.SpaceBefore);
            first = false;
            y += block.Place(Ui, x, y, width);
        }
        return y - origin.Y + Px(10f);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- painting

    /// <summary>The paper, with a double rule under the title like the head of a letter, and a thin line above the buttons.</summary>
    protected override void PaintBackdrop(Canvas canvas)
    {
        base.PaintBackdrop(canvas);
        var t = Theme;
        var left = Px(26f);
        var width = Math.Max(1f, Area.Width - Px(52f));
        if (_headRule > 0f)
        {
            if (t.HighContrast) canvas.FillRect(new RectF(left, _headRule, width, Math.Max(2f, Px(2f))), Ui.Brush(t.Ink));
            else
            {
                canvas.FillRect(new RectF(left, _headRule, width, Math.Max(1.5f, Px(1.6f))), Ui.Brush(t.Ink), 0.55f);
                canvas.FillRect(new RectF(left, _headRule + Px(4f), width, Math.Max(1f, Px(1f))), Ui.Brush(t.Rule));
            }
        }
        if (_footRule > 0f) canvas.FillRect(new RectF(left, _footRule, width, Math.Max(1f, Px(1f))), Ui.Brush(t.HighContrast ? t.Ink : t.Rule));
    }

    // ------------------------------------------------------------------------------------------------------------------------------- what is on the page

    /// <summary>A piece of the page: the widgets it is made of and how it places them. The page puts one under another.</summary>
    private abstract class Block
    {
        /// <summary>The space above it (in dp).</summary>
        public float SpaceBefore { get; protected set; }
        public abstract IEnumerable<Widget> Widgets { get; }
        public abstract float Place(UiContext ui, float x, float y, float width);
        public virtual void Refresh() { }
    }

    /// <summary>A heading or a paragraph.</summary>
    private sealed class TextBlock : Block
    {
        private readonly Label _label;

        public TextBlock(Label label, float spaceBefore)
        {
            _label = label;
            SpaceBefore = spaceBefore;
        }

        public override IEnumerable<Widget> Widgets { get { yield return _label; } }

        public override float Place(UiContext ui, float x, float y, float width)
        {
            var h = _label.HeightFor(ui, width);
            _label.Bounds = new RectF(x, y, width, h);
            return h;
        }
    }

    private sealed class BulletBlock : Block
    {
        private readonly Bullet _bullet;

        public BulletBlock(string text, float spaceBefore)
        {
            _bullet = new Bullet(text);
            SpaceBefore = spaceBefore;
        }

        public override IEnumerable<Widget> Widgets { get { yield return _bullet; } }

        public override float Place(UiContext ui, float x, float y, float width)
        {
            var h = _bullet.HeightFor(ui, width);
            _bullet.Bounds = new RectF(x, y, width, h);
            return h;
        }
    }

    /// <summary>A paragraph with a dot at its head, and its lines indented past the dot.</summary>
    private sealed class Bullet : Widget
    {
        private const float SizeDp = 14f;

        public Bullet(string text) { Text = text; }

        public string Text { get; }
        public override string Role => "text";
        protected override string DefaultName => Text;

        private static float Indent(UiContext ui) => ui.Px(20f);

        public float HeightFor(UiContext ui, float width) => ui.WrappedHeight(Text, ui.Theme.Sans, SizeDp, Math.Max(1f, width - Indent(ui)));

        protected override void PaintSelf(Canvas canvas, UiContext ui)
        {
            var t = ui.Theme;
            var line = ui.LineHeight(t.Sans, SizeDp);
            canvas.FillCircle(Bounds.X + ui.Px(7f), Bounds.Y + line / 2f, Math.Max(2.2f, ui.Px(2.8f)), ui.Brush(t.HighContrast ? t.Ink : t.Accent));
            ui.DrawWrapped(canvas, Text, t.Sans, SizeDp, new RectF(Bounds.X + Indent(ui), Bounds.Y, Math.Max(1f, Bounds.Width - Indent(ui)), Bounds.Height), t.Ink);
        }
    }

    /// <summary>A switch with a few words under it saying what it does (the same arrangement as on the Settings pages).</summary>
    private sealed class ChoiceBlock : Block
    {
        private readonly Toggle _toggle;
        private readonly Label _help;
        private readonly Func<bool> _get;

        public ChoiceBlock(string title, string help, Func<bool> get, Action<bool> set)
        {
            _get = get;
            _toggle = new Toggle(title) { SizeDp = 14f, Wrap = true };
            _help = new Label(help) { SizeDp = 13f, Tone = Tone.Soft, Wrap = true };
            _toggle.Changed += set;
        }

        public ChoiceBlock Spaced(float dp)
        {
            SpaceBefore = dp;
            return this;
        }

        public override IEnumerable<Widget> Widgets
        {
            get
            {
                yield return _toggle;
                yield return _help;
            }
        }

        public override void Refresh() => _toggle.Set(_get(), notify: false);

        public override float Place(UiContext ui, float x, float y, float width)
        {
            var h = _toggle.HeightFor(ui, width);
            // the help is written close under the switch's own text: the switch gives up the blank at its foot, so the two never lie over one another
            var tuck = ui.Px(4f);
            _toggle.Bounds = new RectF(x, y, width, h - tuck);
            var indent = ui.Px(48f);
            var hh = _help.HeightFor(ui, width - indent);
            _help.Bounds = new RectF(x + indent, y + h - tuck, width - indent, hh);
            return h - tuck + hh;
        }
    }

    /// <summary>The shortcut keys the person has, one to a line, drawn as keys on the paper with what each opens beside it.</summary>
    private sealed class ShortcutsBlock : Block
    {
        private readonly List<ShortcutRow> _rows = new();
        private readonly Label _off = new("The shortcut keys are switched off. You can switch them on in Settings, under Keyboard shortcuts.") { Wrap = true, Tone = Tone.Soft, Visible = false };

        public ShortcutsBlock(IEnumerable<string> meanings)
        {
            SpaceBefore = 6f;
            foreach (var m in meanings) _rows.Add(new ShortcutRow(m));
        }

        public override IEnumerable<Widget> Widgets => _rows.Cast<Widget>().Append(_off);

        public void Show(HotkeySettings keys)
        {
            var chords = new[] { keys.Drawer, keys.Bookshelf, keys.PostBox, keys.ControlPanel, keys.Memo };
            for (var i = 0; i < _rows.Count; i++)
            {
                _rows[i].SetChord(chords[i]);
                _rows[i].Visible = keys.Enabled;
            }
            _off.Visible = !keys.Enabled;
        }

        public override void Refresh() { }

        public override float Place(UiContext ui, float x, float y, float width)
        {
            if (_off.Visible)
            {
                var h = _off.HeightFor(ui, width);
                _off.Bounds = new RectF(x, y, width, h);
                return h;
            }
            var caps = _rows.Max(r => r.CapsWidth(ui));
            var stacked = width < caps + ui.Px(14f) + ui.Px(170f);
            var cursor = y;
            foreach (var row in _rows)
            {
                row.Stacked = stacked;
                row.CapsColumn = caps;
                var h = row.HeightFor(ui, width);
                row.Bounds = new RectF(x, cursor, width, h);
                cursor += h + ui.Px(6f);
            }
            return cursor - y - ui.Px(6f);
        }
    }

    /// <summary>One shortcut: the keys of the chord drawn as keys, and what pressing them opens. A screen reader is told the chord and what it opens, in one line.</summary>
    private sealed class ShortcutRow : Widget
    {
        private const float SizeDp = 14f;
        private string[] _keys = Array.Empty<string>();

        public ShortcutRow(string meaning) { Meaning = meaning; }

        public string Chord { get; private set; } = string.Empty;
        public string Meaning { get; }
        /// <summary>The width of the column of keys (the widest of all the rows), so that what each opens lines up.</summary>
        public float CapsColumn { get; set; }
        /// <summary>The keys are above what they open instead of beside it (a narrow page).</summary>
        public bool Stacked { get; set; }

        public override string Role => "text";
        protected override string DefaultName => Chord + ", " + Meaning;

        public void SetChord(string chord)
        {
            Chord = chord;
            _keys = Hotkey.TryParse(chord, out var h) ? h.ToString().Split('+') : new[] { chord };
        }

        private static float CapHeight(UiContext ui) => Math.Max(ui.Px(26f), ui.LineHeight(ui.Theme.SansBold, 12f) + ui.Px(10f));
        private static float CapWidth(UiContext ui, string key) => Math.Max(ui.Px(28f), ui.TextWidth(ui.Theme.SansBold, 12f, key) + ui.Px(16f));

        public float CapsWidth(UiContext ui) => _keys.Sum(k => CapWidth(ui, k)) + ui.Px(5f) * Math.Max(0, _keys.Length - 1);

        public float HeightFor(UiContext ui, float width)
        {
            var cap = CapHeight(ui);
            var t = ui.Theme;
            if (Stacked) return cap + ui.Px(4f) + ui.WrappedHeight(Meaning, t.Sans, SizeDp, width);
            var line = ui.LineHeight(t.Sans, SizeDp);
            var offset = Math.Max(0f, (cap - line) / 2f);
            return Math.Max(cap, offset + ui.WrappedHeight(Meaning, t.Sans, SizeDp, width - CapsColumn - ui.Px(14f)));
        }

        protected override void PaintSelf(Canvas canvas, UiContext ui)
        {
            var t = ui.Theme;
            var cap = CapHeight(ui);
            var x = Bounds.X;
            foreach (var key in _keys)
            {
                var w = CapWidth(ui, key);
                var rect = new RectF(x, Bounds.Y, w, cap);
                if (t.HighContrast)
                {
                    ui.StrokeRound(canvas, rect, 5f, 1.5f, t.Ink);
                }
                else
                {
                    // a key stands a little above the paper: the darker edge of its body shows under its face
                    var drop = ui.Px(2.5f);
                    ui.FillRound(canvas, new RectF(rect.X, rect.Y + drop, rect.Width, rect.Height - drop), 5f, t.FieldRule, 0.55f);
                    var face = new RectF(rect.X, rect.Y, rect.Width, rect.Height - drop);
                    ui.FillRound(canvas, face, 5f, t.Field);
                    ui.StrokeRound(canvas, face, 5f, 1f, t.FieldRule);
                    rect = face;
                }
                ui.DrawText(canvas, key, t.SansBold, 12f, rect, t.Ink, TextAlign.Center, VAlign.Middle, ellipsis: false);
                x += w + ui.Px(5f);
            }
            if (Stacked)
            {
                var top = Bounds.Y + cap + ui.Px(4f);
                ui.DrawWrapped(canvas, Meaning, t.Sans, SizeDp, new RectF(Bounds.X, top, Bounds.Width, Math.Max(1f, Bounds.Bottom - top)), t.Ink);
            }
            else
            {
                var line = ui.LineHeight(t.Sans, SizeDp);
                var textLeft = Bounds.X + CapsColumn + ui.Px(14f);
                var top = Bounds.Y + Math.Max(0f, (cap - line) / 2f);
                ui.DrawWrapped(canvas, Meaning, t.Sans, SizeDp, new RectF(textLeft, top, Math.Max(1f, Bounds.Right - textLeft), Math.Max(1f, Bounds.Bottom - top)), t.Ink);
            }
        }
    }
}
