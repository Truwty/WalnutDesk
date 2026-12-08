using WalnutDesk.Components.Editing;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Core.Tests;

public class TextEditorTests
{
    private const string Rocket = "\U0001F680";                  // one character outside the Basic Multilingual Plane (two UTF-16 units)
    private const string Technologist = "\U0001F469‍\U0001F4BB"; // woman + joiner + laptop: one emoji made of three
    private const string EAcute = "é";                       // a letter and a separate accent

    [Fact]
    public void Typing_puts_text_at_the_caret_and_moves_it()
    {
        var e = new TextEditor("ac");
        e.SetCaret(1);
        e.Insert("b");
        Assert.Equal("abc", e.Text);
        Assert.Equal(2, e.Caret);
        Assert.False(e.HasSelection);
    }

    [Fact]
    public void Typing_over_a_selection_replaces_it()
    {
        var e = new TextEditor("hello world");
        e.SetCaret(6);
        e.SetCaret(11, extend: true);
        Assert.Equal("world", e.SelectedText);
        e.Insert("there");
        Assert.Equal("hello there", e.Text);
        Assert.Equal(11, e.Caret);
    }

    [Fact]
    public void Backspace_removes_one_whole_character_whatever_it_is_made_of()
    {
        foreach (var piece in new[] { "x", Rocket, EAcute, Technologist, "\U0001F1EC\U0001F1E7" /* a flag: two regional indicators */ })
        {
            var e = new TextEditor("ab" + piece);
            e.Backspace();
            Assert.Equal("ab", e.Text);
        }
    }

    [Fact]
    public void Delete_removes_the_character_after_the_caret_whole()
    {
        var e = new TextEditor(Technologist + "z");
        e.SetCaret(0);
        e.Delete();
        Assert.Equal("z", e.Text);
        e.Delete();
        Assert.Equal(string.Empty, e.Text);
        e.Delete();                       // nothing left: nothing happens
        Assert.Equal(string.Empty, e.Text);
    }

    [Fact]
    public void Backspace_at_the_start_does_nothing_and_does_not_create_an_undo_step()
    {
        var e = new TextEditor("a");
        e.SetCaret(0);
        e.Backspace();
        Assert.Equal("a", e.Text);
        Assert.False(e.CanUndo);
    }

    [Fact]
    public void Control_backspace_and_delete_work_by_words()
    {
        var e = new TextEditor("one two  three");
        e.Backspace(word: true);
        Assert.Equal("one two  ", e.Text);
        e.Backspace(word: true);
        Assert.Equal("one ", e.Text);
        e.SetCaret(0);
        e.Delete(word: true);
        Assert.Equal(string.Empty, e.Text);
    }

    [Fact]
    public void The_caret_never_stops_inside_a_character()
    {
        var e = new TextEditor("a" + Rocket + EAcute + Technologist + "b");
        var stops = new List<int> { e.Caret };
        e.SetCaret(0);
        stops.Clear();
        stops.Add(e.Caret);
        for (var i = 0; i < 4; i++) { e.Move(Motion.Right, false); stops.Add(e.Caret); }
        Assert.Equal(new[] { 0, 1, 3, 5, 10 }, stops.Take(5));
        e.Move(Motion.Right, false);
        Assert.Equal(e.Text.Length, e.Caret);
        for (var i = 0; i < 5; i++) e.Move(Motion.Left, false);
        Assert.Equal(0, e.Caret);
    }

    [Fact]
    public void Arrow_keys_collapse_a_selection_to_its_edge()
    {
        var e = new TextEditor("abcdef");
        e.SetCaret(1);
        e.SetCaret(4, extend: true);
        e.Move(Motion.Left, false);
        Assert.Equal(1, e.Caret);
        Assert.False(e.HasSelection);

        e.SetCaret(1);
        e.SetCaret(4, extend: true);
        e.Move(Motion.Right, false);
        Assert.Equal(4, e.Caret);
        Assert.False(e.HasSelection);
    }

