namespace WalnutDesk.Core.Input;

/// <summary>
/// Which key chords the desk will not take for a shortcut of its own, and why. A chord that passes may still be refused by Windows when another program already
/// holds it; the desk reports that when it registers the chord and never takes a chord away from another program.
/// </summary>
public static class HotkeyRules
{
    /// <summary>
    /// What is wrong with a chord, in words a person can act on, or null when the desk can use it. The rules keep ordinary typing and the keys Windows guards intact:
    /// a shortcut needs at least two of Ctrl, Alt and Shift (so it never takes over Ctrl+C or Shift+A), or the Windows key with a function key; Ctrl+Alt+Delete,
    /// Ctrl+Shift+Esc and the Windows key's own letter, number and arrow shortcuts (Win+L locks the computer) are left to Windows.
    /// </summary>
    public static string? Problem(Hotkey chord)
    {
        if (!chord.IsValid) return "A shortcut is some modifier keys and one other key, such as Ctrl+Alt+D.";
        var m = chord.Modifiers;
        var ctrl = m.HasFlag(KeyModifiersFlag.Control);
        var alt = m.HasFlag(KeyModifiersFlag.Alt);
        var shift = m.HasFlag(KeyModifiersFlag.Shift);
        var win = m.HasFlag(KeyModifiersFlag.Windows);
        var count = (ctrl ? 1 : 0) + (alt ? 1 : 0) + (shift ? 1 : 0);
        var functionKey = chord.VirtualKey is >= 0x70 and <= 0x87;

        if (ctrl && alt && !shift && !win && chord.VirtualKey == 0x2E) return "Ctrl+Alt+Delete is kept by Windows for signing in and security.";
        if (ctrl && shift && !alt && !win && chord.VirtualKey == 0x1B) return "Ctrl+Shift+Esc opens Task Manager in Windows, so it cannot be used here.";
        if (win && count == 0 && !functionKey) return "Windows keeps its own key with a letter, number or arrow for itself (Win+L locks the computer), so such a shortcut cannot be used here.";
        if (!win && count < 2) return "Use at least two of Ctrl, Alt and Shift (or the Windows key with a function key), so the shortcut never takes over an ordinary one such as Ctrl+C.";
        return null;
    }

    /// <summary>True when <see cref="Problem"/> finds nothing wrong.</summary>
    public static bool IsAcceptable(Hotkey chord) => Problem(chord) is null;
}
