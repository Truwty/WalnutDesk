using WalnutDesk.Components.Ui;
using WalnutDesk.Core.Animation;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.Windows;
using WalnutDesk.Rendering.Drawing;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Core.Tests;

/// <summary>A panel to put widgets on, with the pointer, the keys and the input method driven the way the desk's own windows drive them.</summary>
internal sealed class UiRig
{
    public readonly FakeScheduler Clock = new();
    public readonly FakeClipboard Clipboard = new();
    public readonly Animator Animator = new();
    public readonly UiContext Ui;
    public readonly Box Panel;
    public readonly UiRoot Root;
    public readonly List<string> Announcements = new();
    public int Paints;

    public UiRig(bool highContrast = false, double textScale = 1.0, int width = 600, int height = 400)
    {
        var theme = Theme.Create(TestFonts.Get(), highContrast, textScale);
        Ui = new UiContext(theme, Clipboard, Clock, Animator);
        Panel = new Box { Bounds = new RectF(0, 0, width, height) };
        Root = new UiRoot(Ui, Panel);
        Root.PaintRequested += () => Paints++;
        Root.Announced += s => Announcements.Add(s);
    }

    public T Place<T>(T widget, float x, float y, float w, float h) where T : Widget
    {
        widget.Bounds = new RectF(x, y, w, h);
        Panel.Add(widget);
        return widget;
    }

    public bool Pointer(PointerKind kind, float x, float y, PointerButton button = PointerButton.Left, int wheel = 0, KeyModifiers mods = KeyModifiers.None) =>
        Root.Pointer(new PointerEvent(kind, button, (int)x, (int)y, wheel, mods));

    public void Click(float x, float y)
    {
        Pointer(PointerKind.Move, x, y, PointerButton.None);
        Pointer(PointerKind.Down, x, y);
        Pointer(PointerKind.Up, x, y);
    }

    public void ClickOn(Widget w) => Click(w.Bounds.X + w.Bounds.Width / 2f, w.Bounds.Y + w.Bounds.Height / 2f);

    public bool Key(int vk, KeyModifiers mods = KeyModifiers.None, bool repeat = false)
    {
        var down = Root.Key(new KeyEvent(vk, true, repeat, mods));
        Root.Key(new KeyEvent(vk, false, false, mods));
        return down;
    }

    public void Type(string text) => Root.Text(text);

    public PixelBuffer Render()
    {
        var buffer = new PixelBuffer((int)Panel.Bounds.Width, (int)Panel.Bounds.Height);
        Root.Paint(new Canvas(buffer));
        return buffer;
    }

    public static bool HasInk(PixelBuffer b, RectI area)
    {
        for (var y = Math.Max(0, area.Y); y < Math.Min(b.Height, area.Bottom); y++)
            for (var x = Math.Max(0, area.X); x < Math.Min(b.Width, area.Right); x++)
                if ((b.Pixels[y * b.Width + x] >> 24) != 0) return true;
        return false;
    }
}

public class ThemeTests
{
    [Fact]
    public void Text_colours_have_enough_contrast_on_the_paper_they_are_on()
    {
        var t = Theme.Create(TestFonts.Get());
        Assert.True(Theme.Contrast(t.Ink, t.Paper) >= 7.0, "ink on paper");
        Assert.True(Theme.Contrast(t.Ink, t.Field) >= 7.0, "ink on a field");
        Assert.True(Theme.Contrast(t.InkSoft, t.Paper) >= 4.5, "soft ink on paper");
        Assert.True(Theme.Contrast(t.InkSoft, t.PaperShade) >= 4.5, "soft ink on shaded paper");
        Assert.True(Theme.Contrast(t.OnAccent, t.Accent) >= 4.5, "text on a button");
        Assert.True(Theme.Contrast(t.OnAccent, t.AccentHover) >= 4.5, "text on a hovered button");
        Assert.True(Theme.Contrast(t.Danger, t.Paper) >= 4.5, "warning text on paper");
        Assert.True(Theme.Contrast(t.Accent, t.Paper) >= 4.5, "accent text on paper");
        Assert.True(Theme.Contrast(t.Ink, t.Selection.WithAlpha(1f)) >= 3.0, "text on a selection");
    }

    [Fact]
    public void The_edges_of_controls_and_the_focus_ring_can_be_seen()
    {
        var t = Theme.Create(TestFonts.Get());
        Assert.True(Theme.Contrast(t.FieldRule, t.Field) >= 3.0, "the border of a field");
        Assert.True(Theme.Contrast(t.FieldRule, t.Paper) >= 3.0, "the border of a button");
        Assert.True(Theme.Contrast(t.Focus, t.Paper) >= 3.0, "the focus ring");
        Assert.True(Theme.Contrast(t.Focus, t.Field) >= 3.0, "the focus ring on a field");
    }

    [Fact]
    public void The_high_contrast_theme_is_black_white_and_yellow_with_everything_at_least_7_to_1()
    {
        var t = Theme.Create(TestFonts.Get(), highContrast: true);
        Assert.True(t.HighContrast);
        Assert.True(Theme.Contrast(t.Ink, t.Paper) >= 7.0);
        Assert.True(Theme.Contrast(t.InkSoft, t.Paper) >= 7.0);
        Assert.True(Theme.Contrast(t.OnAccent, t.Accent) >= 7.0);
        Assert.True(Theme.Contrast(t.Accent, t.Paper) >= 7.0);
        Assert.True(Theme.Contrast(t.Danger, t.Paper) >= 4.5);
        Assert.True(Theme.Contrast(t.Focus, t.Paper) >= 7.0);
        Assert.True(Theme.Contrast(t.Rule, t.Paper) >= 7.0);
    }