    [Fact]
    public void Shift_and_arrows_extend_the_selection_from_a_fixed_anchor()
    {
        var e = new TextEditor("abcdef");
        e.SetCaret(2);
        e.Move(Motion.Right, true);
        e.Move(Motion.Right, true);
        Assert.Equal((2, 4), e.Selection);
        e.Move(Motion.Left, true);
        e.Move(Motion.Left, true);
        e.Move(Motion.Left, true);
        Assert.Equal((1, 2), e.Selection);
        Assert.Equal(1, e.Caret);
        Assert.Equal(2, e.Anchor);
    }

    [Fact]
    public void Word_motion_skips_spaces_and_punctuation_runs()
    {
        var e = new TextEditor("alpha, beta  gamma");
        e.SetCaret(0);
        var seen = new List<int>();
        for (var i = 0; i < 5; i++) { e.Move(Motion.WordRight, false); seen.Add(e.Caret); }
        Assert.Equal(new[] { 5, 7, 13, 18, 18 }, seen);
        seen.Clear();
        for (var i = 0; i < 5; i++) { e.Move(Motion.WordLeft, false); seen.Add(e.Caret); }
        Assert.Equal(new[] { 13, 7, 5, 0, 0 }, seen);
    }

    [Fact]
    public void Home_and_end_go_to_the_ends_of_the_line_between_new_lines()
    {
        var e = new TextEditor("one\ntwo\nthree");
        e.SetCaret(5);
        e.Move(Motion.LineStart, false);
        Assert.Equal(4, e.Caret);
        e.Move(Motion.LineEnd, false);
        Assert.Equal(7, e.Caret);
        e.Move(Motion.DocumentStart, false);
        Assert.Equal(0, e.Caret);
        e.Move(Motion.DocumentEnd, true);
        Assert.Equal(13, e.Caret);
        Assert.Equal((0, 13), e.Selection);
    }

