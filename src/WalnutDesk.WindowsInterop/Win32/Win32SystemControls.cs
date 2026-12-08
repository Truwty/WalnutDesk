using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Scheduling;
using WalnutDesk.Core.Windows;
using WalnutDesk.WindowsInterop.Native;

namespace WalnutDesk.WindowsInterop.Win32;

/// <summary>
/// What the Control Panel shows and may change: the volume of the speakers (through Core Audio, with a notice when someone else changes it), the state of the
/// network, the presence of a Bluetooth adapter, the brightness of the display where the display allows it, the battery, and the power actions. Whatever Windows
/// does not tell a program is reported as unknown or unsupported and never invented.
/// </summary>
internal sealed class Win32SystemControls : ISystemControls, IDisposable
{
    private readonly IScheduler _scheduler;
    private readonly ILog _log;
    private IMMDeviceEnumerator? _enumerator;
    private IAudioEndpointVolume? _endpoint;
    private VolumeCallback? _volumeCallback;
    private DeviceCallback? _deviceCallback;
    private ulong _lastIdle, _lastTotal;
    private bool _changedPending;
    private bool _disposed;
    private byte[] _lcdLevels = Array.Empty<byte>();

    public Win32SystemControls(IScheduler scheduler, ILog log)
    {
        _scheduler = scheduler;
        _log = log;
        NetworkChange.NetworkAddressChanged += OnNetworkChanged;
        NetworkChange.NetworkAvailabilityChanged += OnNetworkChanged;
    }

    public event Action? Changed;

    /// <summary>Called by the platform when Windows says the power source or the battery level changed.</summary>
    public void NotifyPowerChanged() => RaiseChanged();

    private void OnNetworkChanged(object? sender, EventArgs e) => _scheduler.Post(RaiseChanged);

    /// <summary>Several changes close together (a network coming up reports a handful) are passed on as one.</summary>
    private void RaiseChanged()
    {
        if (_disposed || _changedPending) return;
        _changedPending = true;
        _scheduler.After(TimeSpan.FromMilliseconds(150), () =>
        {
            _changedPending = false;
            if (!_disposed) Changed?.Invoke();
        });
    }

    // ------------------------------------------------------------------------------------------------------------------------------- volume

