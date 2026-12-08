using System.Globalization;
using System.Text;
using WalnutDesk.Core.Windows;

namespace WalnutDesk.Components.Editing;

public enum Motion { Left, Right, WordLeft, WordRight, LineStart, LineEnd, DocumentStart, DocumentEnd, Up, Down, PageUp, PageDown }

/// <summary>
/// The text of a note and the person's place in it: a caret, a selection, an undo history, and the text an input method is still composing. It is plain logic with
/// no drawing, so how it behaves can be tested (typing, deleting, selecting, moving, pasting, composing Japanese or Chinese, emoji and accents).
/// </summary>
public sealed class TextEditor
{
    private readonly List<(string Text, int Caret, int Anchor)> _undo = new();
    private readonly List<(string Text, int Caret, int Anchor)> _redo = new();
    private string _text = string.Empty;
    private string _lastEdit = string.Empty;
    private float _preferredX = -1f;

    public TextEditor(string text = "", bool multiline = true, int maxLength = 200_000)
    {
        Multiline = multiline;
        MaxLength = Math.Max(1, maxLength);
        _text = Sanitise(text, multiline, MaxLength);
        Caret = Anchor = _text.Length;
    }

    public bool Multiline { get; }
    public int MaxLength { get; }
    public string Text => _text;
    public int Caret { get; private set; }
    public int Anchor { get; private set; }
    public bool HasSelection => Caret != Anchor;
    public (int Start, int End) Selection => (Math.Min(Caret, Anchor), Math.Max(Caret, Anchor));
    public string SelectedText => HasSelection ? _text.Substring(Selection.Start, Selection.End - Selection.Start) : string.Empty;
    public bool ReadOnly { get; set; }

    /// <summary>What an input method is composing right now (shown at the caret, underlined, and not yet part of the text), and where its own caret is in it.</summary>
    public string Composition { get; private set; } = string.Empty;
    public int CompositionCaret { get; private set; }
    public bool IsComposing => Composition.Length > 0;

    public event Action? Changed;
    public event Action? SelectionChanged;

    // ------------------------------------------------------------------------------------------------------------------------------- text in