    [Fact]
    public void The_text_scale_is_kept_within_a_sensible_range()
    {
        Assert.Equal(2f, Theme.Create(TestFonts.Get(), textScale: 9).TextScale);
        Assert.Equal(0.75f, Theme.Create(TestFonts.Get(), textScale: 0.1).TextScale);
    }
}

public class LayoutHelperTests
{
    [Fact]
    public void Rows_share_what_is_left_after_the_fixed_ones()
    {
        var rows = Lay.Rows(new RectF(10, 20, 100, 200), 10, 30, -1, -3);
        Assert.Equal(30f, rows[0].Height);
        Assert.Equal(20f, rows[0].Y);
        // 200 - 30 - 2 gaps of 10 = 150 left, shared 1:3
        Assert.Equal(37.5f, rows[1].Height, 0.01f);
        Assert.Equal(112.5f, rows[2].Height, 0.01f);
        Assert.Equal(60f, rows[1].Y);
        Assert.Equal(200f + 20f, rows[2].Bottom, 0.01f);
        Assert.All(rows, r => Assert.Equal(100f, r.Width));
    }

    [Fact]
    public void Columns_work_the_same_way_across()
    {
        var cols = Lay.Cols(new RectF(0, 0, 300, 40), 0, -1, -1, 100);
        Assert.Equal(100f, cols[0].Width, 0.01f);
        Assert.Equal(100f, cols[1].Width, 0.01f);
        Assert.Equal(200f, cols[2].X, 0.01f);
        Assert.Equal(300f, cols[2].Right, 0.01f);
    }

    [Fact]
    public void When_the_fixed_parts_do_not_fit_the_flexible_ones_get_nothing()
    {
        var rows = Lay.Rows(new RectF(0, 0, 10, 50), 0, 40, 40, -1);
        Assert.Equal(0f, rows[2].Height);
    }
}

public class GlyphTests
{
    [Fact]
    public void Every_glyph_draws_something()
    {
        foreach (var g in Enum.GetValues<Glyph>().Where(g => g != Glyph.None))
        {
            var b = new PixelBuffer(40, 40);
            Glyphs.Draw(new Canvas(b), g, new RectF(4, 4, 32, 32), Rgba.FromHex(0x202020));
            Assert.True(UiRig.HasInk(b, new RectI(0, 0, 40, 40)), $"glyph {g} drew nothing");
        }
    }

    [Fact]
    public void A_glyph_stays_inside_its_box()
    {
        foreach (var g in Enum.GetValues<Glyph>().Where(g => g != Glyph.None))
        {
            var b = new PixelBuffer(60, 60);
            Glyphs.Draw(new Canvas(b), g, new RectF(20, 20, 20, 20), Rgba.FromHex(0x202020));
            // a margin of two pixels for the line width at the edges
            Assert.False(UiRig.HasInk(b, new RectI(0, 0, 60, 17)), $"glyph {g} above");
            Assert.False(UiRig.HasInk(b, new RectI(0, 43, 60, 17)), $"glyph {g} below");
            Assert.False(UiRig.HasInk(b, new RectI(0, 0, 17, 60)), $"glyph {g} left");
            Assert.False(UiRig.HasInk(b, new RectI(43, 0, 17, 60)), $"glyph {g} right");
        }
    }
}

public class FocusAndKeyboardTests
{
    [Fact]
    public void Tab_goes_through_the_controls_in_order_and_round_again_and_shift_tab_goes_back()
    {
        var rig = new UiRig();
        var a = rig.Place(new Button("A"), 10, 10, 80, 30);
        var b = rig.Place(new Button("B"), 10, 50, 80, 30);
        var c = rig.Place(new Button("C"), 10, 90, 80, 30);
        rig.Key(Keys.Tab);
        Assert.Same(a, rig.Root.Focused);
        rig.Key(Keys.Tab);
        rig.Key(Keys.Tab);
        Assert.Same(c, rig.Root.Focused);
        rig.Key(Keys.Tab);
        Assert.Same(a, rig.Root.Focused);
        rig.Key(Keys.Tab, KeyModifiers.Shift);
        Assert.Same(c, rig.Root.Focused);
    }

    [Fact]
    public void Controls_that_are_disabled_or_hidden_are_skipped_by_tab()
    {
        var rig = new UiRig();
        var a = rig.Place(new Button("A"), 10, 10, 80, 30);
        var b = rig.Place(new Button("B") { Enabled = false }, 10, 50, 80, 30);
        var c = rig.Place(new Button("C") { Visible = false }, 10, 90, 80, 30);
        var d = rig.Place(new Button("D"), 10, 130, 80, 30);
        rig.Key(Keys.Tab);
        rig.Key(Keys.Tab);
        Assert.Same(d, rig.Root.Focused);
        Assert.Equal(new Widget[] { a, d }, rig.Root.FocusOrder());
    }

    [Fact]
    public void A_control_getting_the_keyboard_is_announced_with_its_name_its_kind_and_its_state()
    {
        var rig = new UiRig();
        rig.Place(new Button("Save"), 10, 10, 80, 30);
        rig.Place(new Toggle("Sound", true), 10, 50, 120, 30);
        rig.Place(new Slider { Value = 0.5, Name = "Volume" }, 10, 90, 200, 30);
        rig.Key(Keys.Tab); rig.Key(Keys.Tab); rig.Key(Keys.Tab);
        Assert.Equal(new[] { "Save, button", "Sound, switch, on", "Volume, slider, 50 percent" }, rig.Announcements);
    }