    private sealed class Reaction(Win32SystemControls owner)
    {
        public void ExternalChange() => owner._scheduler.Post(owner.RaiseChanged);
        public void DefaultDeviceChanged() => owner._scheduler.Post(() => { owner.ReleaseEndpoint(); owner.RaiseChanged(); });
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    private sealed class VolumeCallback(Reaction reaction) : IAudioEndpointVolumeCallback
    {
        // called on a thread of Windows' audio service: nothing is touched here except handing the news to the interface thread
        public int OnNotify(nint notifyData)
        {
            try { reaction.ExternalChange(); } catch (Exception) { /* never let an exception reach Windows */ }
            return ComIds.SOk;
        }
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    private sealed class DeviceCallback(Reaction reaction) : IMMNotificationClient
    {
        public int OnDeviceStateChanged(string deviceId, uint newState) => ComIds.SOk;
        public int OnDeviceAdded(string deviceId) => ComIds.SOk;
        public int OnDeviceRemoved(string deviceId) => ComIds.SOk;
        public int OnPropertyValueChanged(string deviceId, PROPERTYKEY key) => ComIds.SOk;

        public int OnDefaultDeviceChanged(int flow, int role, string? defaultDeviceId)
        {
            try
            {
                if (flow == ComIds.EDataFlowRender && role == ComIds.ERoleMultimedia) reaction.DefaultDeviceChanged();
            }
            catch (Exception) { /* never let an exception reach Windows */ }
            return ComIds.SOk;
        }
    }

    private bool EnsureEndpoint()
    {
        if (_endpoint is not null) return true;
        if (_disposed) return false;
        try
        {
            _enumerator ??= (IMMDeviceEnumerator)new MmDeviceEnumeratorCom();
            var reaction = new Reaction(this);
            if (_deviceCallback is null)
            {
                _deviceCallback = new DeviceCallback(reaction);
                _enumerator.RegisterEndpointNotificationCallback(_deviceCallback);
            }
            if (_enumerator.GetDefaultAudioEndpoint(ComIds.EDataFlowRender, ComIds.ERoleMultimedia, out var device) != ComIds.SOk) return false;
            var iid = ComIds.IidAudioEndpointVolume;
            if (device.Activate(ref iid, ComIds.ClsctxAll, 0, out var activated) != ComIds.SOk) return false;
            _endpoint = (IAudioEndpointVolume)activated;
            _volumeCallback = new VolumeCallback(reaction);
            _endpoint.RegisterControlChangeNotify(_volumeCallback);
            Marshal.ReleaseComObject(device);
            return true;
        }
        catch (Exception ex)
        {
            _log.Warn("controls", "audio-unavailable", ("error", ex.Message));
            _endpoint = null;
            return false;
        }
    }

    private void ReleaseEndpoint()
    {
        var endpoint = _endpoint;
        _endpoint = null;
        if (endpoint is null) return;
        try
        {
            if (_volumeCallback is not null) endpoint.UnregisterControlChangeNotify(_volumeCallback);
            Marshal.ReleaseComObject(endpoint);
        }
        catch (Exception) { /* the device may already be gone */ }
        _volumeCallback = null;
    }

    public VolumeState GetVolume()
    {
        if (!EnsureEndpoint()) return new VolumeState(false, 0f, false);
        var hr = _endpoint!.GetMasterVolumeLevelScalar(out var level);
        if (hr == ComIds.SOk) hr = _endpoint.GetMute(out var muted) == ComIds.SOk ? ComIds.SOk : -1;
        if (hr != ComIds.SOk)
        {
            ReleaseEndpoint();   // the device went away (AUDCLNT_E_DEVICE_INVALIDATED): look for the new default next time
            return new VolumeState(false, 0f, false);
        }
        _endpoint.GetMute(out var isMuted);
        return new VolumeState(true, Math.Clamp(level, 0f, 1f), isMuted);
    }

    public bool SetVolume(float level)
    {
        if (!EnsureEndpoint()) return false;
        var context = Guid.Empty;
        return _endpoint!.SetMasterVolumeLevelScalar(Math.Clamp(level, 0f, 1f), ref context) == ComIds.SOk;
    }

    public bool SetMuted(bool muted)
    {
        if (!EnsureEndpoint()) return false;
        var context = Guid.Empty;
        return _endpoint!.SetMute(muted, ref context) == ComIds.SOk;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- network and bluetooth

    public NetworkState GetNetwork()
    {
        try
        {
            NetworkInterface? best = null;
            var bestRank = int.MaxValue;
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                var type = nic.NetworkInterfaceType;
                if (type is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                // a link that has no gateway leads nowhere (a virtual switch, a host-only network)
                var hasGateway = nic.GetIPProperties().GatewayAddresses.Any(g =>
                    g.Address is not null && !g.Address.Equals(System.Net.IPAddress.Any) && !g.Address.Equals(System.Net.IPAddress.IPv6Any)
                    && (g.Address.AddressFamily == AddressFamily.InterNetwork || g.Address.AddressFamily == AddressFamily.InterNetworkV6));
                if (!hasGateway) continue;
                var rank = KindOf(type) switch { LinkKind.Ethernet => 0, LinkKind.WiFi => 1, LinkKind.Mobile => 2, _ => 3 };
                if (rank < bestRank) { best = nic; bestRank = rank; }
            }
            return best is null
                ? new NetworkState(true, false, LinkKind.None, string.Empty)
                : new NetworkState(true, true, KindOf(best.NetworkInterfaceType), best.Name);   // the adapter's name; the name of the Wi-Fi network is not given to programs freely
        }
        catch (Exception ex)
        {
            _log.Warn("controls", "network-unreadable", ("error", ex.Message));
            return new NetworkState(false, false, LinkKind.None, string.Empty);
        }
    }

    private static LinkKind KindOf(NetworkInterfaceType type) => type switch
    {
        NetworkInterfaceType.Wireless80211 => LinkKind.WiFi,
        NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet or NetworkInterfaceType.FastEthernetT or NetworkInterfaceType.FastEthernetFx or NetworkInterfaceType.Ethernet3Megabit => LinkKind.Ethernet,
        NetworkInterfaceType.Wwanpp or NetworkInterfaceType.Wwanpp2 => LinkKind.Mobile,
        _ => LinkKind.Other,
    };

    public BluetoothState GetBluetooth()
    {
        try
        {
            var parameters = new BLUETOOTH_FIND_RADIO_PARAMS { DwSize = (uint)Marshal.SizeOf<BLUETOOTH_FIND_RADIO_PARAMS>() };
            var find = BthProps.BluetoothFindFirstRadio(ref parameters, out var radio);
            if (find == 0)
            {
                var error = Marshal.GetLastWin32Error();
                return new BluetoothState(error == 259 ? RadioPresence.Absent : RadioPresence.Unknown, null);   // 259: no more items, that is, no adapter
            }
            if (radio != 0) Kernel32.CloseHandle(radio);
            BthProps.BluetoothFindRadioClose(find);
            // whether the radio is switched on is not something Windows tells a program without its newer runtime; it is shown as unknown
            return new BluetoothState(RadioPresence.Present, null);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return new BluetoothState(RadioPresence.Unknown, null);
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- brightness

    private const string BrightnessUnsupported =
        "Windows does not let programs set the brightness of this display (most external monitors, and some laptop panels, only answer to their own buttons).";

    public BrightnessState GetBrightness()
    {
        try
        {
            if (TryReadPanel(out var panel)) return new BrightnessState(true, panel, string.Empty);
            if (TryReadMonitor(out var monitor)) return new BrightnessState(true, monitor, string.Empty);
        }
        catch (Exception ex)
        {
            _log.Debug("controls", "brightness-failed", ("error", ex.Message));
        }
        return new BrightnessState(false, 0f, BrightnessUnsupported);
    }

    public bool SetBrightness(float level)
    {
        level = Math.Clamp(level, 0f, 1f);
        try { return TrySetPanel(level) || TrySetMonitor(level); }
        catch (Exception ex)
        {
            _log.Debug("controls", "brightness-set-failed", ("error", ex.Message));
            return false;
        }
    }

    private static nint OpenPanel()
    {
        var h = Kernel32.CreateFileW(@"\\.\LCD", Kernel32.GenericRead | Kernel32.GenericWrite, Kernel32.FileShareRead | Kernel32.FileShareWrite, 0, Kernel32.OpenExisting, 0, 0);
        return h == Kernel32.InvalidHandleValue ? 0 : h;
    }

    /// <summary>The built-in panel of a laptop, through the video driver's brightness controls.</summary>
    private unsafe bool TryReadPanel(out float level)
    {
        level = 0;
        var h = OpenPanel();
        if (h == 0) return false;
        try
        {
            var levels = new byte[256];
            uint count;
            fixed (byte* p = levels)
                if (!Kernel32.DeviceIoControl(h, Ioctl.VideoQuerySupportedBrightness, null, 0, p, 256, out count, 0) || count == 0) return false;
            _lcdLevels = levels.AsSpan(0, (int)count).ToArray();
            DISPLAY_BRIGHTNESS current;
            if (!Kernel32.DeviceIoControl(h, Ioctl.VideoQueryDisplayBrightness, null, 0, &current, (uint)sizeof(DISPLAY_BRIGHTNESS), out _, 0)) return false;
            var onAc = Kernel32.GetSystemPowerStatus(out var power) && power.AcLineStatus == 1;
            level = Math.Clamp((onAc ? current.AcBrightness : current.DcBrightness) / 100f, 0f, 1f);
            return true;
        }
        finally { Kernel32.CloseHandle(h); }
    }

    private unsafe bool TrySetPanel(float level)
    {
        if (_lcdLevels.Length == 0 && !TryReadPanel(out _)) return false;
        var wanted = (int)Math.Round(level * 100);
        var chosen = _lcdLevels.OrderBy(l => Math.Abs(l - wanted)).First();     // only the levels the panel lists are allowed
        var h = OpenPanel();
        if (h == 0) return false;
        try
        {
            var setting = new DISPLAY_BRIGHTNESS { DisplayPolicy = 3, AcBrightness = chosen, DcBrightness = chosen };   // 3: both on mains and on battery
            return Kernel32.DeviceIoControl(h, Ioctl.VideoSetDisplayBrightness, &setting, (uint)sizeof(DISPLAY_BRIGHTNESS), null, 0, out _, 0);
        }
        finally { Kernel32.CloseHandle(h); }
    }

    /// <summary>An external monitor that answers to DDC/CI.</summary>
    private bool TryReadMonitor(out float level)
    {
        level = 0;
        var ok = false;
        var value = 0f;
        WithPrimaryMonitor(handle =>
        {
            if (Dxva2.GetMonitorBrightness(handle, out var min, out var current, out var max) && max > min)
            {
                value = (current - min) / (float)(max - min);
                ok = true;
            }
        });
        level = value;
        return ok;
    }

    private bool TrySetMonitor(float level)
    {
        var ok = false;
        WithPrimaryMonitor(handle =>
        {
            if (!Dxva2.GetMonitorBrightness(handle, out var min, out _, out var max) || max <= min) return;
            ok = Dxva2.SetMonitorBrightness(handle, (uint)Math.Round(min + level * (max - min)));
        });
        return ok;
    }

    private static void WithPrimaryMonitor(Action<nint> use)
    {
        var monitor = User32.MonitorFromPoint(new POINT(0, 0), 1);   // MONITOR_DEFAULTTOPRIMARY
        if (monitor == 0 || !Dxva2.GetNumberOfPhysicalMonitorsFromHMONITOR(monitor, out var count) || count == 0) return;
        var monitors = new PHYSICAL_MONITOR[count];
        if (!Dxva2.GetPhysicalMonitorsFromHMONITOR(monitor, count, monitors)) return;
        try { use(monitors[0].HPhysicalMonitor); }
        finally { foreach (var m in monitors) Dxva2.DestroyPhysicalMonitor(m.HPhysicalMonitor); }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- battery and load

    public BatteryState GetBattery()
    {
        if (!Kernel32.GetSystemPowerStatus(out var s)) return new BatteryState(false, true, 0f);
        var hasBattery = (s.BatteryFlag & 128) == 0 && s.BatteryFlag != 255;   // 128: no battery; 255: unknown
        var level = s.BatteryLifePercent <= 100 ? s.BatteryLifePercent / 100f : 0f;
        return new BatteryState(hasBattery, s.AcLineStatus != 0, level);
    }

    public (float CpuPercent, float MemoryPercent) GetLoad()
    {
        var cpu = 0f;
        if (Kernel32.GetSystemTimes(out var idle, out var kernel, out var user))
        {
            var idleNow = idle.Value;
            var totalNow = kernel.Value + user.Value;   // the kernel's time includes the idle time
            if (_lastTotal != 0 && totalNow > _lastTotal)
                cpu = 100f * (1f - (idleNow - _lastIdle) / (float)(totalNow - _lastTotal));
            else if (totalNow > 0)
                cpu = 100f * (1f - idleNow / (float)totalNow);   // the first reading is the average since the machine started
            _lastIdle = idleNow;
            _lastTotal = totalNow;
        }
        var memory = new MEMORYSTATUSEX { DwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        var used = Kernel32.GlobalMemoryStatusEx(ref memory) ? memory.DwMemoryLoad : 0;
        return (Math.Clamp(cpu, 0f, 100f), Math.Clamp(used, 0u, 100u));
    }

    // ------------------------------------------------------------------------------------------------------------------------------- power and settings

    public bool Execute(PowerAction action)
    {
        try
        {
            _log.Info("controls", "power-action", ("action", action));
            switch (action)
            {
                case PowerAction.Lock:
                    return User32.LockWorkStation();
                case PowerAction.SignOut:
                    return User32.ExitWindowsEx(Ewx.Logoff, Ewx.ReasonPlannedOther);     // never forced: programs get to ask about unsaved work
                case PowerAction.Restart:
                    EnableShutdownPrivilege();
                    return User32.ExitWindowsEx(Ewx.Reboot, Ewx.ReasonPlannedOther);
                case PowerAction.ShutDown:
                    EnableShutdownPrivilege();
                    return User32.ExitWindowsEx(Ewx.PowerOff, Ewx.ReasonPlannedOther) || User32.ExitWindowsEx(Ewx.Shutdown, Ewx.ReasonPlannedOther);
                default:
                    return false;
            }
        }
        catch (Exception ex)
        {
            _log.Error("controls", "power-action-failed", ex, ("action", action));
            return false;
        }
    }

    private static void EnableShutdownPrivilege()
    {
        if (!AdvApi32.OpenProcessToken(Kernel32.GetCurrentProcess(), AdvApi32.TokenAdjustPrivileges | AdvApi32.TokenQuery, out var token)) return;
        try
        {
            if (!AdvApi32.LookupPrivilegeValueW(null, "SeShutdownPrivilege", out var luid)) return;
            var privileges = new TOKEN_PRIVILEGES { PrivilegeCount = 1, Luid = luid, Attributes = AdvApi32.PrivilegeEnabled };
            AdvApi32.AdjustTokenPrivileges(token, false, ref privileges, 0, 0, 0);
        }
        finally { Kernel32.CloseHandle(token); }
    }

    public bool OpenSettings(SettingsPage page)
    {
        // a fixed list of addresses: nothing a settings file or a person types can be opened through here
        var uri = page switch
        {
            SettingsPage.Sound => "ms-settings:sound",
            SettingsPage.Network => "ms-settings:network-status",
            SettingsPage.Bluetooth => "ms-settings:bluetooth",
            SettingsPage.Display => "ms-settings:display",
            SettingsPage.Power => "ms-settings:powersleep",
            _ => null,
        };
        return uri is not null && Shell.Open(uri);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
        NetworkChange.NetworkAvailabilityChanged -= OnNetworkChanged;
        try
        {
            ReleaseEndpoint();
            if (_enumerator is not null)
            {
                if (_deviceCallback is not null) _enumerator.UnregisterEndpointNotificationCallback(_deviceCallback);
                Marshal.ReleaseComObject(_enumerator);
            }
        }
        catch (Exception) { /* shutting down */ }
        _enumerator = null;
    }
}
