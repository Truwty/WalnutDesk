namespace WalnutDesk.Components.Editing;

/// <summary>One line of laid-out text: the characters from <see cref="Start"/> up to <see cref="End"/> (not counting the new-line that ends it).</summary>
public readonly record struct LayoutLine(int Start, int End, float Width, bool EndsWithNewline);

/// <summary>
/// Text broken into lines for a given width. It knows nothing about fonts: it is given a function that says how wide a piece of text is. That keeps the editor's
/// behaviour (where the caret goes when the arrow keys are pressed, which character a click lands on) testable with plain numbers.
/// </summary>
public sealed class TextLayout
{
    private readonly string _text;
    private readonly Func<string, float> _measure;

    public TextLayout(string text, Func<string, float> measure, float maxWidth, bool wrap)
    {
        _text = text;
        _measure = measure;
        Lines = Break(text, measure, wrap && maxWidth > 0f ? maxWidth : float.PositiveInfinity);
    }

    public IReadOnlyList<LayoutLine> Lines { get; }

    /// <summary>The line the caret at <paramref name="index"/> is on. At the place where a long line was wrapped the caret is shown at the start of the next line.</summary>
    public int LineOf(int index)
    {
        index = Math.Clamp(index, 0, _text.Length);
        for (var i = 0; i < Lines.Count; i++)
        {
            var line = Lines[i];
            if (index < line.End) return i;
            if (index == line.End)
            {
                if (line.EndsWithNewline || i == Lines.Count - 1) return i;
                return i + 1;
            }
        }
        return Lines.Count - 1;
    }

    /// <summary>The last place on a line where the caret can be shown. For a line that was wrapped it is before the break, so that it stays on that line.</summary>
    public int LastCaret(int lineIndex)
    {
        lineIndex = Math.Clamp(lineIndex, 0, Lines.Count - 1);
        var line = Lines[lineIndex];
        if (line.EndsWithNewline || lineIndex == Lines.Count - 1 || line.End <= line.Start) return line.End;
        return Math.Max(line.Start, TextElements.Previous(_text, line.End));
    }

    /// <summary>How far from the left of its line the caret at <paramref name="index"/> is.</summary>
    public float XOf(int index)
    {
        index = Math.Clamp(index, 0, _text.Length);
        var line = Lines[LineOf(index)];
        var at = Math.Clamp(index, line.Start, line.End);
        return at == line.Start ? 0f : _measure(_text.Substring(line.Start, at - line.Start));
    }

    /// <summary>The place in the text nearest to a point <paramref name="x"/> along line <paramref name="lineIndex"/> (between characters, never inside one).</summary>
    public int IndexAt(int lineIndex, float x)
    {
        lineIndex = Math.Clamp(lineIndex, 0, Lines.Count - 1);
        var line = Lines[lineIndex];
        var last = LastCaret(lineIndex);
        if (x <= 0f || last <= line.Start) return line.Start;
        if (x >= Width(line.Start, last)) return last;

        var lo = line.Start;
        var hi = last;
        while (hi - lo > 1)
        {
            var half = (lo + hi) / 2;
            var mid = TextElements.Floor(_text, half);
            if (mid <= lo)
            {
                mid = TextElements.Ceiling(_text, half);
                if (mid <= lo || mid >= hi) break;
            }
            if (Width(line.Start, mid) <= x) lo = mid; else hi = mid;
        }
        var toLo = x - Width(line.Start, lo);
        var toHi = Width(line.Start, hi) - x;
        return toLo <= toHi ? lo : hi;
    }

    private float Width(int from, int to) => to <= from ? 0f : _measure(_text.Substring(from, to - from));

    // ------------------------------------------------------------------------------------------------------------------------------- breaking

    private static List<LayoutLine> Break(string text, Func<string, float> measure, float maxWidth)
    {
        var lines = new List<LayoutLine>();
        var paragraphStart = 0;
        while (true)
        {
            var newline = text.IndexOf('\n', paragraphStart);
            var paragraphEnd = newline < 0 ? text.Length : newline;
            BreakParagraph(text, paragraphStart, paragraphEnd, measure, maxWidth, newline >= 0, lines);
            if (newline < 0) break;
            paragraphStart = newline + 1;
        }
        return lines;
    }

    private static void BreakParagraph(string text, int start, int end, Func<string, float> measure, float maxWidth, bool hardEnd, List<LayoutLine> lines)
    {
        if (start == end) { lines.Add(new LayoutLine(start, end, 0f, hardEnd)); return; }
        var lineStart = start;
        while (true)
        {
            var count = Fit(text, lineStart, end, measure, maxWidth);
            var lineEnd = lineStart + count;
            if (lineEnd >= end)
            {
                lines.Add(new LayoutLine(lineStart, end, measure(text.Substring(lineStart, end - lineStart)), hardEnd));
                return;
            }

            // The line is full. It breaks after the last space that fits; a space right at the edge hangs off the end of the line rather than pushing a word down.
            int cut;
            if (text[lineEnd] == ' ') cut = lineEnd + 1;
            else
            {
                var space = text.LastIndexOf(' ', lineEnd - 1, lineEnd - lineStart);
                cut = space >= lineStart ? space + 1 : lineEnd;
            }
            lines.Add(new LayoutLine(lineStart, cut, measure(text.Substring(lineStart, cut - lineStart)), false));
            lineStart = cut;
            if (lineStart >= end)
            {
                lines.Add(new LayoutLine(end, end, 0f, hardEnd));
                return;
            }
        }
    }

    /// <summary>How many characters from <paramref name="start"/> fit in <paramref name="maxWidth"/> (always at least one whole character, so that a line is never empty).</summary>
    private static int Fit(string text, int start, int end, Func<string, float> measure, float maxWidth)
    {
        var length = end - start;
        if (float.IsPositiveInfinity(maxWidth)) return length;

        bool Fits(int count) => measure(text.Substring(start, count)) <= maxWidth;

        // double a guess until it no longer fits, then narrow in on the largest count that does: a few measurements of about one line each, however long the text is
        var lo = 0;
        var hi = length;
        var known = false;
        for (var probe = 24; probe < length; probe *= 2)
        {
            var count = TextElements.Floor(text, start + probe) - start;
            if (count <= lo) continue;
            if (Fits(count)) lo = count;
            else { hi = count; known = true; break; }
        }
        if (!known)
        {
            if (Fits(length)) return length;
            hi = length;
        }
        while (hi - lo > 1)
        {
            var half = (lo + hi) / 2;
            var mid = TextElements.Floor(text, start + half) - start;
            if (mid <= lo)
            {
                mid = TextElements.Ceiling(text, start + half) - start;
                if (mid <= lo || mid >= hi) break;
            }
            if (Fits(mid)) lo = mid; else hi = mid;
        }
        if (lo == 0) lo = TextElements.Next(text, start, end) - start;
        return lo;
    }
}