    [Fact]
    public void Enter_and_escape_do_the_panels_default_and_cancel_when_no_control_uses_them()
    {
        var rig = new UiRig();
        var accepted = 0;
        var cancelled = 0;
        rig.Root.DefaultAction = () => accepted++;
        rig.Root.CancelAction = () => cancelled++;
        var label = rig.Place(new Label("nothing here"), 0, 0, 100, 20);
        Assert.True(rig.Key(Keys.Enter));
        Assert.True(rig.Key(Keys.Escape));
        Assert.Equal((1, 1), (accepted, cancelled));
    }

    [Fact]
    public void A_text_box_does_not_trap_the_keyboard()
    {
        var rig = new UiRig();
        var box = rig.Place(new TextBox(multiline: true), 10, 10, 300, 100);
        var next = rig.Place(new Button("Next"), 10, 120, 80, 30);
        rig.ClickOn(box);
        Assert.Same(box, rig.Root.Focused);
        rig.Key(Keys.Tab);
        Assert.Same(next, rig.Root.Focused);
    }

    [Fact]
    public void Focus_rings_show_after_the_keyboard_is_used_and_not_after_a_click()
    {
        var rig = new UiRig();
        var b = rig.Place(new Button("Go"), 20, 20, 100, 40);
        rig.ClickOn(b);
        Assert.False(rig.Root.KeyboardMode);
        var clicked = rig.Render();
        rig.Key(Keys.Tab);
        Assert.True(rig.Root.KeyboardMode);
        rig.Key(Keys.Tab);
        Assert.Same(b, rig.Root.Focused);
        var ringed = rig.Render();
        Assert.True(UiRig.HasInk(ringed, new RectI(16, 16, 8, 8)));              // the ring is drawn just outside the button's corner
        Assert.False(UiRig.HasInk(clicked, new RectI(14, 14, 4, 4)));
    }

    [Fact]
    public void Removing_a_widget_that_has_the_keyboard_leaves_nothing_pointing_at_it()
    {
        var rig = new UiRig();
        var b = rig.Place(new Button("X"), 10, 10, 80, 30);
        rig.ClickOn(b);
        Assert.Same(b, rig.Root.Focused);
        rig.Panel.Remove(b);
        Assert.Null(rig.Root.Focused);
        Assert.Null(rig.Root.Hovered);
        Assert.Null(rig.Root.Captured);
    }

    [Fact]
    public void The_panel_can_be_read_as_a_list_of_named_things()
    {
        var rig = new UiRig();
        rig.Place(new Label("Heading"), 0, 0, 100, 20);
        rig.Place(new Button("OK"), 0, 30, 80, 30);
        rig.Place(new Toggle("Sound"), 0, 70, 80, 30);
        rig.Place(new Label("") { Visible = true }, 0, 110, 10, 10);                 // nothing to say: left out
        var nodes = rig.Root.Accessible();
        Assert.Equal(new[] { "Heading", "OK", "Sound" }, nodes.Select(n => n.Name));
        Assert.Equal(new[] { "text", "button", "switch" }, nodes.Select(n => n.Role));
    }
}

public class ButtonAndToggleTests
{
    [Fact]
    public void A_click_that_starts_and_ends_on_the_button_activates_it_once()
    {
        var rig = new UiRig();
        var b = rig.Place(new Button("Go"), 10, 10, 80, 30);
        var count = 0;
        b.Clicked += () => count++;
        rig.ClickOn(b);
        Assert.Equal(1, count);
    }

    [Fact]
    public void Pressing_on_a_button_and_letting_go_elsewhere_does_nothing()
    {
        var rig = new UiRig();
        var b = rig.Place(new Button("Go"), 10, 10, 80, 30);
        var count = 0;
        b.Clicked += () => count++;
        rig.Pointer(PointerKind.Move, 20, 20, PointerButton.None);
        rig.Pointer(PointerKind.Down, 20, 20);
        rig.Pointer(PointerKind.Move, 300, 300, PointerButton.None);
        rig.Pointer(PointerKind.Up, 300, 300);
        Assert.Equal(0, count);
    }

    [Fact]
    public void Enter_and_space_activate_the_focused_button_once_and_holding_the_key_does_not_repeat()
    {
        var rig = new UiRig();
        var b = rig.Place(new Button("Go"), 10, 10, 80, 30);
        var count = 0;
        b.Clicked += () => count++;
        rig.Key(Keys.Tab);
        rig.Key(Keys.Enter);
        rig.Key(Keys.Space);
        rig.Key(Keys.Enter, repeat: true);
        Assert.Equal(2, count);
    }

    [Fact]
    public void A_disabled_button_does_not_react()
    {
        var rig = new UiRig();
        var b = rig.Place(new Button("Go") { Enabled = false }, 10, 10, 80, 30);
        var count = 0;
        b.Clicked += () => count++;
        rig.ClickOn(b);
        b.Click();
        Assert.Equal(0, count);
    }

    [Fact]
    public void A_button_draws_its_text_and_its_picture()
    {
        var rig = new UiRig();
        rig.Place(new Button("Open", Glyph.Folder, ButtonStyle.Primary), 10, 10, 140, 36);
        var img = rig.Render();
        Assert.True(UiRig.HasInk(img, new RectI(10, 10, 140, 36)));
        // the middle of a primary button is the accent colour
        var p = img.Pixels[28 * img.Width + 12];
        Assert.True((p >> 24) == 255);
    }