    [Fact]
    public void Select_all_and_select_word_and_select_paragraph()
    {
        var e = new TextEditor("one two\nthree four");
        e.SelectAll();
        Assert.Equal(e.Text, e.SelectedText);
        e.SelectWordAt(9);
        Assert.Equal("three ", e.SelectedText);
        e.SelectParagraphAt(2);
        Assert.Equal("one two", e.SelectedText);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- pasting

    [Fact]
    public void Pasted_text_has_its_new_lines_made_plain_and_its_control_characters_removed()
    {
        var clip = new FakeClipboard { Text = "a\r\nb\rc\u0007d\u0000e\tf" + (char)0x2028 + "g" };
        var e = new TextEditor();
        Assert.True(e.Paste(clip));
        Assert.Equal("a\nb\ncde\tfg", e.Text);
    }

    [Fact]
    public void A_single_line_field_turns_new_lines_into_spaces()
    {
        var clip = new FakeClipboard { Text = "first\r\nsecond\tthird" };
        var e = new TextEditor(multiline: false);
        e.Paste(clip);
        Assert.Equal("first second third", e.Text);
    }

    [Fact]
    public void Half_of_a_surrogate_pair_is_not_text()
    {
        Assert.Equal("ab", TextEditor.Sanitise("a\uD83Db", true));
        Assert.Equal("ab", TextEditor.Sanitise("a\uDE80b", true));
        Assert.Equal("a" + Rocket + "b", TextEditor.Sanitise("a" + Rocket + "b", true));
    }

    [Fact]
    public void Copy_and_cut_use_the_clipboard_and_paste_brings_it_back()
    {
        var clip = new FakeClipboard();
        var e = new TextEditor("hello world");
        e.SetCaret(0);
        e.SetCaret(5, extend: true);
        Assert.True(e.Copy(clip));
        Assert.Equal("hello", clip.Text);
        Assert.Equal("hello world", e.Text);

        Assert.True(e.Cut(clip));
        Assert.Equal(" world", e.Text);
        e.SetCaret(e.Text.Length);
        Assert.True(e.Paste(clip));
        Assert.Equal(" worldhello", e.Text);
    }

    [Fact]
    public void Copy_with_nothing_selected_and_a_refusing_clipboard_change_nothing()
    {
        var clip = new FakeClipboard { Text = "keep" };
        var e = new TextEditor("abc");
        Assert.False(e.Copy(clip));
        Assert.Equal("keep", clip.Text);

        e.SelectAll();
        clip.Refuse = true;
        Assert.False(e.Cut(clip));          // the text is not removed when it could not be copied
        Assert.Equal("abc", e.Text);
        Assert.False(e.Paste(clip));
    }

    [Fact]
    public void Text_is_cut_off_at_the_maximum_length_without_splitting_a_character()
    {
        var e = new TextEditor(maxLength: 5);
        e.Insert("abcd");
        e.Insert(Rocket);                  // would need two more units; only one is left
        Assert.Equal("abcd", e.Text);
        e.Insert("efgh");
        Assert.Equal("abcde", e.Text);
        e.Insert("z");
        Assert.Equal("abcde", e.Text);
    }

    [Fact]
    public void A_read_only_editor_refuses_every_change_but_still_moves_and_selects()
    {
        var e = new TextEditor("fixed") { ReadOnly = true };
        e.Insert("x");
        e.Backspace();
        e.Delete();
        e.SetText("other");
        Assert.Equal("fixed", e.Text);
        e.SelectAll();
        Assert.Equal("fixed", e.SelectedText);
        Assert.False(e.Cut(new FakeClipboard()));
    }

    // ------------------------------------------------------------------------------------------------------------------------------- undo

    [Fact]
    public void Typing_in_one_go_is_one_undo_step_and_redo_brings_it_back()
    {
        var e = new TextEditor();
        foreach (var c in "hello") e.Insert(c.ToString());
        Assert.True(e.Undo());
        Assert.Equal(string.Empty, e.Text);
        Assert.False(e.Undo());
        Assert.True(e.Redo());
        Assert.Equal("hello", e.Text);
        Assert.False(e.Redo());
    }

    [Fact]
    public void Moving_the_caret_starts_a_new_undo_step()
    {
        var e = new TextEditor();
        e.Insert("ab");
        e.SetCaret(0);
        e.Insert("x");
        Assert.Equal("xab", e.Text);
        e.Undo();
        Assert.Equal("ab", e.Text);
        e.Undo();
        Assert.Equal(string.Empty, e.Text);
    }

    [Fact]
    public void A_new_change_after_an_undo_drops_the_redo_history()
    {
        var e = new TextEditor();
        e.Insert("one");
        e.SetCaret(3);
        e.Insert(" two");
        e.Undo();
        Assert.True(e.CanRedo);
        e.Insert("!");
        Assert.False(e.CanRedo);
    }

    [Fact]
    public void Undo_restores_the_selection_that_was_there()
    {
        var e = new TextEditor("hello world");
        e.SetCaret(0);
        e.SetCaret(5, extend: true);
        e.Insert("bye");
        Assert.Equal("bye world", e.Text);
        e.Undo();
        Assert.Equal("hello world", e.Text);
        Assert.Equal("hello", e.SelectedText);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- input methods

    [Fact]
    public void Composition_is_shown_but_is_not_part_of_the_text_until_it_is_committed()
    {
        var e = new TextEditor("ab");
        e.SetCaret(1);
        e.SetComposition("にほ", 2);
        Assert.True(e.IsComposing);
        Assert.Equal("ab", e.Text);
        Assert.Equal("にほ", e.Composition);
        Assert.Equal(2, e.CompositionCaret);

        e.SetComposition("日本", 2);
        Assert.Equal("ab", e.Text);

        e.CommitComposition("日本");
        Assert.False(e.IsComposing);
        Assert.Equal("a日本b", e.Text);
        Assert.Equal(3, e.Caret);
    }

    [Fact]
    public void Cancelling_a_composition_leaves_the_text_alone_and_an_empty_composition_cancels()
    {
        var e = new TextEditor("ab");
        e.SetComposition("x", 1);
        e.CancelComposition();
        Assert.False(e.IsComposing);
        Assert.Equal("ab", e.Text);
        e.SetComposition("y", 1);
        e.SetComposition(string.Empty, 0);
        Assert.False(e.IsComposing);
    }

    [Fact]
    public void Composing_over_a_selection_replaces_the_selection()
    {
        var e = new TextEditor("hello world");
        e.SetCaret(0);
        e.SetCaret(5, extend: true);
        e.SetComposition("ん", 1);
        Assert.Equal(" world", e.Text);
        e.CommitComposition("ん");
        Assert.Equal("ん world", e.Text);
    }

    [Fact]
    public void Backspace_does_nothing_to_the_text_while_the_input_method_is_composing()
    {
        var e = new TextEditor("abc");
        e.SetComposition("k", 1);
        e.Backspace();
        Assert.Equal("abc", e.Text);
        Assert.True(e.IsComposing);
    }

    [Fact]
    public void Moving_the_caret_ends_a_composition()
    {
        var e = new TextEditor("abc");
        e.SetComposition("k", 1);
        e.SetCaret(0);
        Assert.False(e.IsComposing);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- change events

    [Fact]
    public void Changed_is_raised_for_edits_and_not_for_moves()
    {
        var e = new TextEditor("abc");
        var changes = 0;
        var moves = 0;
        e.Changed += () => changes++;
        e.SelectionChanged += () => moves++;
        e.Insert("d");
        e.Move(Motion.Left, false);
        e.SelectAll();
        Assert.Equal(1, changes);
        Assert.True(moves >= 2);
    }
}

public class TextLayoutTests
{
    // every character is 10 wide, so a line of width 100 holds ten characters
    private static float Ten(string s) => s.Length * 10f;

    private static TextLayout Layout(string text, float width = 100f, bool wrap = true) => new(text, Ten, width, wrap);

    private static string[] Split(TextLayout layout, string text) => layout.Lines.Select(l => text.Substring(l.Start, l.End - l.Start)).ToArray();

    [Fact]
    public void Empty_text_is_one_empty_line()
    {
        var l = Layout("");
        Assert.Single(l.Lines);
        Assert.Equal(0, l.LineOf(0));
        Assert.Equal(0f, l.XOf(0));
        Assert.Equal(0, l.IndexAt(0, 55f));
    }

    [Fact]
    public void New_lines_start_new_lines_and_a_trailing_new_line_makes_an_empty_last_line()
    {
        const string text = "ab\n\ncd\n";
        var l = Layout(text);
        Assert.Equal(new[] { "ab", "", "cd", "" }, Split(l, text));
        Assert.Equal(3, l.LineOf(text.Length));
        Assert.Equal(1, l.LineOf(3));
    }

    [Fact]
    public void Long_lines_break_after_a_space()
    {
        const string text = "the quick brown fox jumps over the lazy dog";
        var l = Layout(text);
        Assert.Equal(new[] { "the quick ", "brown fox ", "jumps over ", "the lazy ", "dog" }.Select(s => s).ToArray().Length, l.Lines.Count);
        foreach (var line in l.Lines.Take(l.Lines.Count - 1))
        {
            // a line may be one space wider than the limit (the space hangs off the end) but never more
            Assert.True(line.Width <= 110f, $"line width {line.Width}");
            Assert.Equal(' ', text[line.End - 1]);
        }
        Assert.Equal(text, string.Concat(Split(l, text)));
    }

    [Fact]
    public void A_word_that_fits_exactly_is_not_pushed_down_by_the_space_after_it()
    {
        const string text = "0123456789 abc";            // the first word is exactly as wide as the line
        var l = Layout(text);
        Assert.Equal(new[] { "0123456789 ", "abc" }, Split(l, text));
    }

    [Fact]
    public void A_word_longer_than_the_line_is_broken_inside_it()
    {
        const string text = "abcdefghijklmnopqrstuvwxyz";
        var l = Layout(text);
        Assert.Equal(new[] { "abcdefghij", "klmnopqrst", "uvwxyz" }, Split(l, text));
    }

    [Fact]
    public void Characters_are_never_split_by_a_break()
    {
        var text = string.Concat(Enumerable.Repeat("\U0001F680", 7));        // 7 rockets, 14 units, each one 20 wide by this measure
        var l = new TextLayout(text, s => s.Length * 10f, 100f, true);
        foreach (var line in l.Lines)
        {
            Assert.True(TextElements.IsBoundary(text, line.Start));
            Assert.True(TextElements.IsBoundary(text, line.End));
        }
        Assert.Equal(text, string.Concat(l.Lines.Select(x => text.Substring(x.Start, x.End - x.Start))));
    }

    [Fact]
    public void Without_wrapping_a_long_line_stays_whole()
    {
        const string text = "a very long line that would otherwise wrap many times over";
        var l = Layout(text, 50f, wrap: false);
        Assert.Single(l.Lines);
        Assert.Equal(text.Length * 10f, l.Lines[0].Width);
    }

    [Fact]
    public void The_caret_at_a_wrap_is_shown_at_the_start_of_the_next_line()
    {
        const string text = "0123456789abc";
        var l = Layout(text);
        Assert.Equal(0, l.LineOf(9));
        Assert.Equal(1, l.LineOf(10));
        Assert.Equal(0f, l.XOf(10));
        Assert.Equal(30f, l.XOf(13));
        Assert.Equal(9, l.LastCaret(0));
    }

    [Fact]
    public void Clicking_picks_the_nearest_gap_between_characters()
    {
        const string text = "abcdef";
        var l = Layout(text);
        Assert.Equal(0, l.IndexAt(0, -5f));
        Assert.Equal(0, l.IndexAt(0, 4f));
        Assert.Equal(1, l.IndexAt(0, 6f));
        Assert.Equal(3, l.IndexAt(0, 31f));
        Assert.Equal(6, l.IndexAt(0, 500f));
    }

    [Fact]
    public void Clicking_past_a_wrapped_line_stays_on_that_line()
    {
        const string text = "one two three four";
        var l = Layout(text, 80f);
        var first = l.Lines[0];
        var index = l.IndexAt(0, 1000f);
        Assert.Equal(l.LastCaret(0), index);
        Assert.Equal(0, l.LineOf(index));
        Assert.True(index <= first.End);
    }

    [Fact]
    public void Up_and_down_keep_the_column_across_short_lines()
    {
        const string text = "0123456789\nab\n0123456789";
        var l = Layout(text);
        var e = new TextEditor(text);
        e.SetCaret(7);                              // column 7 of the first line
        e.Move(Motion.Down, false, l);
        Assert.Equal(13, e.Caret);                  // the short line ends at column 2 (after "ab")
        e.Move(Motion.Down, false, l);
        Assert.Equal(21, e.Caret);                  // the wanted column 7 comes back on the third line
        e.Move(Motion.Up, false, l);
        e.Move(Motion.Up, false, l);
        Assert.Equal(7, e.Caret);
    }

    [Fact]
    public void Up_on_the_first_line_goes_to_the_start_and_down_on_the_last_to_the_end()
    {
        const string text = "abc\ndef";
        var l = Layout(text);
        var e = new TextEditor(text);
        e.SetCaret(2);
        e.Move(Motion.Up, false, l);
        Assert.Equal(0, e.Caret);
        e.SetCaret(5);
        e.Move(Motion.Down, false, l);
        Assert.Equal(7, e.Caret);
    }

    [Fact]
    public void End_on_a_wrapped_line_stays_on_that_line()
    {
        const string text = "one two three four five";
        var l = Layout(text, 100f);
        var e = new TextEditor(text);
        e.SetCaret(2);
        e.Move(Motion.LineEnd, false, l);
        Assert.Equal(0, l.LineOf(e.Caret));
        Assert.Equal(l.LastCaret(0), e.Caret);
        e.Move(Motion.LineStart, false, l);
        Assert.Equal(0, e.Caret);
    }

    [Fact]
    public void Page_keys_move_by_several_lines()
    {
        var text = string.Join("\n", Enumerable.Range(0, 30).Select(i => "line" + i));
        var l = Layout(text);
        var e = new TextEditor(text);
        e.SetCaret(0);
        e.Move(Motion.PageDown, false, l, pageLines: 10);
        Assert.Equal(10, l.LineOf(e.Caret));
        e.Move(Motion.PageUp, false, l, pageLines: 4);
        Assert.Equal(6, l.LineOf(e.Caret));
    }

    [Fact]
    public void A_very_long_text_is_laid_out_quickly()
    {
        var text = string.Join(" ", Enumerable.Range(0, 60_000).Select(i => "word" + (i % 97)));
        var started = DateTime.UtcNow;
        var l = new TextLayout(text, Ten, 800f, true);
        var took = DateTime.UtcNow - started;
        Assert.True(l.Lines.Count > 1000);
        Assert.True(took < TimeSpan.FromSeconds(5), $"layout took {took.TotalSeconds:0.0} s");
        Assert.Equal(text.Length, l.Lines[^1].End);
    }
}
