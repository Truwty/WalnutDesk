using System.Text;

namespace WalnutDesk.Core.Input;

/// <summary>A key chord such as Ctrl+Alt+D: the modifier keys held and one other key.</summary>
public readonly record struct Hotkey(KeyModifiersFlag Modifiers, int VirtualKey)
{
    public bool IsValid => VirtualKey != 0 && Modifiers != KeyModifiersFlag.None && !IsModifierOnly;

    private bool IsModifierOnly => VirtualKey is 0x10 or 0x11 or 0x12 or 0x5B or 0x5C or 0xA0 or 0xA1 or 0xA2 or 0xA3 or 0xA4 or 0xA5;

    /// <summary>Reads "Ctrl+Alt+D", "Win+Shift+F5", "Ctrl+Alt+Space" (case and spacing do not matter). Returns false for anything it does not understand.</summary>
    public static bool TryParse(string? text, out Hotkey hotkey)
    {
        hotkey = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var mods = KeyModifiersFlag.None;
        var key = 0;
        foreach (var raw in text.Split('+', StringSplitOptions.TrimEntries))
        {
            if (raw.Length == 0) return false;
            switch (raw.ToLowerInvariant())
            {
                case "ctrl" or "control": mods |= KeyModifiersFlag.Control; continue;
                case "alt": mods |= KeyModifiersFlag.Alt; continue;
                case "shift": mods |= KeyModifiersFlag.Shift; continue;
                case "win" or "windows" or "super" or "meta": mods |= KeyModifiersFlag.Windows; continue;
            }
            if (key != 0 || !TryKey(raw, out key)) return false;
        }
        if (key == 0 || mods == KeyModifiersFlag.None) return false;
        hotkey = new Hotkey(mods, key);
        return hotkey.IsValid;
    }

    public static Hotkey Parse(string text) => TryParse(text, out var h) ? h : throw new FormatException($"'{text}' is not a key chord such as Ctrl+Alt+D.");

    private static bool TryKey(string name, out int vk)
    {
        vk = 0;
        if (name.Length == 1)
        {
            var c = char.ToUpperInvariant(name[0]);
            if (c is >= 'A' and <= 'Z' or >= '0' and <= '9') { vk = c; return true; }
        }
        if (name.Length is 2 or 3 && (name[0] is 'F' or 'f') && int.TryParse(name.AsSpan(1), out var f) && f is >= 1 and <= 24) { vk = 0x6F + f; return true; }
        if (Aliases.TryGetValue(name, out vk)) return true;
        var table = Names;
        foreach (var kv in table)
            if (string.Equals(kv.Value, name, StringComparison.OrdinalIgnoreCase)) { vk = kv.Key; return true; }
        return false;
    }

    /// <summary>Other names people give to some keys; they are read, and written back in the standard form.</summary>
    private static readonly Dictionary<string, int> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Escape"] = 0x1B, ["Return"] = 0x0D, ["Del"] = 0x2E, ["Ins"] = 0x2D, ["PgUp"] = 0x21, ["PgDn"] = 0x22, ["Spacebar"] = 0x20,
    };

    private static readonly Dictionary<int, string> Names = new()
    {
        [0x20] = "Space", [0x0D] = "Enter", [0x09] = "Tab", [0x1B] = "Esc", [0x08] = "Backspace", [0x2E] = "Delete", [0x2D] = "Insert",
        [0x24] = "Home", [0x23] = "End", [0x21] = "PageUp", [0x22] = "PageDown", [0x25] = "Left", [0x26] = "Up", [0x27] = "Right", [0x28] = "Down",
        [0xBA] = ";", [0xBB] = "=", [0xBC] = ",", [0xBD] = "-", [0xBE] = ".", [0xBF] = "/", [0xC0] = "`", [0xDB] = "[", [0xDC] = "\\", [0xDD] = "]", [0xDE] = "'",
    };

    public override string ToString()
    {
        var sb = new StringBuilder();
        if (Modifiers.HasFlag(KeyModifiersFlag.Control)) sb.Append("Ctrl+");
        if (Modifiers.HasFlag(KeyModifiersFlag.Alt)) sb.Append("Alt+");
        if (Modifiers.HasFlag(KeyModifiersFlag.Shift)) sb.Append("Shift+");
        if (Modifiers.HasFlag(KeyModifiersFlag.Windows)) sb.Append("Win+");
        if (VirtualKey is >= 'A' and <= 'Z' or >= '0' and <= '9') sb.Append((char)VirtualKey);
        else if (VirtualKey is >= 0x70 and <= 0x87) sb.Append('F').Append(VirtualKey - 0x6F);
        else if (Names.TryGetValue(VirtualKey, out var n)) sb.Append(n);
        else sb.Append("0x").Append(VirtualKey.ToString("X2"));
        return sb.ToString();
    }
}

/// <summary>The modifier keys in the form Windows' RegisterHotKey wants (Alt 1, Control 2, Shift 4, Win 8).</summary>
[Flags]
public enum KeyModifiersFlag
{
    None = 0,
    Alt = 1,
    Control = 2,
    Shift = 4,
    Windows = 8,
}

public enum HotkeyOutcome
{
    Registered,
    /// <summary>Another program holds the chord.</summary>
    Taken,
    Invalid,
    Failed,
}

public readonly record struct HotkeyResult(HotkeyOutcome Outcome, int ErrorCode = 0)
{
    public bool IsOk => Outcome == HotkeyOutcome.Registered;
}

/// <summary>System-wide key chords. A chord another program already holds is reported, never taken over.</summary>
public interface IHotkeyService : IDisposable
{
    HotkeyResult Register(int id, Hotkey hotkey);
    void Unregister(int id);
    event Action<int>? Pressed;
}