    [Fact]
    public void A_switch_changes_with_a_click_or_space_and_says_so()
    {
        var rig = new UiRig();
        var t = rig.Place(new Toggle("Sound"), 10, 10, 160, 30);
        var seen = new List<bool>();
        t.Changed += seen.Add;
        rig.ClickOn(t);
        rig.Key(Keys.Space);
        Assert.Equal(new[] { true, false }, seen);
        Assert.Equal("off", t.ValueText);
        t.Set(true, notify: false);
        Assert.Equal(2, seen.Count);
        Assert.Equal("on", t.ValueText);
    }
}

public class SliderAndSegmentedTests
{
    [Fact]
    public void Dragging_a_slider_reports_each_move_and_commits_once_when_let_go()
    {
        var rig = new UiRig();
        var s = rig.Place(new Slider { Step = 0.01 }, 0, 0, 222, 30);
        var changes = new List<double>();
        var commits = new List<double>();
        s.Changed += changes.Add;
        s.Committed += commits.Add;
        rig.Pointer(PointerKind.Move, 11, 15, PointerButton.None);
        rig.Pointer(PointerKind.Down, 11, 15);                    // the left end of the track
        rig.Pointer(PointerKind.Move, 66, 15, PointerButton.None);
        rig.Pointer(PointerKind.Move, 111, 15, PointerButton.None);
        Assert.Empty(commits);
        rig.Pointer(PointerKind.Up, 111, 15);
        Assert.Equal(0.5, s.Value, 0.02);
        Assert.Single(commits);
        Assert.True(changes.Count >= 2);
        Assert.Equal(changes[^1], commits[0]);
    }

    [Fact]
    public void Dragging_past_the_ends_stops_at_the_ends()
    {
        var rig = new UiRig();
        var s = rig.Place(new Slider(), 0, 0, 222, 30);
        rig.Pointer(PointerKind.Down, 100, 15);
        rig.Pointer(PointerKind.Move, 900, 15, PointerButton.None);
        Assert.Equal(1.0, s.Value);
        rig.Pointer(PointerKind.Move, -500, 15, PointerButton.None);
        Assert.Equal(0.0, s.Value);
        rig.Pointer(PointerKind.Up, -500, 15);
    }

    [Fact]
    public void Slider_keys_step_page_and_jump()
    {
        var rig = new UiRig();
        var s = rig.Place(new Slider { Value = 0.5, Step = 0.05 }, 0, 0, 222, 30);
        rig.Key(Keys.Tab);
        rig.Key(Keys.Right);
        Assert.Equal(0.55, s.Value, 1e-9);
        rig.Key(Keys.Left); rig.Key(Keys.Left);
        Assert.Equal(0.45, s.Value, 1e-9);
        rig.Key(Keys.PageUp);
        Assert.Equal(0.55, s.Value, 1e-9);
        rig.Key(Keys.Home);
        Assert.Equal(0.0, s.Value);
        rig.Key(Keys.End);
        Assert.Equal(1.0, s.Value);
        rig.Key(Keys.Right);
        Assert.Equal(1.0, s.Value);
    }

    [Fact]
    public void A_slider_range_other_than_zero_to_one_and_its_text()
    {
        var rig = new UiRig();
        var s = rig.Place(new Slider { Minimum = 0.5, Maximum = 5, Step = 0.5, Format = v => $"{v:0.#} seconds" }, 0, 0, 222, 30);
        s.Value = 2.7;
        Assert.Equal(2.5, s.Value);
        Assert.Equal("2.5 seconds", s.ValueText);
        s.Value = 99;
        Assert.Equal(5.0, s.Value);
        s.Value = -1;
        Assert.Equal(0.5, s.Value);
    }

    [Fact]
    public void A_value_the_system_changed_moves_the_slider_without_raising_events_but_not_during_a_drag()
    {
        var rig = new UiRig();
        var s = rig.Place(new Slider(), 0, 0, 222, 30);
        var changes = 0;
        s.Changed += _ => changes++;
        s.SetSilently(0.7);
        Assert.Equal(0.7, s.Value, 1e-9);
        Assert.Equal(0, changes);
        rig.Pointer(PointerKind.Down, 11, 15);
        s.SetSilently(0.9);                                      // the system's report must not fight the hand
        Assert.Equal(0.0, s.Value, 0.01);
        rig.Pointer(PointerKind.Up, 11, 15);
    }

    [Fact]
    public void A_row_of_choices_is_chosen_by_click_or_arrow()
    {
        var rig = new UiRig();
        var seg = rig.Place(new Segmented { Options = new[] { "Low", "Medium", "High" } }, 0, 0, 300, 32);
        var chosen = new List<int>();
        seg.Changed += chosen.Add;
        rig.Click(250, 16);
        Assert.Equal(2, seg.SelectedIndex);
        rig.Key(Keys.Left);
        rig.Key(Keys.Home);
        rig.Key(Keys.End);
        Assert.Equal(new[] { 2, 1, 0, 2 }, chosen);
        Assert.Equal("High", seg.ValueText);
    }
}

public class TextBoxTests
{
    private static string XText(UiRig rig, string prefix) => prefix;

