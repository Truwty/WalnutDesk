using WalnutDesk.Core.Input;
using WalnutDesk.Core.Scheduling;
using WalnutDesk.Core.Windows;

namespace WalnutDesk.TestSupport;

/// <summary>
/// Key chords that exist only in memory. A test says which chords "another program" already holds; the fake answers like Windows does (taken, or registered), and a test
/// can press a chord: only a chord that was registered reaches the program, as with the real thing.
/// </summary>
public sealed class FakeHotkeys : IHotkeyService
{
    private readonly Dictionary<int, Hotkey> _registered = new();

    public IReadOnlyDictionary<int, Hotkey> Registered => _registered;

    /// <summary>Chords another program holds.</summary>
    public HashSet<Hotkey> Taken { get; } = new();

    /// <summary>Chords Windows fails on for some other reason.</summary>
    public HashSet<Hotkey> Broken { get; } = new();

    public int Registrations { get; private set; }
    public int Unregistrations { get; private set; }
    public bool Disposed { get; private set; }

    public HotkeyResult Register(int id, Hotkey hotkey)
    {
        Registrations++;
        if (Taken.Contains(hotkey)) return new HotkeyResult(HotkeyOutcome.Taken, 1409);
        if (Broken.Contains(hotkey)) return new HotkeyResult(HotkeyOutcome.Failed, 5);
        if (_registered.ContainsKey(id)) return new HotkeyResult(HotkeyOutcome.Failed, 1409);
        _registered[id] = hotkey;
        return new HotkeyResult(HotkeyOutcome.Registered);
    }

    public void Unregister(int id)
    {
        Unregistrations++;
        _registered.Remove(id);
    }

    public event Action<int>? Pressed;

    /// <summary>The person presses a chord. Returns false when nothing was registered for it (so the program never hears of it).</summary>
    public bool Press(Hotkey chord)
    {
        var hit = _registered.Where(kv => kv.Value == chord).Select(kv => (int?)kv.Key).FirstOrDefault();
        if (hit is null) return false;
        Pressed?.Invoke(hit.Value);
        return true;
    }

    public bool Press(string chord) => Press(Hotkey.Parse(chord));

    public void Dispose()
    {
        Disposed = true;
        _registered.Clear();
    }
}

/// <summary>An icon in the notification area that exists in memory: a test reads what it shows and chooses from its menu.</summary>
public sealed class FakeTray : ITrayIcon
{
    public bool Visible { get; private set; }
    public string Tooltip { get; private set; } = string.Empty;
    public IReadOnlyList<TrayMenuItem> Menu { get; private set; } = Array.Empty<TrayMenuItem>();
    public int Shows { get; private set; }
    public int Hides { get; private set; }
    public bool Disposed { get; private set; }

    public void Show(string tooltip)
    {
        Visible = true;
        Tooltip = tooltip;
        Shows++;
    }

    public void Hide()
    {
        Visible = false;
        Hides++;
    }

    public void SetTooltip(string tooltip) => Tooltip = tooltip;
    public void SetMenu(IReadOnlyList<TrayMenuItem> items) => Menu = items;

    public event Action<TrayCommand>? CommandChosen;
    public event Action? Clicked;

    /// <summary>The person chooses an entry of the icon's menu (an entry that is greyed out cannot be chosen).</summary>
    public bool Choose(TrayCommand command)
    {
        var item = Item(command);
        if (item is null || !item.Enabled) return false;
        CommandChosen?.Invoke(command);
        return true;
    }

    public void Click() => Clicked?.Invoke();

    public TrayMenuItem? Item(TrayCommand command) => Menu.FirstOrDefault(i => !i.Separator && i.Command == command);

    public void Dispose()
    {
        Disposed = true;
        Visible = false;
    }
}

/// <summary>The person's list of start-up programs, in memory. Like the real one it only accepts this program's own quoted command.</summary>
public sealed class FakeStartup : IStartupRegistration
{
    public bool Enabled { get; set; }
    public string? Command { get; private set; }
    public bool Refuse { get; set; }
    public int Writes { get; private set; }

    public bool IsEnabled() => Enabled;

