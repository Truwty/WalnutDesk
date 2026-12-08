using WalnutDesk.Core.Input;
using WalnutDesk.Settings;

namespace WalnutDesk.Core.Tests;

/// <summary>Key chords: how they are read and written, and which ones the desk will not take for itself (so it never takes over ordinary typing or what Windows guards).</summary>
public class HotkeyTests
{
    private static void Check(bool ok, Func<string> message)
    {
        if (!ok) Assert.True(false, message());
    }

    [Fact]
    public void Chords_are_read_whatever_the_case_and_spacing_and_written_in_one_standard_form()
    {
        var cases = new (string Text, string Standard)[]
        {
            ("Ctrl+Alt+D", "Ctrl+Alt+D"), ("ctrl+alt+d", "Ctrl+Alt+D"), (" Ctrl + Alt + D ", "Ctrl+Alt+D"), ("CONTROL+ALT+D", "Ctrl+Alt+D"), ("alt+ctrl+d", "Ctrl+Alt+D"),
            ("Win+Shift+F5", "Shift+Win+F5"), ("Windows+Ctrl+F12", "Ctrl+Win+F12"), ("Super+Alt+F1", "Alt+Win+F1"), ("Meta+Alt+F24", "Alt+Win+F24"),
            ("Ctrl+Alt+Space", "Ctrl+Alt+Space"), ("Ctrl+Alt+Esc", "Ctrl+Alt+Esc"), ("Ctrl+Shift+Left", "Ctrl+Shift+Left"), ("Ctrl+Alt+PageDown", "Ctrl+Alt+PageDown"),
            ("Ctrl+Alt+;", "Ctrl+Alt+;"), ("Ctrl+Alt+/", "Ctrl+Alt+/"), ("Ctrl+Alt+0", "Ctrl+Alt+0"), ("Ctrl+Alt+Shift+Win+Z", "Ctrl+Alt+Shift+Win+Z"),
            // other names for keys
            ("Ctrl+Alt+Escape", "Ctrl+Alt+Esc"), ("Ctrl+Alt+Return", "Ctrl+Alt+Enter"), ("Ctrl+Alt+Del", "Ctrl+Alt+Delete"), ("Ctrl+Alt+Ins", "Ctrl+Alt+Insert"),
            ("Ctrl+Alt+PgUp", "Ctrl+Alt+PageUp"), ("Ctrl+Alt+PgDn", "Ctrl+Alt+PageDown"), ("Ctrl+Alt+Spacebar", "Ctrl+Alt+Space"),
        };
        foreach (var (text, standard) in cases)
        {
            Check(Hotkey.TryParse(text, out var chord), () => $"'{text}' is read");
            Check(chord.ToString() == standard, () => $"'{text}' is written as '{standard}', not '{chord}'");
            Check(Hotkey.Parse(standard) == chord, () => $"'{standard}' is the same chord");
        }
    }

    [Fact]
    public void What_is_not_a_chord_is_refused()
    {
        var bad = new[]
        {
            "", "  ", "+", "++", "Ctrl+", "+D", "Ctrl + + D", "Ctrl+Alt", "D", "F5", "Ctrl+Alt+D+E", "Ctrl+Alt+Shift", "Ctrl+Alt+F25", "Ctrl+Alt+F0", "Ctrl+Alt+Banana", "Ctrl+Alt+ß",
            "Ctrl+Alt+é", "Ctrl+Alt+0xE9", "Ctrl+Alt+Ctrl", "Ctrl+Alt++", "Alt+Alt",
        };
        foreach (var text in bad) Check(!Hotkey.TryParse(text, out _), () => $"'{text}' is refused");
        Assert.False(Hotkey.TryParse(null, out _));
        Assert.Throws<FormatException>(() => Hotkey.Parse("banana"));
    }

    [Fact]
    public void Every_key_a_chord_can_name_survives_being_written_and_read_again()
    {
        var keys = new List<int>();
        keys.AddRange(Enumerable.Range('A', 26));
        keys.AddRange(Enumerable.Range('0', 10));
        keys.AddRange(Enumerable.Range(0x70, 24));                                    // F1 to F24
        keys.AddRange(new[] { 0x20, 0x0D, 0x09, 0x1B, 0x08, 0x2E, 0x2D, 0x24, 0x23, 0x21, 0x22, 0x25, 0x26, 0x27, 0x28, 0xBA, 0xBB, 0xBC, 0xBD, 0xBE, 0xBF, 0xC0, 0xDB, 0xDC, 0xDD, 0xDE });
        foreach (var modifiers in new[] { KeyModifiersFlag.Control | KeyModifiersFlag.Alt, KeyModifiersFlag.Windows, KeyModifiersFlag.Control | KeyModifiersFlag.Alt | KeyModifiersFlag.Shift | KeyModifiersFlag.Windows })
        {
            foreach (var vk in keys)
            {
                var chord = new Hotkey(modifiers, vk);
                Check(chord.IsValid, () => $"{chord} is a chord");
                Check(Hotkey.TryParse(chord.ToString(), out var again) && again == chord, () => $"{chord} is read back as itself");
            }
        }
        // a key without a name is still written (for the log), but cannot be typed in as a setting
        var odd = new Hotkey(KeyModifiersFlag.Control | KeyModifiersFlag.Alt, 0xE9);
        Assert.Equal("Ctrl+Alt+0xE9", odd.ToString());
        Assert.False(Hotkey.TryParse(odd.ToString(), out _));
    }