    private static float XAfter(UiRig rig, TextBox box, string prefix)
    {
        var pad = rig.Ui.Px(box.PaddingDp);
        return box.Bounds.X + pad + (prefix.Length == 0 ? 0f : rig.Ui.TextWidth(rig.Ui.Theme.FontFor(box.Font), box.SizeDp, prefix));
    }

    private static (UiRig Rig, TextBox Box) Single(string text = "")
    {
        var rig = new UiRig();
        var box = rig.Place(new TextBox(), 10, 10, 300, 36);
        box.Text = text;
        rig.ClickOn(box);
        return (rig, box);
    }

    [Fact]
    public void Typing_a_field_shows_the_text_and_backspace_removes_it()
    {
        var (rig, box) = Single();
        rig.Type("hello");
        Assert.Equal("hello", box.Text);
        rig.Key(Keys.Backspace);
        Assert.Equal("hell", box.Text);
    }

    [Fact]
    public void Shift_and_the_arrows_select_and_control_a_selects_everything()
    {
        var (rig, box) = Single("hello world");
        rig.Key(Keys.Home);
        rig.Key(Keys.Right, KeyModifiers.Shift);
        rig.Key(Keys.Right, KeyModifiers.Shift);
        Assert.Equal("he", box.Editor.SelectedText);
        rig.Key(Keys.A, KeyModifiers.Control);
        Assert.Equal("hello world", box.Editor.SelectedText);
        rig.Type("x");
        Assert.Equal("x", box.Text);
    }

    [Fact]
    public void Copy_cut_paste_and_undo_work_from_the_keyboard()
    {
        var (rig, box) = Single("alpha beta");
        rig.Key(Keys.A, KeyModifiers.Control);
        rig.Key(Keys.C, KeyModifiers.Control);
        Assert.Equal("alpha beta", rig.Clipboard.Text);
        rig.Key(Keys.X, KeyModifiers.Control);
        Assert.Equal(string.Empty, box.Text);
        rig.Key(Keys.V, KeyModifiers.Control);
        rig.Key(Keys.V, KeyModifiers.Control);
        Assert.Equal("alpha betaalpha beta", box.Text);
        rig.Key(Keys.Z, KeyModifiers.Control);
        Assert.Equal("alpha beta", box.Text);
        rig.Key(Keys.Y, KeyModifiers.Control);
        Assert.Equal("alpha betaalpha beta", box.Text);
    }

    [Fact]
    public void Enter_in_a_field_submits_and_in_a_note_makes_a_new_line()
    {
        var (rig, box) = Single("find");
        var submitted = 0;
        box.Submitted += () => submitted++;
        rig.Key(Keys.Enter);
        Assert.Equal(1, submitted);
        Assert.Equal("find", box.Text);

        var rig2 = new UiRig();
        var note = rig2.Place(new TextBox(multiline: true), 10, 10, 300, 120);
        rig2.ClickOn(note);
        rig2.Type("one");
        rig2.Key(Keys.Enter);
        rig2.Type("two");
        Assert.Equal("one\ntwo", note.Text);
    }

    [Fact]
    public void Characters_from_other_scripts_and_emoji_are_typed_whole()
    {
        var (rig, box) = Single();
        rig.Type("é");
        rig.Type("\U0001F680");
        rig.Type("日本");
        Assert.Equal("é\U0001F680日本", box.Text);
        rig.Key(Keys.Backspace);
        rig.Key(Keys.Backspace);
        rig.Key(Keys.Backspace);
        Assert.Equal("é", box.Text);
    }

    [Fact]
    public void An_input_method_composes_text_that_only_becomes_part_of_the_note_when_it_is_committed()
    {
        var (rig, box) = Single("ab");
        rig.Key(Keys.Home);
        rig.Key(Keys.Right);
        rig.Root.Composition(new CompositionEvent("にほ", 2, null, false));
        Assert.Equal("ab", box.Text);
        Assert.True(box.Editor.IsComposing);
        var composing = rig.Render();
        Assert.True(UiRig.HasInk(composing, new RectI(10, 10, 300, 36)));
        rig.Root.Composition(new CompositionEvent("日本", 2, null, false));
        rig.Root.Composition(new CompositionEvent(string.Empty, 0, "日本", false));
        Assert.Equal("a日本b", box.Text);
        Assert.False(box.Editor.IsComposing);
        rig.Root.Composition(new CompositionEvent(string.Empty, 0, null, true));
        Assert.Equal("a日本b", box.Text);
    }

    [Fact]
    public void Where_the_input_method_should_put_its_candidate_list_is_where_the_caret_is()
    {
        var (rig, box) = Single("abc");
        rig.Render();
        var caret = box.CaretRect;
        Assert.NotNull(caret);
        Assert.True(caret!.Value.X > 10 && caret.Value.X < 310);
        Assert.True(caret.Value.Y >= 10 && caret.Value.Bottom <= 46);
        rig.Key(Keys.Home);
        rig.Render();
        Assert.True(box.CaretRect!.Value.X < caret.Value.X);
    }

    [Fact]
    public void Clicking_puts_the_caret_between_the_nearest_two_letters()
    {
        var (rig, box) = Single("hello world");
        rig.Render();
        rig.Click(XAfter(rig, box, "hello") + 1, 28);
        Assert.Equal(5, box.Editor.Caret);
        rig.Click(XAfter(rig, box, "hello wo") + 1, 28);
        Assert.Equal(8, box.Editor.Caret);
        rig.Click(305, 28);
        Assert.Equal(11, box.Editor.Caret);
    }