    /// <summary>Removes what cannot be part of a note: the characters that control a terminal, and (for one line) new-lines. Windows new-lines become a plain one.</summary>
    public static string Sanitise(string? text, bool multiline, int maxLength = int.MaxValue)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        var sb = new StringBuilder(Math.Min(text.Length, 4096));
        for (var i = 0; i < text.Length && sb.Length < maxLength; i++)
        {
            var c = text[i];
            if (c == '\r')
            {
                if (i + 1 < text.Length && text[i + 1] == '\n') continue;   // the \n that follows is kept
                c = '\n';
            }
            if (c == '\n') { sb.Append(multiline ? '\n' : ' '); continue; }
            if (c == '\t') { sb.Append(multiline ? '\t' : ' '); continue; }
            if (char.IsControl(c) || c == (char)0x2028 || c == (char)0x2029) continue;
            // a lone half of a surrogate pair is not text
            if (char.IsHighSurrogate(c) && !(i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))) continue;
            if (char.IsLowSurrogate(c) && !(i > 0 && char.IsHighSurrogate(text[i - 1]))) continue;
            sb.Append(c);
        }
        if (sb.Length > maxLength) sb.Length = maxLength;
        if (sb.Length > 0 && char.IsHighSurrogate(sb[^1])) sb.Length--;
        return sb.ToString();
    }

    public void SetText(string text)
    {
        if (ReadOnly) return;
        Snapshot("set");
        _text = Sanitise(text, Multiline, MaxLength);
        Caret = Anchor = _text.Length;
        Composition = string.Empty;
        Changed?.Invoke();
    }

    /// <summary>Types text at the caret, in place of the selection.</summary>
    public void Insert(string text, string kind = "type")
    {
        if (ReadOnly) return;
        var clean = Sanitise(text, Multiline);
        if (clean.Length == 0 && !HasSelection) return;
        CancelComposition();
        var (start, end) = Selection;
        var room = MaxLength - (_text.Length - (end - start));
        if (room <= 0 && clean.Length > 0) return;
        if (clean.Length > room)
        {
            clean = clean[..room];
            if (clean.Length > 0 && char.IsHighSurrogate(clean[^1])) clean = clean[..^1];
        }
        Snapshot(kind);
        _text = string.Concat(_text.AsSpan(0, start), clean, _text.AsSpan(end));
        Caret = Anchor = start + clean.Length;
        _preferredX = -1f;
        Changed?.Invoke();
    }

    public void Backspace(bool word = false)
    {
        if (ReadOnly || IsComposing) return;
        if (!HasSelection)
        {
            if (Caret == 0) return;
            Anchor = word ? WordStartBefore(Caret) : PreviousBoundary(Caret);
        }
        DeleteSelection("delete");
    }

    public void Delete(bool word = false)
    {
        if (ReadOnly || IsComposing) return;
        if (!HasSelection)
        {
            if (Caret >= _text.Length) return;
            Anchor = word ? WordEndAfter(Caret) : NextBoundaryAfter(Caret);
        }
        DeleteSelection("delete");
    }

    private void DeleteSelection(string kind)
    {
        var (start, end) = Selection;
        if (start == end) return;
        Snapshot(kind);
        _text = _text.Remove(start, end - start);
        Caret = Anchor = start;
        _preferredX = -1f;
        Changed?.Invoke();
    }

    // ------------------------------------------------------------------------------------------------------------------------------- input methods

    /// <summary>The input method is composing: the text shows at the caret, underlined, but is not yet part of the note.</summary>
    public void SetComposition(string text, int caret)
    {
        if (ReadOnly) return;
        var clean = Sanitise(text, multiline: false);
        if (clean.Length == 0) { CancelComposition(); return; }
        if (HasSelection && !IsComposing) DeleteSelection("compose");   // composing over a selection replaces it
        Composition = clean;
        CompositionCaret = Math.Clamp(caret, 0, clean.Length);
        SelectionChanged?.Invoke();
    }

    /// <summary>The input method finished: its result is typed in at the caret.</summary>
    public void CommitComposition(string result)
    {
        Composition = string.Empty;
        CompositionCaret = 0;
        Insert(result, "compose");
    }

    public void CancelComposition()
    {
        if (Composition.Length == 0) return;
        Composition = string.Empty;
        CompositionCaret = 0;
        SelectionChanged?.Invoke();
    }

    // ------------------------------------------------------------------------------------------------------------------------------- moving

    public void SetCaret(int index, bool extend = false)
    {
        index = Math.Clamp(index, 0, _text.Length);
        CancelComposition();
        Caret = index;
        if (!extend) Anchor = index;
        _preferredX = -1f;
        _lastEdit = string.Empty;
        SelectionChanged?.Invoke();
    }

    public void SelectAll()
    {
        CancelComposition();
        _lastEdit = string.Empty;
        Anchor = 0;
        Caret = _text.Length;
        SelectionChanged?.Invoke();
    }

    public void SelectWordAt(int index)
    {
        index = Math.Clamp(index, 0, _text.Length);
        Anchor = WordStartBefore(Math.Min(index + 1, _text.Length));
        Caret = WordEndAfter(Math.Max(0, Anchor));
        if (Caret < index) Caret = index;
        SelectionChanged?.Invoke();
    }

    /// <summary>Selects the whole line (up to the next new-line) that <paramref name="index"/> is on.</summary>
    public void SelectParagraphAt(int index)
    {
        index = Math.Clamp(index, 0, _text.Length);
        CancelComposition();
        Anchor = LineStartOf(index);
        Caret = LineEndOf(index);
        _lastEdit = string.Empty;
        SelectionChanged?.Invoke();
    }

    /// <summary>Moves the caret. Up, Down and the page keys need the laid-out text to know where the lines are.</summary>
    public void Move(Motion motion, bool extend, TextLayout? layout = null, int pageLines = 10)
    {
        CancelComposition();
        _lastEdit = string.Empty;
        var target = Caret;
        var keepX = false;
        switch (motion)
        {
            case Motion.Left:
                target = HasSelection && !extend ? Selection.Start : PreviousBoundary(Caret);
                break;
            case Motion.Right:
                target = HasSelection && !extend ? Selection.End : NextBoundaryAfter(Caret);
                break;
            case Motion.WordLeft: target = WordStartBefore(Caret); break;
            case Motion.WordRight: target = WordEndAfter(Caret); break;
            case Motion.DocumentStart: target = 0; break;
            case Motion.DocumentEnd: target = _text.Length; break;
            case Motion.LineStart:
            case Motion.LineEnd:
                if (layout is null) target = motion == Motion.LineStart ? LineStartOf(Caret) : LineEndOf(Caret);
                else
                {
                    var at = layout.LineOf(Caret);
                    target = motion == Motion.LineStart ? layout.Lines[at].Start : layout.LastCaret(at);
                }
                break;
            case Motion.Up or Motion.Down or Motion.PageUp or Motion.PageDown:
                if (layout is null) break;
                var current = layout.LineOf(Caret);
                var step = motion is Motion.Up or Motion.PageUp ? -1 : 1;
                if (motion is Motion.PageUp or Motion.PageDown) step *= Math.Max(1, pageLines);
                var to = Math.Clamp(current + step, 0, layout.Lines.Count - 1);
                if (_preferredX < 0f) _preferredX = layout.XOf(Caret);
                if (to == current) target = step < 0 ? 0 : _text.Length;
                else target = layout.IndexAt(to, _preferredX);
                keepX = true;
                break;
        }
        Caret = Math.Clamp(target, 0, _text.Length);
        if (!extend) Anchor = Caret;
        if (!keepX) _preferredX = -1f;
        SelectionChanged?.Invoke();
    }

    // ------------------------------------------------------------------------------------------------------------------------------- clipboard

    public bool Copy(IClipboard clipboard)
    {
        if (!HasSelection) return false;
        return clipboard.SetText(SelectedText);
    }

    public bool Cut(IClipboard clipboard)
    {
        if (ReadOnly || !HasSelection) return false;
        if (!clipboard.SetText(SelectedText)) return false;
        DeleteSelection("cut");
        return true;
    }

    public bool Paste(IClipboard clipboard)
    {
        if (ReadOnly) return false;
        var text = clipboard.GetText();
        if (string.IsNullOrEmpty(text)) return false;
        Insert(text, "paste");
        return true;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- undo

    private void Snapshot(string kind)
    {
        // typing in one go is one undo step; a different kind of change starts a new one
        if (kind != _lastEdit || kind is "paste" or "cut" or "set")
        {
            _undo.Add((_text, Caret, Anchor));
            if (_undo.Count > 300) _undo.RemoveAt(0);
        }
        _lastEdit = kind;
        _redo.Clear();
    }

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    public bool Undo()
    {
        if (ReadOnly || _undo.Count == 0) return false;
        _redo.Add((_text, Caret, Anchor));
        var (text, caret, anchor) = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        _text = text;
        Caret = caret;
        Anchor = anchor;
        _lastEdit = string.Empty;
        CancelComposition();
        Changed?.Invoke();
        return true;
    }

    public bool Redo()
    {
        if (ReadOnly || _redo.Count == 0) return false;
        _undo.Add((_text, Caret, Anchor));
        var (text, caret, anchor) = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        _text = text;
        Caret = caret;
        Anchor = anchor;
        _lastEdit = string.Empty;
        Changed?.Invoke();
        return true;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- boundaries

    private int PreviousBoundary(int index) => TextElements.Previous(_text, index);

    private int NextBoundaryAfter(int index) => TextElements.Next(_text, index, _text.Length);

    private static int Class(char c) => char.IsWhiteSpace(c) ? 0 : char.IsLetterOrDigit(c) || c == '_' ? 1 : 2;

    private int WordStartBefore(int index)
    {
        var i = Math.Clamp(index, 0, _text.Length);
        while (i > 0 && Class(_text[i - 1]) == 0) i--;
        if (i == 0) return 0;
        var cls = Class(_text[i - 1]);
        while (i > 0 && Class(_text[i - 1]) == cls) i--;
        return i;
    }

    private int WordEndAfter(int index)
    {
        var i = Math.Clamp(index, 0, _text.Length);
        if (i < _text.Length && Class(_text[i]) != 0)
        {
            var cls = Class(_text[i]);
            while (i < _text.Length && Class(_text[i]) == cls) i++;
        }
        while (i < _text.Length && Class(_text[i]) == 0) i++;
        return i;
    }

    private int LineStartOf(int index)
    {
        var i = _text.LastIndexOf('\n', Math.Max(0, index - 1));
        return index == 0 || i < 0 ? 0 : i + 1;
    }

    private int LineEndOf(int index)
    {
        var i = _text.IndexOf('\n', index);
        return i < 0 ? _text.Length : i;
    }

    /// <summary>The number of text elements (what a person counts as characters).</summary>
    public int ElementCount => new StringInfo(_text).LengthInTextElements;
}