    public bool SetEnabled(bool enabled, string command)
    {
        if (Refuse) return false;
        if (enabled && !command.StartsWith('"')) return false;
        Writes++;
        Enabled = enabled;
        Command = enabled ? command : null;
        return true;
    }
}

/// <summary>
/// All of Windows, as far as the desk can tell: a scheduler whose time a test moves, windows a test makes up, overlays that remember what was drawn on them, and a
/// notification-area icon, key chords, volume and so on that are all in memory. No screen, no Windows.
/// </summary>
public sealed class FakePlatform : IDeskPlatform
{
    public FakePlatform()
    {
        Scheduler = new FakeScheduler();
        Windows = new FakeWindowSystem();
        Overlays = new FakeOverlayFactory();
        Hotkeys = new FakeHotkeys();
        Tray = new FakeTray();
        Clipboard = new FakeClipboard();
        Controls = new FakeSystemControls();
        Apps = new FakeAppSource();
        Startup = new FakeStartup();
        Dialogs = new FakeDialogs();
        Sound = new FakeSound();

        // who has the keyboard: one window at a time, as in Windows. An overlay that takes it becomes the front window; a program's window that takes it puts the desk's
        // overlay out of the keyboard (and the overlay is told so).
        Overlays.ModelFocus = true;
        Overlays.KeyboardTaken += overlay => Windows.KeyboardTo(overlay.Handle);
        Windows.ForegroundChanged += Overlays.KeyboardWentTo;
    }

    public FakeScheduler Scheduler { get; }
    public FakeWindowSystem Windows { get; }
    public FakeOverlayFactory Overlays { get; }
    public FakeHotkeys Hotkeys { get; }
    public FakeTray Tray { get; }
    public FakeClipboard Clipboard { get; }
    public FakeSystemControls Controls { get; }
    public FakeAppSource Apps { get; }
    public FakeStartup Startup { get; }
    public FakeDialogs Dialogs { get; }
    public FakeSound Sound { get; }

    IScheduler IDeskPlatform.Scheduler => Scheduler;
    IWindowSystem IDeskPlatform.Windows => Windows;
    IOverlayFactory IDeskPlatform.Overlays => Overlays;
    IHotkeyService IDeskPlatform.Hotkeys => Hotkeys;
    ITrayIcon IDeskPlatform.Tray => Tray;
    IClipboard IDeskPlatform.Clipboard => Clipboard;
    ISystemControls IDeskPlatform.System => Controls;
    IAppSource IDeskPlatform.Apps => Apps;
    IStartupRegistration IDeskPlatform.Startup => Startup;
    IDialogs IDeskPlatform.Dialogs => Dialogs;
    ISoundPlayer IDeskPlatform.Sound => Sound;

    public uint ProcessId { get; set; } = 4242;
    public bool PrefersReducedMotion { get; set; }
    public bool HighContrast { get; set; }
    public bool IsRemoteSession { get; set; }
    public bool DoNotInterrupt { get; set; }
    public nint DesktopWindow { get; set; } = 0x10;

    public event Action? DisplayChanged;
    public event Action? ShellRestarted;
    public event Action? SystemSettingsChanged;
    public event Action<SessionChange>? SessionChanged;

    public void RaiseDisplayChanged() => DisplayChanged?.Invoke();
    public void RaiseShellRestarted() => ShellRestarted?.Invoke();
    public void RaiseSystemSettingsChanged() => SystemSettingsChanged?.Invoke();
    public void RaiseSession(SessionChange change) => SessionChanged?.Invoke(change);

    /// <summary>True once the program asked the message loop to end.</summary>
    public bool QuitRequested { get; private set; }

    public int ExitCode { get; private set; }
    public bool Disposed { get; private set; }

    /// <summary>What the message loop does when the program runs it: a test makes it wait for things, send commands to the desk, or fail. By default it ends at once.</summary>
    public Func<int>? OnRun { get; set; }

    public int Run() => OnRun?.Invoke() ?? ExitCode;

    public void Quit(int exitCode = 0)
    {
        QuitRequested = true;
        ExitCode = exitCode;
    }

    public void Dispose() => Disposed = true;
}