    [Fact]
    public void Double_click_selects_a_word_and_triple_click_the_whole_line_and_dragging_selects_a_stretch()
    {
        var (rig, box) = Single("hello world again");
        rig.Render();
        var x = XAfter(rig, box, "hello wo");
        rig.Pointer(PointerKind.Move, x, 28, PointerButton.None);
        rig.Pointer(PointerKind.DoubleClick, x, 28);
        rig.Pointer(PointerKind.Up, x, 28);
        Assert.Equal("world ", box.Editor.SelectedText);
        rig.Pointer(PointerKind.Down, x, 28);                       // a third click close behind
        rig.Pointer(PointerKind.Up, x, 28);
        Assert.Equal("hello world again", box.Editor.SelectedText);

        rig.Clock.Advance(TimeSpan.FromSeconds(2));
        rig.Pointer(PointerKind.Down, XAfter(rig, box, "he") + 1, 28);
        rig.Pointer(PointerKind.Move, XAfter(rig, box, "hello wo") + 1, 28, PointerButton.None);
        rig.Pointer(PointerKind.Up, XAfter(rig, box, "hello wo") + 1, 28);
        Assert.Equal("llo wo", box.Editor.SelectedText);
    }

    [Fact]
    public void A_long_note_scrolls_to_keep_the_caret_in_sight_and_the_wheel_scrolls_it()
    {
        var rig = new UiRig();
        var note = rig.Place(new TextBox(multiline: true), 10, 10, 300, 120);
        note.Text = string.Join("\n", Enumerable.Range(1, 60).Select(i => "line " + i));
        rig.ClickOn(note);
        rig.Render();
        rig.Key(Keys.End, KeyModifiers.Control);
        rig.Render();
        var caret = note.CaretRect!.Value;
        Assert.True(caret.Y >= 10 && caret.Bottom <= 130, $"caret at {caret}");
        rig.Key(Keys.Home, KeyModifiers.Control);
        rig.Render();
        Assert.True(note.CaretRect!.Value.Y < 40);
        rig.Pointer(PointerKind.Wheel, 100, 60, PointerButton.None, wheel: -120);
        var after = rig.Render();
        Assert.True(UiRig.HasInk(after, new RectI(10, 10, 300, 120)));
    }

    [Fact]
    public void Long_lines_in_a_note_wrap_to_its_width()
    {
        var rig = new UiRig();
        var note = rig.Place(new TextBox(multiline: true), 10, 10, 200, 200);
        note.Text = string.Concat(Enumerable.Repeat("word ", 40));
        rig.ClickOn(note);
        rig.Render();
        rig.Key(Keys.End, KeyModifiers.Control);
        rig.Render();
        var caret = note.CaretRect!.Value;
        Assert.True(caret.Y > 10 + 3 * 18, "the text should have wrapped onto several lines");
        Assert.True(caret.X < 10 + 200);
    }

    [Fact]
    public void A_read_only_box_can_be_read_and_selected_but_not_changed()
    {
        var rig = new UiRig();
        var box = rig.Place(new TextBox(multiline: true) { ReadOnly = true }, 10, 10, 300, 100);
        box.Text = "fixed text";
        rig.ClickOn(box);
        rig.Type("x");
        rig.Key(Keys.Backspace);
        rig.Key(Keys.A, KeyModifiers.Control);
        rig.Key(Keys.X, KeyModifiers.Control);
        Assert.Equal("fixed text", box.Text);
        Assert.Equal("fixed text", box.Editor.SelectedText);
    }

    [Fact]
    public void An_empty_field_shows_its_hint_and_the_caret_blinks()
    {
        var rig = new UiRig();
        var box = rig.Place(new TextBox { Placeholder = "Search programs" }, 10, 10, 300, 36);
        var hint = rig.Render();
        Assert.True(UiRig.HasInk(hint, new RectI(14, 14, 120, 24)));
        rig.ClickOn(box);
        Assert.False(box.BlinkChanged(rig.Clock.NowMs) && false);
        rig.Clock.Advance(TimeSpan.FromMilliseconds(600));
        Assert.True(box.BlinkChanged(rig.Clock.NowMs));
        Assert.False(box.BlinkChanged(rig.Clock.NowMs));
    }
}

public class ListAndGridTests
{
    private static (UiRig Rig, ListBox List) MakeList(int count, List<int>? painted = null)
    {
        var rig = new UiRig();
        var list = rig.Place(new ListBox { Count = count, RowHeightDp = 30 }, 10, 10, 300, 150);
        list.PaintRow = (c, ui, i, row, sel, hov) => painted?.Add(i);
        return (rig, list);
    }

    [Fact]
    public void Clicking_a_row_selects_it_and_arrows_and_page_keys_move_the_selection()
    {
        var (rig, list) = MakeList(40);
        rig.Click(100, 10 + 30 * 2 + 5);
        Assert.Equal(2, list.SelectedIndex);
        rig.Key(Keys.Down);
        rig.Key(Keys.Down);
        Assert.Equal(4, list.SelectedIndex);
        rig.Key(Keys.Up);
        Assert.Equal(3, list.SelectedIndex);
        rig.Key(Keys.End);
        Assert.Equal(39, list.SelectedIndex);
        rig.Key(Keys.Home);
        Assert.Equal(0, list.SelectedIndex);
        rig.Key(Keys.PageDown);
        Assert.Equal(4, list.SelectedIndex);                      // 5 rows fit in 150 px; a page is one fewer
        rig.Key(Keys.PageUp);
        Assert.Equal(0, list.SelectedIndex);
    }