    [Fact]
    public void A_chord_needs_a_modifier_and_a_key_that_is_not_itself_a_modifier()
    {
        Assert.False(new Hotkey(KeyModifiersFlag.None, 'D').IsValid);
        Assert.False(new Hotkey(KeyModifiersFlag.Control, 0).IsValid);
        foreach (var vk in new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C, 0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5 })
            Check(!new Hotkey(KeyModifiersFlag.Control | KeyModifiersFlag.Alt, vk).IsValid, () => $"virtual key {vk:X2} is a modifier, not the key of a chord");
        Assert.True(new Hotkey(KeyModifiersFlag.Control | KeyModifiersFlag.Alt, 'D').IsValid);
    }

    [Fact]
    public void The_modifiers_are_the_numbers_RegisterHotKey_wants()
    {
        Assert.Equal(1, (int)KeyModifiersFlag.Alt);
        Assert.Equal(2, (int)KeyModifiersFlag.Control);
        Assert.Equal(4, (int)KeyModifiersFlag.Shift);
        Assert.Equal(8, (int)KeyModifiersFlag.Windows);
        Assert.Equal((KeyModifiersFlag.Control | KeyModifiersFlag.Alt), Hotkey.Parse("Ctrl+Alt+D").Modifiers);
        Assert.Equal((int)'D', Hotkey.Parse("Ctrl+Alt+D").VirtualKey);
        Assert.Equal(0x74, Hotkey.Parse("Ctrl+Alt+F5").VirtualKey);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- what the desk will not take

    [Fact]
    public void The_rules_let_ordinary_shortcuts_of_two_modifiers_through()
    {
        foreach (var text in new[] { "Ctrl+Alt+D", "Ctrl+Shift+D", "Alt+Shift+F4", "Ctrl+Alt+Shift+Q", "Win+F5", "Win+Ctrl+F5", "Ctrl+Alt+Esc", "Ctrl+Alt+Shift+Delete", "Ctrl+Alt+Space" })
            Check(HotkeyRules.Problem(Hotkey.Parse(text)) is null && HotkeyRules.IsAcceptable(Hotkey.Parse(text)), () => $"{text} is acceptable: {HotkeyRules.Problem(Hotkey.Parse(text))}");
    }

    [Fact]
    public void The_rules_refuse_what_would_take_over_ordinary_typing_or_what_Windows_guards_and_say_why()
    {
        var refused = new (string Text, string Reason)[]
        {
            ("Ctrl+D", "at least two"), ("Alt+D", "at least two"), ("Shift+D", "at least two"), ("Ctrl+C", "Ctrl+C"), ("Alt+F4", "at least two"),
            ("Ctrl+Alt+Delete", "Ctrl+Alt+Delete"), ("Ctrl+Alt+Del", "Ctrl+Alt+Delete"), ("Ctrl+Shift+Esc", "Task Manager"),
            ("Win+L", "locks the computer"), ("Win+D", "Windows keeps"), ("Win+1", "Windows keeps"), ("Win+Left", "Windows keeps"), ("Win+Space", "Windows keeps"),
        };
        foreach (var (text, reason) in refused)
        {
            var problem = HotkeyRules.Problem(Hotkey.Parse(text));
            Check(problem is not null, () => $"{text} is refused");
            Check(problem!.Contains(reason, StringComparison.Ordinal), () => $"{text} is refused with a reason that mentions '{reason}', not '{problem}'");
            Check(problem.EndsWith('.'), () => $"the reason for {text} is a sentence");
            Check(!HotkeyRules.IsAcceptable(Hotkey.Parse(text)), () => $"{text} is not acceptable");
        }
    }

    [Fact]
    public void A_value_that_is_not_a_chord_gets_the_explanation_of_what_a_shortcut_is()
    {
        var problem = HotkeyRules.Problem(default);
        Assert.NotNull(problem);
        Assert.Contains("modifier", problem!);
        Assert.Contains("Ctrl+Alt+D", problem);
        Assert.False(HotkeyRules.IsAcceptable(new Hotkey(KeyModifiersFlag.None, 'D')));
    }

    [Fact]
    public void The_standard_shortcuts_are_acceptable_and_different_from_one_another()
    {
        var standard = new HotkeySettings();
        var chords = new[] { standard.Drawer, standard.Bookshelf, standard.PostBox, standard.ControlPanel, standard.Memo }.Select(Hotkey.Parse).ToList();
        foreach (var c in chords) Check(HotkeyRules.IsAcceptable(c), () => $"{c} is acceptable");
        Assert.Equal(5, chords.Distinct().Count());
        Assert.Equal("Ctrl+Alt+D,Ctrl+Alt+A,Ctrl+Alt+N,Ctrl+Alt+C,Ctrl+Alt+M", string.Join(",", chords));
    }
}
