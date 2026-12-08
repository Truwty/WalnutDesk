using System.Runtime.InteropServices;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.Input;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Scheduling;
using WalnutDesk.Core.Windows;
using WalnutDesk.WindowsInterop.Native;

namespace WalnutDesk.WindowsInterop.Win32;

/// <summary>What the Windows layer needs from the program that uses it.</summary>
public sealed class Win32PlatformOptions
{
    public ILog Log { get; init; } = NullLog.Instance;

    /// <summary>Paints the picture for the notification-area icon at a given size in pixels (the renderer is not known to this layer).</summary>
    public Func<int, PixelBuffer>? TrayIcon { get; init; }
}

/// <summary>
/// Everything the desk needs from Windows, behind the one door the program's logic knows (<see cref="IDeskPlatform"/>). It must be made, run and disposed on one
/// thread: the thread that will run the message loop. It runs in the person's own session with the person's own rights: it does not replace Explorer, does not
/// touch the logon shell, and never asks for more rights.
/// </summary>
public sealed class Win32Platform : IDeskPlatform
{
    private readonly ILog _log;
    private readonly MessageHost _host;
    private readonly Win32Scheduler _scheduler;
    private readonly Win32WindowSystem _windows;
    private readonly Win32OverlayFactory _overlays;
    private readonly Win32Hotkeys _hotkeys;
    private readonly Win32Tray _tray;
    private readonly Win32Clipboard _clipboard;
    private readonly Win32SystemControls _controls;
    private readonly Win32AppSource _apps;
    private readonly Win32Startup _startup;
    private readonly Win32Dialogs _dialogs;
    private readonly Win32Sound _sound;
    private IDisposable? _displayDebounce;
    private IDisposable? _settingsDebounce;
    private bool _sessionRegistered;
    private bool _disposed;

    private Win32Platform(Win32PlatformOptions options)
    {
        _log = options.Log;
        _host = new MessageHost(_log);
        _scheduler = new Win32Scheduler(_host, _log);
        _windows = new Win32WindowSystem(_scheduler, _log);
        _overlays = new Win32OverlayFactory(_log);
        _hotkeys = new Win32Hotkeys(_host, _log);
        _tray = new Win32Tray(_host, _log, options.TrayIcon);
        _clipboard = new Win32Clipboard(_host, _log);
        _controls = new Win32SystemControls(_scheduler, _log);
        _apps = new Win32AppSource(_scheduler, _log);
        _startup = new Win32Startup(_log);
        _dialogs = new Win32Dialogs();
        _sound = new Win32Sound(_log);

        _tray.TaskbarCreated += () => ShellRestarted?.Invoke();
        _host.Add(Wm.DisplayChange, OnDisplayChange);
        _host.Add(Wm.SettingChange, OnSettingChange);
        _host.Add(Wm.WtsSessionChange, OnSessionChange);
        _host.Add(Wm.QueryEndSession, OnQueryEndSession);
        _host.Add(Wm.EndSession, OnEndSession);
        _host.Add(Wm.PowerBroadcast, OnPower);

        _sessionRegistered = WtsApi32.WTSRegisterSessionNotification(_host.Handle, Wts.NotifyForThisSession);
        _windows.Start();
    }