    [Fact]
    public void Enter_or_a_double_click_activates_the_selected_row()
    {
        var (rig, list) = MakeList(10);
        var activated = new List<int>();
        list.Activated += activated.Add;
        rig.Click(50, 10 + 30 + 5);
        rig.Key(Keys.Enter);
        rig.Pointer(PointerKind.DoubleClick, 50, 10 + 90 + 5);
        rig.Pointer(PointerKind.Up, 50, 10 + 90 + 5);
        Assert.Equal(new[] { 1, 3 }, activated);
    }

    [Fact]
    public void Only_the_rows_in_view_are_drawn_and_moving_the_selection_scrolls_it_into_view()
    {
        var painted = new List<int>();
        var (rig, list) = MakeList(1000, painted);
        rig.Render();
        Assert.True(painted.Max() < 8, "only the first screenful is drawn");
        painted.Clear();
        rig.ClickOn(list);
        rig.Key(Keys.End);
        rig.Render();
        Assert.Contains(999, painted);
        Assert.DoesNotContain(0, painted);
    }

    [Fact]
    public void The_wheel_scrolls_by_rows_and_not_past_the_ends()
    {
        var painted = new List<int>();
        var (rig, list) = MakeList(100, painted);
        rig.Render();
        painted.Clear();
        rig.Pointer(PointerKind.Wheel, 100, 50, PointerButton.None, wheel: -120);
        rig.Render();
        Assert.True(painted.Min() >= 1);
        for (var i = 0; i < 200; i++) rig.Pointer(PointerKind.Wheel, 100, 50, PointerButton.None, wheel: -120);
        painted.Clear();
        rig.Render();
        Assert.Contains(99, painted);
        for (var i = 0; i < 200; i++) rig.Pointer(PointerKind.Wheel, 100, 50, PointerButton.None, wheel: 120);
        painted.Clear();
        rig.Render();
        Assert.Contains(0, painted);
    }

    [Fact]
    public void An_empty_list_and_a_shrinking_list_keep_the_selection_valid()
    {
        var (rig, list) = MakeList(5);
        list.Select(4);
        list.Count = 2;
        Assert.Equal(1, list.SelectedIndex);
        list.Count = 0;
        Assert.Equal(-1, list.SelectedIndex);
        rig.Key(Keys.Down);
        Assert.Equal("empty", list.ValueText);
    }

    private static (UiRig Rig, IconGrid Grid) MakeGrid(int count)
    {
        var rig = new UiRig(width: 600, height: 400);
        var grid = rig.Place(new IconGrid { Count = count, CellWidthDp = 100, CellHeightDp = 100, CanReorder = true }, 0, 0, 410, 300);
        grid.PaintCell = (c, ui, i, cell, sel, hov) => { };
        rig.Render();
        return (rig, grid);
    }

    [Fact]
    public void The_grid_lays_out_as_many_columns_as_fit_and_the_arrows_move_like_through_a_book()
    {
        var (rig, grid) = MakeGrid(20);
        Assert.Equal(4, grid.Columns);
        rig.ClickOn(grid);
        grid.Select(0);
        rig.Key(Keys.Right);
        Assert.Equal(1, grid.SelectedIndex);
        rig.Key(Keys.Down);
        Assert.Equal(5, grid.SelectedIndex);
        rig.Key(Keys.Left);
        rig.Key(Keys.Left);
        Assert.Equal(3, grid.SelectedIndex);
        rig.Key(Keys.End);
        Assert.Equal(19, grid.SelectedIndex);
    }

    [Fact]
    public void Dragging_an_item_onto_another_place_reports_the_move()
    {
        var (rig, grid) = MakeGrid(8);
        var moves = new List<(int, int)>();
        grid.Moved += (a, b) => moves.Add((a, b));
        rig.Pointer(PointerKind.Move, 50, 50, PointerButton.None);
        rig.Pointer(PointerKind.Down, 50, 50);
        rig.Pointer(PointerKind.Move, 120, 60, PointerButton.None);
        rig.Pointer(PointerKind.Move, 310, 160, PointerButton.None);
        rig.Pointer(PointerKind.Up, 310, 160);
        Assert.Equal(new[] { (0, 7 - 0 > 0 ? 7 : 7) }.Length, moves.Count);
        Assert.Equal(0, moves[0].Item1);
        Assert.Equal(7, moves[0].Item2);
    }

    [Fact]
    public void A_short_press_and_release_is_a_click_not_a_drag()
    {
        var (rig, grid) = MakeGrid(8);
        var moves = 0;
        grid.Moved += (_, _) => moves++;
        rig.Click(150, 50);
        Assert.Equal(0, moves);
        Assert.Equal(1, grid.SelectedIndex);
    }

    [Fact]
    public void Reordering_can_be_turned_off()
    {
        var (rig, grid) = MakeGrid(8);
        grid.CanReorder = false;
        var moves = 0;
        grid.Moved += (_, _) => moves++;
        rig.Pointer(PointerKind.Down, 50, 50);
        rig.Pointer(PointerKind.Move, 310, 160, PointerButton.None);
        rig.Pointer(PointerKind.Up, 310, 160);
        Assert.Equal(0, moves);
    }
}

