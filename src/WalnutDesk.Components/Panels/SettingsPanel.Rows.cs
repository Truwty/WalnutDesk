using WalnutDesk.Components.Ui;
using WalnutDesk.Core.Apps;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Input;
using WalnutDesk.Core.Windows;
using WalnutDesk.Rendering.Text;
using WalnutDesk.Settings;

namespace WalnutDesk.Components.Panels;

// The kinds of row a page is made of. A page is a list of rows; each row owns its widgets, places them for a width, and reads its value from the settings whenever
// they change. Rows never keep a copy of a setting: the settings are the only truth.
public sealed partial class SettingsPanel
{
    private abstract class Row
    {
        protected Row(SettingsPanel owner) { Owner = owner; }

        protected SettingsPanel Owner { get; }
        protected UiContext Ui => Owner.Ui;
        protected DeskSettings Current => Owner.Services.Settings.Current;
        protected float Px(float dp) => Owner.Px(dp);
        protected float LineH(float dp, LabelFont font = LabelFont.Sans) => Ui.LineHeight(Owner.Theme.FontFor(font), dp);
        /// <summary>The height of a button or a field: a comfortable target even when the writing is small.</summary>
        protected float ControlH => Math.Max(Px(36f), LineH(14f) + Px(16f));

        public abstract IEnumerable<Widget> Widgets { get; }

        /// <summary>Puts the row's widgets at the top left corner given, as wide as given, and returns how tall the row is.</summary>
        public abstract float Place(float x, float y, float width);

        /// <summary>Shows what the settings say now (without telling anyone: it is not a change).</summary>
        public virtual void Refresh() { }

        /// <summary>Takes what the person typed but has not yet finished (the panel is being closed, or the page changed).</summary>
        public virtual void Commit() { }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- text

    private sealed class HeadingRow : Row
    {
        private readonly Label _label;

        public HeadingRow(SettingsPanel owner, string text) : base(owner) => _label = new Label(text) { Font = LabelFont.SerifBold, SizeDp = 17f };

        public override IEnumerable<Widget> Widgets { get { yield return _label; } }

        public override float Place(float x, float y, float width)
        {
            var air = Px(10f);
            var h = LineH(17f, LabelFont.SerifBold) + Px(4f);
            _label.Bounds = new RectF(x, y + air, width, h);
            return air + h;
        }
    }

    private sealed class NoteRow : Row
    {
        private readonly Label _label;

        public NoteRow(SettingsPanel owner, string text, Tone tone = Tone.Soft) : base(owner) => _label = new Label(text) { SizeDp = 13f, Tone = tone, Wrap = true };

        public override IEnumerable<Widget> Widgets { get { yield return _label; } }

        public override float Place(float x, float y, float width)
        {
            var h = _label.HeightFor(Ui, width);
            _label.Bounds = new RectF(x, y, width, h);
            return h;
        }
    }

    /// <summary>Pairs of a name and what it says, one pair under another (what the diagnostics page reports).</summary>
    private sealed class LinesRow : Row
    {
        private readonly List<(Label Name, Label Value)> _pairs = new();

        public LinesRow(SettingsPanel owner, IEnumerable<(string Name, string Value)> lines) : base(owner)
        {
            foreach (var (name, value) in lines)
                _pairs.Add((new Label(name) { SizeDp = 12f, Tone = Tone.Soft, Wrap = true }, new Label(value) { SizeDp = 13f, Wrap = true }));
        }

        public override IEnumerable<Widget> Widgets => _pairs.SelectMany(p => new Widget[] { p.Name, p.Value });

