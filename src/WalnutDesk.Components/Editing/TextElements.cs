using System.Globalization;

namespace WalnutDesk.Components.Editing;

/// <summary>
/// Where one "character" as a person sees it ends and the next begins. An accented letter written as a letter and a mark, an emoji with a skin tone, a family of emoji
/// joined together, a flag made of two letters: each is one place for the caret to stop and one thing for Backspace to remove. .NET knows the Unicode rules for this.
/// </summary>
public static class TextElements
{
    /// <summary>The place after the character that starts at <paramref name="index"/>, never past <paramref name="limit"/>.</summary>
    public static int Next(string text, int index, int limit)
    {
        limit = Math.Min(limit, text.Length);
        if (index >= limit) return limit;
        var length = StringInfo.GetNextTextElementLength(text.AsSpan(index, limit - index));
        return Math.Min(limit, index + Math.Max(1, length));
    }

    /// <summary>The place where the character before <paramref name="index"/> starts (the start of the character that <paramref name="index"/> is inside, when it is inside one).</summary>
    public static int Previous(string text, int index)
    {
        index = Math.Min(index, text.Length);
        if (index <= 0) return 0;
        var from = Math.Max(0, index - 96);
        if (from > 0)
        {
            // start reading at a place that is certainly the start of a character: just after a space or a new-line
            var p = from;
            while (p < index && !char.IsWhiteSpace(text[p - 1])) p++;
            from = p < index ? p : Math.Max(0, index - 96);
            if (from > 0 && char.IsLowSurrogate(text[from])) from--;
        }
        var start = from;
        var cursor = from;
        while (cursor < index)
        {
            start = cursor;
            cursor += Math.Max(1, StringInfo.GetNextTextElementLength(text.AsSpan(cursor)));
        }
        return start;
    }

    /// <summary>The nearest place at or before <paramref name="index"/> that is between two characters.</summary>
    public static int Floor(string text, int index)
    {
        if (index <= 0) return 0;
        if (index >= text.Length) return text.Length;
        return Previous(text, index + 1);
    }

    /// <summary>The nearest place at or after <paramref name="index"/> that is between two characters.</summary>
    public static int Ceiling(string text, int index)
    {
        if (index <= 0) return 0;
        if (index >= text.Length) return text.Length;
        var floor = Previous(text, index + 1);
        return floor == index ? index : Next(text, floor, text.Length);
    }

    public static bool IsBoundary(string text, int index) => index <= 0 || index >= text.Length || Floor(text, index) == index;
}
