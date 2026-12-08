using WalnutDesk.Core.Apps;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Input;
using WalnutDesk.Core.Scheduling;

namespace WalnutDesk.Core.Windows;

public readonly record struct VolumeState(bool Available, float Level, bool Muted);

public enum LinkKind { None, Ethernet, WiFi, Mobile, Other }

public readonly record struct NetworkState(bool Known, bool Connected, LinkKind Kind, string Name);

public enum RadioPresence { Unknown, Absent, Present }

public readonly record struct BluetoothState(RadioPresence Presence, bool? IsOn);

public readonly record struct BrightnessState(bool Supported, float Level, string Reason);

public readonly record struct BatteryState(bool HasBattery, bool OnAc, float Level);

public enum PowerAction { Lock, SignOut, Restart, ShutDown }

/// <summary>The pages of Windows' own Settings program that the desk can open. A fixed list: no other address can be opened through it.</summary>
public enum SettingsPage { Sound, Network, Bluetooth, Display, Power }

/// <summary>The real state of the machine's controls, and the few things the Control Panel is allowed to change. Anything that cannot be done is said so and never pretended.</summary>
public interface ISystemControls
{
    VolumeState GetVolume();
    bool SetVolume(float level);
    bool SetMuted(bool muted);
    NetworkState GetNetwork();
    BluetoothState GetBluetooth();
    BrightnessState GetBrightness();
    bool SetBrightness(float level);
    BatteryState GetBattery();
    (float CpuPercent, float MemoryPercent) GetLoad();
    /// <summary>Carries out a power action. The caller must have asked the person first.</summary>
    bool Execute(PowerAction action);

    /// <summary>Opens a page of Windows' Settings (for what this program cannot change itself).</summary>
    bool OpenSettings(SettingsPage page);

    /// <summary>Raised (on the interface thread) when the volume, the network or the power state may have changed, whoever changed it.</summary>
    event Action? Changed;
}

/// <summary>Plays the desk's own short sounds. Only sounds made by this program are played; nothing is recorded.</summary>
public interface ISoundPlayer
{
    /// <summary>Plays a sound given as a complete WAV file held in memory. A new sound replaces one still playing.</summary>
    void Play(byte[] wavFile);

    /// <summary>Stops whatever is playing.</summary>
    void Stop();
}

public enum LaunchOutcome { Started, NotFound, Refused, Failed }

public readonly record struct LaunchResult(LaunchOutcome Outcome, string? Detail = null)
{
    public bool IsOk => Outcome == LaunchOutcome.Started;
}

/// <summary>Where programs come from: the Start Menu, and how to start one.</summary>
public interface IAppSource
{
    /// <summary>Reads the Start Menu (never the whole disk). Slow: call it off the interface thread.</summary>
    IReadOnlyList<AppEntry> Discover();
    LaunchResult Launch(AppEntry app);
    /// <summary>Starts a program from a path the person chose (for the drawer). It is never run with more rights than this program has.</summary>
    LaunchResult LaunchPath(string path);
    /// <summary>
    /// Shows a folder in Explorer (the desk's own log folder, say). Only a folder that exists is opened; nothing is ever run through this, and a path that is a file is refused.
    /// </summary>
    LaunchResult OpenFolder(string path) => new(LaunchOutcome.Refused, "Opening folders is not supported here.");
    /// <summary>The picture of a program's icon at about the given size (premultiplied), or null when it has none.</summary>
    Imaging.PixelBuffer? LoadIcon(AppEntry app, int size);
    /// <summary>Tells the host when the Start Menu changes (a program was installed or removed).</summary>
    IDisposable Watch(Action changed);
}

public enum TrayCommand { Show, Hide, Drawer, Bookshelf, PostBox, ControlPanel, Memo, Calendar, Settings, RestoreWindows, StartWithWindows, Quit }

public sealed record TrayMenuItem(TrayCommand Command, string Text, bool Checked = false, bool Separator = false, bool Enabled = true);

public interface ITrayIcon : IDisposable
{
    void Show(string tooltip);
    void Hide();
    void SetTooltip(string tooltip);
    void SetMenu(IReadOnlyList<TrayMenuItem> items);
    event Action<TrayCommand>? CommandChosen;
    event Action? Clicked;
}

public interface IClipboard
{
    string? GetText();
    bool SetText(string text);
}

public interface IStartupRegistration
{
    bool IsEnabled();
    bool SetEnabled(bool enabled, string command);
}

public enum DialogKind { Information, Warning, Error }

public interface IDialogs
{
    void Show(string title, string message, DialogKind kind = DialogKind.Information);
    bool Confirm(string title, string message);
}

/// <summary>Everything the desk needs from Windows, behind one door. The real one is in the Windows layer; tests supply a fake one that has no screen at all.</summary>
public interface IDeskPlatform : IDisposable
{
    IScheduler Scheduler { get; }
    IWindowSystem Windows { get; }
    IOverlayFactory Overlays { get; }
    IHotkeyService Hotkeys { get; }
    ITrayIcon Tray { get; }
    IClipboard Clipboard { get; }
    ISystemControls System { get; }
    IAppSource Apps { get; }
    IStartupRegistration Startup { get; }
    IDialogs Dialogs { get; }
    ISoundPlayer Sound { get; }

    /// <summary>The process id of this program.</summary>
    uint ProcessId { get; }

    /// <summary>The person has asked Windows for less animation.</summary>
    bool PrefersReducedMotion { get; }

    /// <summary>True when the person's colours are high contrast.</summary>
    bool HighContrast { get; }

    /// <summary>True when the desk is shown through a remote desktop connection, where drawing is slow and the desk should be plain.</summary>
    bool IsRemoteSession { get; }

    /// <summary>True while Windows itself says the person should not be interrupted: a full-screen program (a game or a video, including Direct3D full screen) or a presentation is in front, or Windows is in its first-hour quiet time. The desk's slips and bell wait then; the letters are still kept in the post box.</summary>
    bool DoNotInterrupt { get; }

    /// <summary>The handle of the desktop window (Progman), above which the desk is stacked; 0 when there is none.</summary>
    nint DesktopWindow { get; }

    /// <summary>Raised when a monitor is added, removed, moved or changes its scale, or the taskbar changes size.</summary>
    event Action? DisplayChanged;

    /// <summary>Raised when the shell (Explorer) restarts: the taskbar and the notification area are made again.</summary>
    event Action? ShellRestarted;

    /// <summary>Raised when the person changes how Windows wants things to look or move (high contrast, animation), so the desk can follow.</summary>
    event Action? SystemSettingsChanged;

    /// <summary>Raised when the session is locking, ending, or the machine is going to sleep.</summary>
    event Action<SessionChange>? SessionChanged;

    /// <summary>Runs the message loop until <see cref="Quit"/> is called. Returns the exit code.</summary>
    int Run();

    void Quit(int exitCode = 0);
}

public enum SessionChange { Locked, Unlocked, Ending, Suspending, Resumed }
