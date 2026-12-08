using WalnutDesk.Components.Ui;
using WalnutDesk.Rendering.Text;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Core.Tests;

/// <summary>Measuring, fitting and wrapping text: what every label, button and note on every panel relies on to know how much room its words need.</summary>
public class TextWrapTests
{
    private static readonly Font Sans = Theme.Create(TestFonts.Get(), false).Sans;
    private const float Size = 14f;

    private const string Prose = "The post box holds the desk's own messages, such as calendar reminders. It cannot show notifications from other programs: Windows does not give a program like this one a way to read them.";
    private const string Path = @"C:\Users\Someone\AppData\Local\Programs\SomethingLongWinded\Application\something-else_entirely.exe";

    private static void Check(bool ok, Func<string> message)
    {
        if (!ok) Assert.True(false, message());
    }

    private static float Width(string s) => TextRenderer.Measure(Sans, Size, s);

    [Fact]
    public void No_line_is_wider_than_the_room_and_no_word_is_lost()
    {
        foreach (var text in new[] { Prose, Path, "one two three", "a", "Supercalifragilisticexpialidocious and more" })
        {
            for (var width = 40f; width <= 700f; width += 30f)
            {
                var lines = TextRenderer.Wrap(Sans, Size, text, width);
                Check(lines.Count >= 1, () => $"at least one line at {width}");
                foreach (var line in lines)
                    Check(Width(line) <= width + 0.01f || line.Length == 1, () => $"'{line}' is {Width(line):0.#} wide in {width} at \"{text[..Math.Min(20, text.Length)]}…\"");
                Check(string.Concat(lines).Replace(" ", "") == text.Replace(" ", ""), () => $"every letter is kept, in order, at {width}");
            }
        }
    }

    [Fact]
    public void Words_wrap_at_spaces_and_lines_have_no_spaces_at_their_ends()
    {
        var lines = TextRenderer.Wrap(Sans, Size, Prose, 300f);
        Assert.True(lines.Count >= 4, "a long sentence takes several lines in 300 px: " + lines.Count);
        foreach (var line in lines)
        {
            Check(line == line.Trim(), () => $"'{line}' has spaces at an end");
            Check(!line.StartsWith(' ') && !line.EndsWith(' '), () => $"'{line}'");
        }
        // none of the breaks fell inside a word of this text
        var words = Prose.Split(' ');
        var joined = string.Join(" ", lines);
        Assert.Equal(Prose, joined);
        Assert.True(words.All(w => lines.Any(l => l.Contains(w, StringComparison.Ordinal))), "each word is whole on some line");
    }

    [Fact]
    public void New_lines_in_the_text_are_kept_and_blank_ones_too()
    {
        var lines = TextRenderer.Wrap(Sans, Size, "one\ntwo\r\nthree\r\n\nfour\rfive", 500f);
        Assert.Equal(new[] { "one", "two", "three", "", "four", "five" }, lines.ToArray());
        Assert.Equal(new[] { string.Empty }, TextRenderer.Wrap(Sans, Size, string.Empty, 100f).ToArray());
    }

    [Fact]
    public void A_long_path_breaks_after_its_separators_not_in_the_middle_of_a_name()
    {
        foreach (var width in new[] { 120f, 160f, 220f, 300f })
        {
            var lines = TextRenderer.Wrap(Sans, Size, Path, width);
            Assert.True(lines.Count >= 2, $"the path does not fit in {width}");
            for (var i = 0; i < lines.Count - 1; i++)
                Check("\\/.-_".Contains(lines[i][^1]) || Width(lines[i] + Path[string.Concat(lines.Take(i + 1)).Length]) > width, () => $"line {i} '{lines[i]}' at {width} ends in the middle of a name although the next character would not have fitted either way");
            Check(string.Concat(lines) == Path, () => "nothing is lost from the path at " + width);
        }
        // wide enough for the pieces: every break is after a separator
        var wide = TextRenderer.Wrap(Sans, Size, Path, 260f);
        for (var i = 0; i < wide.Count - 1; i++)
            Check("\\/.-_".Contains(wide[i][^1]), () => $"'{wide[i]}' ends after a separator");
    }

    [Fact]
    public void A_word_too_wide_for_any_line_is_cut_between_characters()
    {
        var word = "Supercalifragilisticexpialidocious";
        var lines = TextRenderer.Wrap(Sans, Size, word, 80f);
        Assert.True(lines.Count >= 3);
        foreach (var l in lines) Check(Width(l) <= 80.01f, () => $"'{l}' is {Width(l)} wide");
        Assert.Equal(word, string.Concat(lines));
    }

    [Fact]
    public void A_room_of_no_width_still_finishes_with_a_character_on_each_line()
    {
        foreach (var width in new[] { 0f, 0.5f, 1f, -5f })
        {
            var lines = TextRenderer.Wrap(Sans, Size, "abc def", width);
            Check(lines.Count >= 6, () => $"width {width} gives one line a character: {lines.Count} lines");
            Check(string.Concat(lines).Replace(" ", "") == "abcdef", () => "nothing is lost at width " + width);
        }
    }

    [Fact]
    public void Writing_from_other_scripts_wraps_without_failing_and_without_breaking_a_character_in_two()
    {
        foreach (var text in new[] { "Привет мир, это длинное предложение для проверки", "日本語のテキストは空白がありません", "😀😀😀😀😀😀😀😀😀😀", "naïve café — señor Ångström" })
        {
            var lines = TextRenderer.Wrap(Sans, Size, text, 90f);
            Assert.True(lines.Count >= 1);
            Check(string.Concat(lines).Replace(" ", "") == text.Replace(" ", ""), () => $"nothing is lost from {text}");
            foreach (var l in lines)
                Check(!l.Any(char.IsLowSurrogate) || l.Length == 0 || !char.IsLowSurrogate(l[0]) && (l.Length == 0 || !char.IsHighSurrogate(l[^1])), () => $"a pair of surrogates was cut in two in '{l}'");
        }
    }

    [Fact]
    public void Fit_cuts_to_the_room_with_an_ellipsis_and_leaves_what_fits_alone()
    {
        Assert.Equal("Short", TextRenderer.Fit(Sans, Size, "Short", 300f));
        var cut = TextRenderer.Fit(Sans, Size, Prose, 120f);
        Assert.True(cut.EndsWith("…", StringComparison.Ordinal), cut);
        Assert.True(Width(cut) <= 120f + 0.01f, $"'{cut}' is {Width(cut)} wide");
        Assert.True(cut.Length > 3, "it is not cut to nothing");
        Assert.Equal(string.Empty, TextRenderer.Fit(Sans, Size, Prose, 3f));              // not even the ellipsis fits
        Assert.Equal(Prose[..5] == cut[..5], true);
    }

    [Fact]
    public void Text_measures_in_proportion_to_its_size_and_empty_text_measures_nothing()
    {
        var a = TextRenderer.Measure(Sans, 14f, Prose);
        var b = TextRenderer.Measure(Sans, 28f, Prose);
        Assert.True(Math.Abs(b / a - 2f) < 0.02f, $"twice the size is twice as wide ({a} and {b})");
        Assert.Equal(0f, TextRenderer.Measure(Sans, 14f, string.Empty));
        Assert.True(TextRenderer.Measure(Sans, 14f, "WWWW") > TextRenderer.Measure(Sans, 14f, "iiii"), "the width follows the letters");
        Assert.True(TextRenderer.LineHeight(Sans, 28f) > TextRenderer.LineHeight(Sans, 14f) * 1.9f);
    }
}
