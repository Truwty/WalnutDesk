using WalnutDesk.Core.Input;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Windows;
using WalnutDesk.Settings;

namespace WalnutDesk.Desktop.Desk;

/// <summary>The five pieces of furniture that have a key chord of their own.</summary>
public enum ShortcutSlot { Drawer, Bookshelf, PostBox, ControlPanel, Memo }

public enum ShortcutState
{
    /// <summary>Shortcuts are switched off.</summary>
    Off,
    /// <summary>Windows accepted the chord: it works from anywhere.</summary>
    Ready,
    /// <summary>Another program already holds the chord; the desk left it alone.</summary>
    Taken,
    /// <summary>The desk would not use the chord (it is not a chord, it would take over an ordinary key, or it repeats another of the five).</summary>
    Refused,
    /// <summary>Windows would not register it for some other reason.</summary>
    Failed,
}

/// <summary>What became of one shortcut, in words a person can read.</summary>
public sealed record ShortcutStatus(ShortcutSlot Slot, string Chord, ShortcutState State, string Detail)
{
    public bool IsReady => State == ShortcutState.Ready;

    /// <summary>The name the diagnostics page and the settings page give this line ("Shortcut Ctrl+Alt+D").</summary>
    public string Name => "Shortcut " + (string.IsNullOrWhiteSpace(Chord) ? "(none)" : Chord);

    /// <summary>What it is for, and how it stands: "Drawer: ready."</summary>
    public string Value => ShortcutBindings.Label(Slot) + ": " + Detail;
}

/// <summary>
/// The desk's key chords, registered with Windows. A chord Windows would not give (another program holds it) is reported and left alone: the desk never takes a chord
/// away from another program, and never uses one that would take over ordinary typing or a key Windows guards. Nothing is registered when shortcuts are off.
/// </summary>
public sealed class ShortcutBindings : IDisposable
{
    private const int FirstId = 0x5744;     // any number will do: the chords belong to the desk's own hidden window

    private readonly IHotkeyService _service;
    private readonly ILog _log;
    private readonly List<int> _registered = new();
    private List<ShortcutStatus> _status = new();
    private bool _disposed;

    public ShortcutBindings(IHotkeyService service, ILog? log = null)
    {
        _service = service;
        _log = log ?? NullLog.Instance;
        _service.Pressed += OnPressed;
    }

    /// <summary>How each shortcut stands now, in the order drawer, bookshelf, post box, Control Panel, memo.</summary>
    public IReadOnlyList<ShortcutStatus> Status => _status;

    /// <summary>A chord that Windows accepted was pressed.</summary>
    public event Action<ShortcutSlot>? Pressed;

    public static string Label(ShortcutSlot slot) => slot switch
    {
        ShortcutSlot.Drawer => "Drawer",
        ShortcutSlot.Bookshelf => "Bookshelf",
        ShortcutSlot.PostBox => "Post box",
        ShortcutSlot.ControlPanel => "Control Panel",
        ShortcutSlot.Memo => "Memo pad",
        _ => slot.ToString(),
    };

    public static DeskCommand CommandFor(ShortcutSlot slot) => slot switch
    {
        ShortcutSlot.Drawer => DeskCommand.ToggleDrawer,
        ShortcutSlot.Bookshelf => DeskCommand.ToggleBookshelf,
        ShortcutSlot.PostBox => DeskCommand.TogglePostBox,
        ShortcutSlot.ControlPanel => DeskCommand.ToggleControlPanel,
        ShortcutSlot.Memo => DeskCommand.ToggleMemo,
        _ => DeskCommand.None,
    };

    /// <summary>The chord of a shortcut that is ready (for showing next to a menu entry), or null.</summary>
    public string? ReadyChord(ShortcutSlot slot) => _status.FirstOrDefault(s => s.Slot == slot && s.IsReady)?.Chord;

    /// <summary>Puts the chords the settings ask for in place of whatever was registered. Returns how each stands.</summary>
    public IReadOnlyList<ShortcutStatus> Apply(HotkeySettings settings)
    {
        if (_disposed) return _status;
        Unregister();

        var wanted = new[]
        {
            (ShortcutSlot.Drawer, settings.Drawer), (ShortcutSlot.Bookshelf, settings.Bookshelf), (ShortcutSlot.PostBox, settings.PostBox),
            (ShortcutSlot.ControlPanel, settings.ControlPanel), (ShortcutSlot.Memo, settings.Memo),
        };
        var status = new List<ShortcutStatus>(wanted.Length);
        var used = new Dictionary<Hotkey, ShortcutSlot>();

        foreach (var (slot, text) in wanted)
        {
            var typed = (text ?? string.Empty).Trim();
            if (!settings.Enabled)
            {
                status.Add(new ShortcutStatus(slot, typed, ShortcutState.Off, "off, because shortcuts are switched off."));
                continue;
            }
            if (!Hotkey.TryParse(typed, out var chord))
            {
                status.Add(new ShortcutStatus(slot, typed, ShortcutState.Refused, "not used, because it is not a key chord such as Ctrl+Alt+D."));
                continue;
            }
            var shown = chord.ToString();
            if (HotkeyRules.Problem(chord) is { } problem)
            {
                status.Add(new ShortcutStatus(slot, shown, ShortcutState.Refused, "not used. " + problem));
                continue;
            }
            if (used.TryGetValue(chord, out var other))
            {
                status.Add(new ShortcutStatus(slot, shown, ShortcutState.Refused, $"not used, because the {Label(other).ToLowerInvariant()} has the same keys."));
                continue;
            }
            used[chord] = slot;

            HotkeyResult result;
            var id = FirstId + (int)slot;
            try { result = _service.Register(id, chord); }
            catch (Exception ex)
            {
                _log.Error("Shortcuts", "register.failed", ex, ("chord", shown));
                result = new HotkeyResult(HotkeyOutcome.Failed);
            }

            switch (result.Outcome)
            {
                case HotkeyOutcome.Registered:
                    _registered.Add(id);
                    status.Add(new ShortcutStatus(slot, shown, ShortcutState.Ready, "ready."));
                    break;
                case HotkeyOutcome.Taken:
                    status.Add(new ShortcutStatus(slot, shown, ShortcutState.Taken, "left alone, because another program already uses these keys."));
                    _log.Info("Shortcuts", "taken", ("chord", shown), ("slot", slot.ToString()));
                    break;
                case HotkeyOutcome.Invalid:
                    status.Add(new ShortcutStatus(slot, shown, ShortcutState.Refused, "not used, because Windows does not accept these keys as a shortcut."));
                    break;
                default:
                    status.Add(new ShortcutStatus(slot, shown, ShortcutState.Failed, $"not working: Windows would not register it (error {result.ErrorCode})."));
                    _log.Warn("Shortcuts", "failed", ("chord", shown), ("error", result.ErrorCode));
                    break;
            }
        }

        _status = status;
        return _status;
    }

    private void OnPressed(int id)
    {
        var slot = id - FirstId;
        if (slot is < 0 or > (int)ShortcutSlot.Memo) return;
        Pressed?.Invoke((ShortcutSlot)slot);
    }

    private void Unregister()
    {
        foreach (var id in _registered)
        {
            try { _service.Unregister(id); }
            catch (Exception ex) { _log.Warn("Shortcuts", "unregister.failed", ("error", ex.Message)); }
        }
        _registered.Clear();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _service.Pressed -= OnPressed;
        Unregister();
        _status = new List<ShortcutStatus>();
    }
}