        public override float Place(float x, float y, float width)
        {
            var wide = width >= Px(430f);
            var nameWidth = wide ? Math.Min(width * 0.36f, Px(190f)) : width;
            var valueX = wide ? x + nameWidth + Px(10f) : x;
            var valueWidth = wide ? width - nameWidth - Px(10f) : width;
            var cursor = y;
            foreach (var (name, value) in _pairs)
            {
                var nh = name.HeightFor(Ui, nameWidth);
                var vh = value.HeightFor(Ui, valueWidth);
                name.Bounds = new RectF(x, cursor, nameWidth, nh);
                if (wide)
                {
                    value.Bounds = new RectF(valueX, cursor, valueWidth, vh);
                    cursor += Math.Max(nh, vh) + Px(8f);
                }
                else
                {
                    value.Bounds = new RectF(x, cursor + nh, valueWidth, vh);
                    cursor += nh + vh + Px(10f);
                }
            }
            return Math.Max(0f, cursor - y - Px(8f));
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- switches, sliders and choices

    private sealed class ToggleRow : Row
    {
        private readonly Toggle _toggle;
        private readonly Label _help;
        private readonly Func<DeskSettings, bool> _get;
        private readonly Func<DeskSettings, bool>? _enabled;

        /// <param name="custom">What to do instead of just changing the setting (the start-up switch asks Windows).</param>
        public ToggleRow(SettingsPanel owner, string title, string help, Func<DeskSettings, bool> get, Func<DeskSettings, bool, DeskSettings>? set,
            Func<DeskSettings, bool>? enabled = null, Action<bool>? custom = null) : base(owner)
        {
            _get = get;
            _enabled = enabled;
            _toggle = new Toggle(title) { SizeDp = 14f, Wrap = true };
            _help = new Label(help) { SizeDp = 12f, Tone = Tone.Soft, Wrap = true };
            _toggle.Changed += on =>
            {
                if (custom is not null) { custom(on); return; }
                Owner.Edit(s => set!(s, on));
                Owner.Say($"{title}: {(on ? "on" : "off")}.");
            };
        }

        public Toggle Control => _toggle;

        public override IEnumerable<Widget> Widgets
        {
            get
            {
                yield return _toggle;
                if (_help.Text.Length > 0) yield return _help;
            }
        }

        public override void Refresh()
        {
            var s = Current;
            _toggle.Set(_get(s), notify: false);
            _toggle.Enabled = _enabled?.Invoke(s) ?? true;
        }

        public override float Place(float x, float y, float width)
        {
            var h = _toggle.HeightFor(Ui, width);
            if (_help.Text.Length == 0)
            {
                _toggle.Bounds = new RectF(x, y, width, h);
                return h;
            }
            // the help is written close under the switch's own text: the switch gives up the blank at its foot, so the two never lie over one another
            var tuck = Px(4f);
            _toggle.Bounds = new RectF(x, y, width, h - tuck);
            var indent = Px(48f);
            var hh = _help.HeightFor(Ui, width - indent);
            _help.Bounds = new RectF(x + indent, y + h - tuck, width - indent, hh);
            return h - tuck + hh;
        }
    }

    private sealed class SliderRow : Row
    {
        private readonly Label _title;
        private readonly Label _value;
        private readonly Label _help;
        private readonly Slider _slider;
        private readonly Func<double, string> _format;
        private readonly Func<DeskSettings, double> _get;
        private readonly Func<DeskSettings, bool>? _enabled;

        public SliderRow(SettingsPanel owner, string title, string help, double min, double max, double step, Func<double, string> format,
            Func<DeskSettings, double> get, Func<DeskSettings, double, DeskSettings> set, Func<DeskSettings, bool>? enabled = null) : base(owner)
        {
            _format = format;
            _get = get;
            _enabled = enabled;
            // the slider carries the name and the value for a screen reader, so what is written beside it is only for the eye
            _title = new Label(title) { Font = LabelFont.SansBold, SizeDp = 14f, Wrap = true, Decorative = true };
            _value = new Label { SizeDp = 14f, Tone = Tone.Soft, Align = TextAlign.Right, Vertical = VAlign.Top, Decorative = true };
            _help = new Label(help) { SizeDp = 12f, Tone = Tone.Soft, Wrap = true };
            _slider = new Slider { Name = title, Minimum = min, Maximum = max, Step = step, Format = format };
            // while the thumb is being dragged only the number changes; the setting is written when the thumb is let go (or a key is pressed)
            _slider.Changed += v => { _value.Text = format(v); };
            _slider.Committed += v =>
            {
                Owner.Edit(s => set(s, v));
                Owner.Say($"{title}: {format(v)}.");
            };
        }

        public override IEnumerable<Widget> Widgets
        {
            get
            {
                yield return _title;
                yield return _value;
                yield return _slider;
                if (_help.Text.Length > 0) yield return _help;
            }
        }

        public override void Refresh()
        {
            var s = Current;
            _slider.SetSilently(_get(s));
            _value.Text = _format(_slider.Value);
            _slider.Enabled = _enabled?.Invoke(s) ?? true;
        }

        public override float Place(float x, float y, float width)
        {
            var font = Owner.Theme.Sans;
            var wanted = Math.Max(Ui.TextWidth(font, 14f, _format(_slider.Minimum)), Ui.TextWidth(font, 14f, _format(_slider.Maximum))) + Px(8f);
            var valueW = Math.Min(width * 0.4f, wanted);
            var titleW = Math.Max(Px(40f), width - valueW - Px(8f));
            var lineH = Math.Max(_title.HeightFor(Ui, titleW), LineH(14f));
            _title.Bounds = new RectF(x, y, titleW, lineH);
            _value.Bounds = new RectF(x + width - valueW, y, valueW, lineH);
            var sliderY = y + lineH + Px(2f);
            var sliderH = Px(32f);
            _slider.Bounds = new RectF(x, sliderY, width, sliderH);
            var used = lineH + Px(2f) + sliderH;
            if (_help.Text.Length == 0) return used;
            var hh = _help.HeightFor(Ui, width);
            _help.Bounds = new RectF(x, y + used, width, hh);
            return used + hh;
        }
    }

    /// <summary>One choice of several: side by side when the labels fit, one above another when they do not. What the chosen option means is written under it.</summary>
    private sealed class ChoiceRow<T> : Row where T : notnull
    {
        private readonly string _help;
        private readonly Label _title;
        private readonly Segmented _group;
        private readonly Label _detail;
        private readonly (string Label, T Value, string? Detail)[] _options;
        private readonly Func<DeskSettings, T> _get;
        private readonly Func<DeskSettings, bool>? _enabled;

        public ChoiceRow(SettingsPanel owner, string title, string help, (string Label, T Value, string? Detail)[] options, Func<DeskSettings, T> get,
            Func<DeskSettings, T, DeskSettings> set, Func<DeskSettings, bool>? enabled = null) : base(owner)
        {
            _help = help;
            _options = options;
            _get = get;
            _enabled = enabled;
            _title = new Label(title) { Font = LabelFont.SansBold, SizeDp = 14f, Wrap = true, Decorative = true };
            _group = new Segmented { Name = title, Options = options.Select(o => o.Label).ToArray() };
            _detail = new Label { SizeDp = 12f, Tone = Tone.Soft, Wrap = true };
            _group.Changed += i =>
            {
                var chosen = _options[i];
                Owner.Edit(s => set(s, chosen.Value));
                Owner.Say($"{title}: {chosen.Label}.");
            };
        }

        public override IEnumerable<Widget> Widgets
        {
            get
            {
                yield return _title;
                yield return _group;
                // always part of the page (what it says is only known once the row has read the settings); hidden while it has nothing to say
                yield return _detail;
            }
        }

        public override void Refresh()
        {
            var s = Current;
            var value = _get(s);
            var index = Math.Max(0, Array.FindIndex(_options, o => EqualityComparer<T>.Default.Equals(o.Value, value)));
            _group.Select(index, notify: false);
            _group.Enabled = _enabled?.Invoke(s) ?? true;
            var detail = _options[index].Detail;
            _detail.Text = string.Join(" ", new[] { _help, detail }.Where(x => !string.IsNullOrEmpty(x)));
            _detail.Visible = _detail.Text.Length > 0;
        }

        public override float Place(float x, float y, float width)
        {
            var titleH = _title.HeightFor(Ui, width);
            _title.Bounds = new RectF(x, y, width, titleH);
            var groupY = y + titleH + Px(4f);
            _group.Vertical = !_group.FitsSideBySide(Ui, width);
            var groupH = _group.PreferredHeight(Ui);
            _group.Bounds = new RectF(x, groupY, width, groupH);
            var used = titleH + Px(4f) + groupH;
            if (_detail.Text.Length == 0) return used;
            var hh = _detail.HeightFor(Ui, width);
            _detail.Bounds = new RectF(x, y + used + Px(2f), width, hh);
            return used + Px(2f) + hh;
        }
    }

    private sealed class ActionRow : Row
    {
        private readonly Button _button;
        private readonly Label _help;
        private readonly Func<DeskSettings, bool>? _enabled;

        public ActionRow(SettingsPanel owner, string text, string help, Action click, Glyph glyph = Glyph.None, ButtonStyle style = ButtonStyle.Plain,
            Func<DeskSettings, bool>? enabled = null) : base(owner)
        {
            _enabled = enabled;
            _button = new Button(text, glyph, style) { SizeDp = 14f };
            _help = new Label(help) { SizeDp = 12f, Tone = Tone.Soft, Wrap = true };
            _button.Clicked += click;
        }

        public Button Control => _button;

        public override IEnumerable<Widget> Widgets
        {
            get
            {
                yield return _button;
                if (_help.Text.Length > 0) yield return _help;
            }
        }

        public override void Refresh() => _button.Enabled = _enabled?.Invoke(Current) ?? true;

        public override float Place(float x, float y, float width)
        {
            var h = ControlH;
            var w = Math.Min(width, Owner.WantedWidth(_button) + Px(12f));
            _button.Bounds = new RectF(x, y, w, h);
            if (_help.Text.Length == 0) return h;
            var hh = _help.HeightFor(Ui, width);
            _help.Bounds = new RectF(x, y + h + Px(4f), width, hh);
            return h + Px(4f) + hh;
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- typed values

    /// <summary>A key chord written as text, checked when the person presses Enter or moves on, and put back as it was when it is not acceptable.</summary>
    private sealed class ChordRow : Row
    {
        private readonly int _slot;
        private readonly string _title;
        private readonly Label _label;
        private readonly TextBox _box;
        private readonly Label _message;

        public ChordRow(SettingsPanel owner, int slot) : base(owner)
        {
            _slot = slot;
            _title = ChordNames[slot];
            _label = new Label(_title) { Font = LabelFont.SansBold, SizeDp = 14f, Wrap = true, Decorative = true };
            _box = new TextBox(false, 40) { Name = _title + " shortcut", Placeholder = "For example Ctrl+Alt+D", SizeDp = 14f };
            _message = new Label { SizeDp = 12f, Tone = Tone.Danger, Wrap = true };
            _box.Submitted += Commit;
            _box.Blurred += Commit;
        }

        public override IEnumerable<Widget> Widgets
        {
            get
            {
                yield return _label;
                yield return _box;
                if (_message.Text.Length > 0) yield return _message;
            }
        }

        public override void Refresh()
        {
            // what is being typed is not overwritten under the person's fingers
            if (!_box.Focused && _box.Text != Stored) _box.Text = Stored;
            _box.Enabled = Current.Hotkeys.Enabled;
        }

        private string Stored => ChordOf(Current.Hotkeys, _slot);

        public override void Commit()
        {
            var stored = Stored;
            var typed = _box.Text.Trim();
            if (typed.Length == 0 || string.Equals(typed, stored, StringComparison.OrdinalIgnoreCase))
            {
                if (_box.Text != stored) _box.Text = stored;
                return;
            }
            if (!Hotkey.TryParse(typed, out var chord)) { Reject($"\"{typed}\" is not a shortcut. Write the keys joined with plus signs, such as Ctrl+Alt+D."); return; }
            if (HotkeyRules.Problem(chord) is { } why) { Reject($"{chord} cannot be used. {why}"); return; }
            for (var other = 0; other < ChordNames.Length; other++)
                if (other != _slot && Hotkey.TryParse(ChordOf(Current.Hotkeys, other), out var used) && used == chord)
                {
                    Reject($"{chord} is already the shortcut for {ChordNames[other]}. Change that one first.");
                    return;
                }
            var text = chord.ToString();
            Show(string.Empty);
            Owner.Edit(s => s with { Hotkeys = WithChord(s.Hotkeys, _slot, text) });
            _box.Text = text;                      // the standard form (the field may still have the keyboard, and then Refresh leaves it alone)
            Owner.Say($"{_title} shortcut: {text}.");
        }

        private void Reject(string message)
        {
            _box.Text = Stored;
            Show(message);
            Owner.Announce(message);
        }

        private void Show(string message)
        {
            if (_message.Text == message) return;
            var had = _message.Text.Length > 0;
            _message.Text = message;
            if (had != (message.Length > 0))
            {
                // the message widget comes and goes with its text, so that a screen reader does not find an empty one
                if (message.Length > 0) Owner._pageView.Add(_message); else Owner._pageView.Remove(_message);
            }
            Owner.RelayoutPage();
        }

        public override float Place(float x, float y, float width)
        {
            var labelH = _label.HeightFor(Ui, width);
            _label.Bounds = new RectF(x, y, width, labelH);
            var boxY = y + labelH + Px(4f);
            _box.Bounds = new RectF(x, boxY, width, ControlH);
            var used = labelH + Px(4f) + ControlH;
            if (_message.Text.Length == 0) return used;
            var mh = _message.HeightFor(Ui, width);
            _message.Bounds = new RectF(x, y + used + Px(3f), width, mh);
            return used + Px(3f) + mh;
        }
    }

    /// <summary>Extra words that file a program in a binder: a binder to pick and the words, separated by commas.</summary>
    private sealed class KeywordsRow : Row
    {
        private const int MaxWordLength = 60;

        private readonly Label _title;
        private readonly Stepper _binder;
        private readonly TextBox _words;
        private readonly Label _help;
        private readonly Label _message;
        private int _loaded;

        public KeywordsRow(SettingsPanel owner) : base(owner)
        {
            _title = new Label("Words that file a program in a binder") { Font = LabelFont.SansBold, SizeDp = 14f, Wrap = true, Decorative = true };
            _binder = new Stepper { Name = "Binder for the words", Options = AppCategories.InShelfOrder.Select(AppCategories.Title).ToArray(), SizeDp = 14f };
            _words = new TextBox(false, 2000) { Name = "Words for this binder", Placeholder = "For example: editor, compiler", SizeDp = 14f };
            _help = new Label("Separate the words with commas. A program whose name contains one of them is filed in this binder.") { SizeDp = 12f, Tone = Tone.Soft, Wrap = true };
            _message = new Label { SizeDp = 12f, Tone = Tone.Danger, Wrap = true };
            _binder.Changed += i =>
            {
                Commit();
                _loaded = i;
                Load();
            };
            _words.Submitted += Commit;
            _words.Blurred += Commit;
        }

        public override IEnumerable<Widget> Widgets
        {
            get
            {
                yield return _title;
                yield return _binder;
                yield return _words;
                yield return _help;
                if (_message.Text.Length > 0) yield return _message;
            }
        }

        private AppCategory Category(int index) => AppCategories.InShelfOrder[Math.Clamp(index, 0, AppCategories.InShelfOrder.Count - 1)];

        private static List<string> WordsFor(BookshelfSettings s, AppCategory category) =>
            s.CategoryKeywords.Where(kv => AppCategories.FromName(kv.Key) == category).SelectMany(kv => kv.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        private void Load() => _words.Text = string.Join(", ", WordsFor(Current.Bookshelf, Category(_loaded)));

        public override void Refresh()
        {
            if (!_words.Focused) Load();
        }

        public override void Commit()
        {
            var category = Category(_loaded);
            var before = WordsFor(Current.Bookshelf, category);
            var words = _words.Text.Split(new[] { ',', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (words.SequenceEqual(before, StringComparer.OrdinalIgnoreCase)) { Show(string.Empty); return; }
            if (words.FirstOrDefault(w => w.Length > MaxWordLength) is { } tooLong)
            {
                Show($"\"{tooLong[..20]}…\" is too long to be a word. Keep each to {MaxWordLength} letters or fewer.");
                return;
            }
            if (words.Count > 100) words = words.Take(100).ToList();
            var title = AppCategories.Title(category);
            Show(string.Empty);
            Owner.Edit(s => s with { Bookshelf = s.Bookshelf with { CategoryKeywords = WithWords(s.Bookshelf.CategoryKeywords, category, words) } });
            Owner.Services.Apps.Refile();
            Owner.Say(words.Count == 0 ? $"No extra words file programs in {title} now." : $"{words.Count} {(words.Count == 1 ? "word files" : "words file")} programs in {title}.");
        }

        private static Dictionary<string, List<string>> WithWords(Dictionary<string, List<string>> all, AppCategory category, List<string> words)
        {
            var copy = all.Where(kv => AppCategories.FromName(kv.Key) != category).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);
            if (words.Count > 0) copy[AppCategories.Title(category)] = words;
            return copy;
        }

        private void Show(string message)
        {
            if (_message.Text == message) return;
            var had = _message.Text.Length > 0;
            _message.Text = message;
            if (had != (message.Length > 0))
            {
                if (message.Length > 0) Owner._pageView.Add(_message); else Owner._pageView.Remove(_message);
            }
            Owner.RelayoutPage();
        }

        public override float Place(float x, float y, float width)
        {
            var titleH = _title.HeightFor(Ui, width);
            _title.Bounds = new RectF(x, y, width, titleH);
            var cursor = y + titleH + Px(4f);
            _binder.Bounds = new RectF(x, cursor, Math.Min(width, Px(280f) * Math.Max(1f, Owner.Theme.TextScale)), ControlH);
            cursor += ControlH + Px(8f);
            _words.Bounds = new RectF(x, cursor, width, ControlH);
            cursor += ControlH + Px(4f);
            var hh = _help.HeightFor(Ui, width);
            _help.Bounds = new RectF(x, cursor, width, hh);
            cursor += hh;
            if (_message.Text.Length > 0)
            {
                var mh = _message.HeightFor(Ui, width);
                _message.Bounds = new RectF(x, cursor + Px(3f), width, mh);
                cursor += Px(3f) + mh;
            }
            return cursor - y;
        }
    }

    /// <summary>
    /// A list the person adds to and takes from: a field to type in (and, if asked, a binder to pick), an Add button, the list, and a Remove button. What adding and
    /// removing do is the owner's business (they change the settings); this row only runs the widgets.
    /// </summary>
    private sealed class EditableListRow : Row
    {
        private readonly Label _caption;
        private readonly TextBox _input;
        private readonly Stepper? _choice;
        private readonly Button _add;
        private readonly ListBox _list;
        private readonly Button _remove;
        private readonly Label _empty;
        private readonly Label _message;
        private readonly Func<IReadOnlyList<string>> _items;
        private readonly Func<string, int, string?> _addItem;
        private readonly Func<int, string> _removeItem;
        private IReadOnlyList<string> _shown = Array.Empty<string>();

        public EditableListRow(SettingsPanel owner, string caption, string inputName, string placeholder, string[]? choices, string choiceName, string addText, string removeText,
            string listName, string emptyText, Func<IReadOnlyList<string>> items, Func<string, int, string?> addItem, Func<int, string> removeItem) : base(owner)
        {
            _items = items;
            _addItem = addItem;
            _removeItem = removeItem;
            _caption = new Label(caption) { Font = LabelFont.SansBold, SizeDp = 14f, Wrap = true, Decorative = true };
            _input = new TextBox(false, 260) { Name = inputName, Placeholder = placeholder, SizeDp = 14f };
            if (choices is not null) _choice = new Stepper { Name = choiceName, Options = choices, SizeDp = 14f };
            _add = new Button(addText, Glyph.Plus) { SizeDp = 14f };
            _list = new ListBox { Name = listName, RowHeightDp = 34f };
            _remove = new Button(removeText, Glyph.Trash) { SizeDp = 14f };
            _empty = new Label(emptyText) { SizeDp = 13f, Tone = Tone.Soft, Wrap = true };
            _message = new Label { SizeDp = 12f, Tone = Tone.Danger, Wrap = true };

            _list.NameOf = i => i >= 0 && i < _shown.Count ? _shown[i] : string.Empty;
            _list.PaintRow = (canvas, ui, i, row, selected, hovered) =>
            {
                if (i >= _shown.Count) return;
                var box = new RectF(row.X + ui.Px(12f), row.Y, Math.Max(1f, row.Width - ui.Px(20f)), row.Height);
                ui.DrawText(canvas, _shown[i], ui.Theme.Sans, 14f, box, ui.Theme.Ink, TextAlign.Left, VAlign.Middle, true);
            };
            _list.SelectionChanged += _ => _remove.Enabled = _list.SelectedIndex >= 0;
            _list.ExtraKey = (e, i) =>
            {
                if (e.VirtualKey != Keys.Delete) return false;
                RemoveAt(i);
                return true;
            };
            _add.Clicked += Add;
            _input.Submitted += Add;
            _remove.Clicked += () => { if (_list.SelectedIndex >= 0) RemoveAt(_list.SelectedIndex); };
        }

        public override IEnumerable<Widget> Widgets
        {
            get
            {
                yield return _caption;
                yield return _input;
                if (_choice is not null) yield return _choice;
                yield return _add;
                yield return _list;
                yield return _empty;
                yield return _remove;
                if (_message.Text.Length > 0) yield return _message;
            }
        }

        public override void Refresh()
        {
            _shown = _items();
            _list.Count = _shown.Count;
            _list.Visible = _shown.Count > 0;
            _empty.Visible = _shown.Count == 0;
            _remove.Enabled = _list.SelectedIndex >= 0;
        }

        private void Add()
        {
            var why = _addItem(_input.Text, _choice?.SelectedIndex ?? 0);
            if (why is not null)
            {
                Show(why);
                Owner.Announce(why);
                return;
            }
            Show(string.Empty);
            _input.Text = string.Empty;
            Owner.Root.Focus(_input, announce: false);
        }

        private void RemoveAt(int index)
        {
            if (index < 0 || index >= _shown.Count) return;
            var said = _removeItem(index);
            Show(string.Empty);
            Owner.Say(said);
        }

        private void Show(string message)
        {
            if (_message.Text == message) return;
            var had = _message.Text.Length > 0;
            _message.Text = message;
            if (had != (message.Length > 0))
            {
                if (message.Length > 0) Owner._pageView.Add(_message); else Owner._pageView.Remove(_message);
            }
            Owner.RelayoutPage();
        }

        public override float Place(float x, float y, float width)
        {
            var scale = Math.Max(1f, Owner.Theme.TextScale);
            var h = ControlH;
            var captionH = _caption.HeightFor(Ui, width);
            _caption.Bounds = new RectF(x, y, width, captionH);
            var cursor = y + captionH + Px(4f);
            var addW = Math.Max(Px(84f), Owner.WantedWidth(_add) + Px(8f));
            var gap = Px(8f);
            var stepperW = _choice is null ? 0f : Px(230f) * scale;
            var oneLine = width - addW - gap - (_choice is null ? 0f : stepperW + gap) >= Px(170f);
            if (oneLine)
            {
                var inputW = width - addW - gap - (_choice is null ? 0f : stepperW + gap);
                _input.Bounds = new RectF(x, cursor, inputW, h);
                var next = x + inputW + gap;
                if (_choice is not null) { _choice.Bounds = new RectF(next, cursor, stepperW, h); next += stepperW + gap; }
                _add.Bounds = new RectF(next, cursor, addW, h);
                cursor += h;
            }
            else
            {
                _input.Bounds = new RectF(x, cursor, width, h);
                cursor += h + Px(8f);
                if (_choice is not null)
                {
                    var w = Math.Max(Px(120f), width - addW - gap);
                    _choice.Bounds = new RectF(x, cursor, w, h);
                    _add.Bounds = new RectF(x + w + gap, cursor, Math.Min(addW, width - w - gap), h);
                }
                else _add.Bounds = new RectF(x, cursor, Math.Min(width, addW), h);
                cursor += h;
            }
            if (_message.Text.Length > 0)
            {
                var mh = _message.HeightFor(Ui, width);
                _message.Bounds = new RectF(x, cursor + Px(4f), width, mh);
                cursor += Px(4f) + mh;
            }
            cursor += Px(10f);
            if (_shown.Count > 0)
            {
                var rowPx = Px(_list.RowHeightDp) * Math.Max(1f, Owner.Theme.TextScale * 0.9f);
                var rows = Math.Clamp(_shown.Count, 3, 5);
                var listH = rows * rowPx + Px(4f);
                _list.Bounds = new RectF(x, cursor, width, listH);
                cursor += listH;
            }
            else
            {
                var eh = _empty.HeightFor(Ui, width);
                _empty.Bounds = new RectF(x, cursor, width, eh);
                cursor += eh;
            }
            cursor += Px(8f);
            _remove.Bounds = new RectF(x, cursor, Math.Min(width, Owner.WantedWidth(_remove) + Px(12f)), h);
            cursor += h;
            return cursor - y;
        }
    }
}