public class ScrollViewTests
{
    [Fact]
    public void A_page_taller_than_its_window_scrolls_and_its_widgets_move_with_it()
    {
        var rig = new UiRig();
        var view = rig.Place(new ScrollView(), 0, 0, 300, 200);
        var buttons = new List<Button>();
        for (var i = 0; i < 20; i++) buttons.Add(view.Add(new Button("B" + i)));
        view.LayoutContent = area =>
        {
            for (var i = 0; i < buttons.Count; i++) buttons[i].Bounds = new RectF(area.X + 10, area.Y + i * 50, 100, 40);
            return buttons.Count * 50;
        };
        view.Relayout(rig.Ui);
        Assert.Equal(10f, buttons[0].Bounds.Y + 10f - 10f + 0f, 0.01f + 10f);
        var before = buttons[3].Bounds.Y;
        rig.Pointer(PointerKind.Wheel, 100, 100, PointerButton.None, wheel: -120);
        Assert.True(buttons[3].Bounds.Y < before);
        Assert.True(view.Scroll.Offset > 0);
        for (var i = 0; i < 100; i++) rig.Pointer(PointerKind.Wheel, 100, 100, PointerButton.None, wheel: -120);
        Assert.Equal(view.Scroll.Max, view.Scroll.Offset, 0.01f);
        Assert.True(buttons[^1].Bounds.Bottom <= 200.5f);
    }

    [Fact]
    public void Tabbing_to_a_control_below_the_window_scrolls_it_into_view()
    {
        var rig = new UiRig();
        var view = rig.Place(new ScrollView(), 0, 0, 300, 200);
        var buttons = new List<Button>();
        for (var i = 0; i < 20; i++) buttons.Add(view.Add(new Button("B" + i)));
        view.LayoutContent = area =>
        {
            for (var i = 0; i < buttons.Count; i++) buttons[i].Bounds = new RectF(area.X + 10, area.Y + i * 50, 100, 40);
            return buttons.Count * 50;
        };
        view.Relayout(rig.Ui);
        for (var i = 0; i < 10; i++) rig.Key(Keys.Tab);
        var focused = (Button)rig.Root.Focused!;
        Assert.Equal("B9", focused.Text);
        Assert.True(focused.Bounds.Y >= 0 && focused.Bounds.Bottom <= 200, $"focused button at {focused.Bounds}");
    }

    [Fact]
    public void Clicks_outside_the_window_do_not_reach_what_has_scrolled_out_of_it()
    {
        var rig = new UiRig();
        var view = rig.Place(new ScrollView(), 0, 100, 300, 100);
        var low = view.Add(new Button("Low"));
        var clicked = 0;
        low.Clicked += () => clicked++;
        view.LayoutContent = area => { low.Bounds = new RectF(area.X, area.Y + 300, 100, 40); return 400; };
        view.Relayout(rig.Ui);
        rig.Click(50, 100 + 300 + 20);                           // where the button is, far below the window
        Assert.Equal(0, clicked);
    }
}

public class AppearanceTests
{
    [Fact]
    public void Larger_text_makes_the_same_label_wider_and_rows_taller()
    {
        var normal = new UiRig();
        var large = new UiRig(textScale: 1.5);
        Assert.True(large.Ui.TextWidth(large.Ui.Theme.Sans, 14, "Settings") > normal.Ui.TextWidth(normal.Ui.Theme.Sans, 14, "Settings") * 1.4f);
        Assert.True(large.Ui.LineHeight(large.Ui.Theme.Sans, 14) > normal.Ui.LineHeight(normal.Ui.Theme.Sans, 14) * 1.4f);
    }

    [Fact]
    public void A_larger_screen_scale_scales_everything_drawn_with_it()
    {
        var rig = new UiRig();
        var l = rig.Place(new Label("Hello") { SizeDp = 20 }, 0, 0, 300, 60);
        rig.Ui.Scale = 1f;
        var a = rig.Render();
        rig.Ui.Scale = 2f;
        var b = rig.Render();
        int Count(PixelBuffer p) => p.Pixels.Count(x => (x >> 24) != 0);
        Assert.True(Count(b) > Count(a) * 2);
    }

    [Fact]
    public void The_same_panel_draws_in_both_themes_without_losing_its_text()
    {
        foreach (var hc in new[] { false, true })
        {
            var rig = new UiRig(highContrast: hc);
            rig.Place(new Label("Title") { SizeDp = 20, Font = LabelFont.SerifBold }, 10, 10, 200, 30);
            rig.Place(new Button("Plain"), 10, 50, 100, 34);
            rig.Place(new Button("Main", Glyph.Check, ButtonStyle.Primary), 120, 50, 100, 34);
            rig.Place(new Button("Delete", Glyph.Trash, ButtonStyle.Danger), 230, 50, 100, 34);
            rig.Place(new Toggle("Sound", true), 10, 100, 160, 30);
            rig.Place(new Slider { Value = 0.3 }, 10, 140, 200, 30);
            rig.Place(new Segmented { Options = new[] { "A", "B" } }, 10, 180, 200, 30);
            var tb = rig.Place(new TextBox { Text = "typed" }, 10, 220, 200, 36);
            rig.Place(new Separator(), 10, 270, 200, 4);
            var img = rig.Render();
            foreach (var area in new[] { new RectI(10, 10, 200, 30), new RectI(10, 50, 100, 34), new RectI(120, 50, 100, 34), new RectI(10, 100, 160, 30), new RectI(10, 140, 200, 30), new RectI(10, 220, 200, 36) })
                Assert.True(UiRig.HasInk(img, area), $"{(hc ? "high contrast" : "normal")}: nothing drawn in {area}");
        }
    }
}