    /// <summary>Makes the platform. Windows 10 version 1809 or newer is needed (Windows 11 is the target).</summary>
    public static Win32Platform Create(Win32PlatformOptions? options = null)
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763)) throw new PlatformNotSupportedException("Windows 10 version 1809 or newer is needed.");
        // the manifest already says "per-monitor aware"; this makes it so for a copy started without one. Windows refuses when it is already set, which is fine.
        User32.SetProcessDpiAwarenessContext(DpiContext.PerMonitorV2);
        // the shell's own objects (shortcuts, icons) are made for this kind of apartment; "already initialised" is not an error
        Ole32.CoInitializeEx(0, Ole32.CoinitApartmentThreaded);
        return new Win32Platform(options ?? new Win32PlatformOptions());
    }

    public IScheduler Scheduler => _scheduler;
    public IWindowSystem Windows => _windows;
    public IOverlayFactory Overlays => _overlays;
    public IHotkeyService Hotkeys => _hotkeys;
    public ITrayIcon Tray => _tray;
    public IClipboard Clipboard => _clipboard;
    public ISystemControls System => _controls;
    public IAppSource Apps => _apps;
    public IStartupRegistration Startup => _startup;
    public IDialogs Dialogs => _dialogs;
    public ISoundPlayer Sound => _sound;

    public uint ProcessId => Kernel32.GetCurrentProcessId();
    public nint DesktopWindow => User32.FindWindowW("Progman", null);

    public bool PrefersReducedMotion
    {
        get
        {
            var animations = 1;
            // the setting is "client area animations": off means the person asked for less movement
            return User32.SystemParametersInfoW(Spi.GetClientAreaAnimation, 0, ref animations, 0) && animations == 0;
        }
    }

    public bool IsRemoteSession => User32.GetSystemMetrics(0x1000) != 0;      // SM_REMOTESESSION

    public bool DoNotInterrupt
    {
        get
        {
            // Windows' own question before it shows a pop-up; when it cannot be answered, the person is not taken to be busy
            if (Shell32.SHQueryUserNotificationState(out var state) != 0) return false;
            return state is Shell32.NotificationBusy or Shell32.NotificationD3dFullScreen or Shell32.NotificationPresentationMode or Shell32.NotificationQuietTime;
        }
    }

    public bool HighContrast
    {
        get
        {
            var hc = new HIGHCONTRASTW { CbSize = (uint)Marshal.SizeOf<HIGHCONTRASTW>() };
            return User32.SystemParametersInfoW(Spi.GetHighContrast, hc.CbSize, ref hc, 0) && (hc.DwFlags & Spi.HighContrastOn) != 0;
        }
    }

    public event Action? DisplayChanged;
    public event Action? ShellRestarted;
    public event Action? SystemSettingsChanged;
    public event Action<SessionChange>? SessionChanged;

    // ------------------------------------------------------------------------------------------------------------------------------- messages

    /// <summary>A monitor change comes as several messages in a row; the program is told once, a moment after the last.</summary>
    private void QueueDisplayChanged()
    {
        _displayDebounce?.Dispose();
        _displayDebounce = _scheduler.After(TimeSpan.FromMilliseconds(250), () => DisplayChanged?.Invoke());
    }

    private bool OnDisplayChange(uint message, nuint wParam, nint lParam, out nint result)
    {
        result = 0;
        QueueDisplayChanged();
        return false;      // Windows' own handling goes on
    }

    private bool OnSettingChange(uint message, nuint wParam, nint lParam, out nint result)
    {
        result = 0;
        switch ((uint)wParam)
        {
            case 0x002F:   // SPI_SETWORKAREA: the taskbar moved or changed size
                QueueDisplayChanged();
                break;
            case 0x0043:   // SPI_SETHIGHCONTRAST
            case 0x1043:   // SPI_SETCLIENTAREAANIMATION
                QueueSystemSettingsChanged();
                break;
        }
        return false;
    }

    private void QueueSystemSettingsChanged()
    {
        _settingsDebounce?.Dispose();
        _settingsDebounce = _scheduler.After(TimeSpan.FromMilliseconds(250), () => SystemSettingsChanged?.Invoke());
    }

    private bool OnSessionChange(uint message, nuint wParam, nint lParam, out nint result)
    {
        result = 0;
        switch ((uint)wParam)
        {
            case Wts.SessionLock: SessionChanged?.Invoke(SessionChange.Locked); break;
            case Wts.SessionUnlock: SessionChanged?.Invoke(SessionChange.Unlocked); break;
            case Wts.SessionLogoff: SessionChanged?.Invoke(SessionChange.Ending); break;
        }
        return true;
    }

    private bool OnQueryEndSession(uint message, nuint wParam, nint lParam, out nint result)
    {
        // Windows asks every program whether the session may end. This program never stands in the way, and it uses the question to save what it holds.
        _log.Info("platform", "query-end-session");
        SessionChanged?.Invoke(SessionChange.Ending);
        result = 1;
        return true;
    }

    private bool OnEndSession(uint message, nuint wParam, nint lParam, out nint result)
    {
        result = 0;
        if (wParam != 0)
        {
            _log.Info("platform", "end-session");
            SessionChanged?.Invoke(SessionChange.Ending);
        }
        return true;
    }

    private bool OnPower(uint message, nuint wParam, nint lParam, out nint result)
    {
        result = 1;
        switch ((uint)wParam)
        {
            case Pbt.ApmSuspend: SessionChanged?.Invoke(SessionChange.Suspending); break;
            case Pbt.ApmResumeAutomatic:
            case Pbt.ApmResumeSuspend:
                SessionChanged?.Invoke(SessionChange.Resumed);
                QueueDisplayChanged();     // monitors often come back different after sleep
                break;
            case Wm.PowerStatusChanged: _controls.NotifyPowerChanged(); break;
        }
        return true;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- loop

    /// <summary>
    /// The message loop. It waits (using no processor) until a message arrives or the next timer is due, handles what came, and waits again. When nothing is
    /// animating there is nothing scheduled and the program is asleep.
    /// </summary>
    public int Run()
    {
        var timer = _scheduler.TimerHandle;
        var handles = timer != 0 ? new[] { timer } : null;
        _log.Info("platform", "loop-started");
        while (true)
        {
            _scheduler.RunDue();
            var handled = 0;
            while (User32.PeekMessageW(out var message, 0, 0, 0, Pm.Remove))
            {
                if (message.Message == Wm.Quit)
                {
                    _log.Info("platform", "loop-ended", ("code", (int)message.WParam));
                    return (int)message.WParam;
                }
                User32.TranslateMessage(ref message);
                User32.DispatchMessageW(ref message);
                if (++handled % 64 == 0) _scheduler.RunDue();      // a flood of messages must not hold the timers back
            }

            _scheduler.ArmWaitable();
            uint timeout = Qs.Infinite;
            if (handles is null)
            {
                var next = _scheduler.NextDelayMs();
                if (next >= 0) timeout = (uint)Math.Clamp(Math.Ceiling(next), 1, int.MaxValue);
            }
            var result = User32.MsgWaitForMultipleObjectsEx(handles is null ? 0u : 1u, handles, timeout, Qs.AllInput, Qs.MwmoInputAvailable);
            if (result == Qs.WaitFailed)
            {
                _log.Error("platform", "wait-failed", ("error", Marshal.GetLastWin32Error()));
                Thread.Sleep(5);    // never spin
            }
        }
    }

    public void Quit(int exitCode = 0) => _scheduler.Post(() => User32.PostQuitMessage(exitCode));

    // ------------------------------------------------------------------------------------------------------------------------------- end

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _displayDebounce?.Dispose();
        _settingsDebounce?.Dispose();
        _tray.Dispose();
        _hotkeys.Dispose();
        _windows.Dispose();
        _controls.Dispose();
        _sound.Stop();
        if (_sessionRegistered) WtsApi32.WTSUnRegisterSessionNotification(_host.Handle);
        _scheduler.Dispose();
        _host.Dispose();
    }
}
