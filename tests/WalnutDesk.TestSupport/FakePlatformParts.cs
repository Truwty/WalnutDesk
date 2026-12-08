using WalnutDesk.Components.Panels;
using WalnutDesk.Core.Apps;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.Windows;

namespace WalnutDesk.TestSupport;

/// <summary>The machine's controls as a test sets them. Every command is recorded, and anything can be made to fail or to be unsupported.</summary>
public sealed class FakeSystemControls : ISystemControls
{
    public VolumeState Volume { get; set; } = new(true, 0.4f, false);
    public NetworkState Network { get; set; } = new(true, true, LinkKind.WiFi, string.Empty);
    public BluetoothState Bluetooth { get; set; } = new(RadioPresence.Present, null);
    public BrightnessState Brightness { get; set; } = new(true, 0.7f, string.Empty);
    public BatteryState Battery { get; set; } = new(false, true, 1f);
    public (float Cpu, float Memory) Load { get; set; } = (12f, 48f);

    public bool RefuseVolume { get; set; }
    public bool RefuseBrightness { get; set; }
    public bool RefusePower { get; set; }
    public bool RefuseSettings { get; set; }
    public List<PowerAction> Executed { get; } = new();
    public List<SettingsPage> Opened { get; } = new();
    public int VolumeReads { get; private set; }
    public int LoadReads { get; private set; }
    /// <summary>How many times the program asked Windows to change the volume or mute (reading must never write).</summary>
    public int VolumeWrites { get; private set; }

    public VolumeState GetVolume() { VolumeReads++; return Volume; }

    public bool SetVolume(float level)
    {
        VolumeWrites++;
        if (RefuseVolume) return false;
        Volume = Volume with { Level = Math.Clamp(level, 0f, 1f) };
        return true;
    }

    public bool SetMuted(bool muted)
    {
        VolumeWrites++;
        if (RefuseVolume) return false;
        Volume = Volume with { Muted = muted };
        return true;
    }

    public NetworkState GetNetwork() => Network;
    public BluetoothState GetBluetooth() => Bluetooth;
    public BrightnessState GetBrightness() => Brightness;

    public bool SetBrightness(float level)
    {
        if (RefuseBrightness || !Brightness.Supported) return false;
        Brightness = Brightness with { Level = Math.Clamp(level, 0f, 1f) };
        return true;
    }

    public BatteryState GetBattery() => Battery;
    public (float CpuPercent, float MemoryPercent) GetLoad() { LoadReads++; return Load; }

    public bool Execute(PowerAction action)
    {
        if (RefusePower) return false;
        Executed.Add(action);
        return true;
    }

    public bool OpenSettings(SettingsPage page)
    {
        if (RefuseSettings) return false;
        Opened.Add(page);
        return true;
    }

    public event Action? Changed;

    /// <summary>Someone else changed the volume (a keyboard key, another program): tell whoever is listening.</summary>
    public void RaiseChanged() => Changed?.Invoke();
}

/// <summary>A Start Menu a test fills in. Nothing is started: launches are only recorded.</summary>
public sealed class FakeAppSource : IAppSource
{
    private int _next = 1;
    private Action? _watcher;

    public List<AppEntry> Apps { get; } = new();
    public List<AppEntry> Launched { get; } = new();
    public List<string> LaunchedPaths { get; } = new();
    public List<string> OpenedFolders { get; } = new();
    public Func<AppEntry, LaunchResult>? OnLaunch { get; set; }
    public int Discoveries { get; private set; }
    public int IconLoads { get; private set; }
    public bool ThrowOnDiscover { get; set; }
    public HashSet<string> NoIcon { get; } = new();
    public bool Watching => _watcher is not null;

    public AppEntry Add(string name, string? target = null, AppKind kind = AppKind.Shortcut)
    {
        var entry = new AppEntry("app" + _next++, name, target ?? @"C:\Program Files\" + name + @"\" + name + ".exe", kind, "Programs");
        Apps.Add(entry);
        return entry;
    }

    public IReadOnlyList<AppEntry> Discover()
    {
        Discoveries++;
        if (ThrowOnDiscover) throw new IOException("The Start Menu could not be read.");
        return Apps.ToList();
    }

    public LaunchResult Launch(AppEntry app)
    {
        Launched.Add(app);
        return OnLaunch?.Invoke(app) ?? new LaunchResult(LaunchOutcome.Started);
    }

    public LaunchResult LaunchPath(string path)
    {
        LaunchedPaths.Add(path);
        return new LaunchResult(LaunchOutcome.Started);
    }

    public LaunchResult OpenFolder(string path)
    {
        OpenedFolders.Add(path);
        return new LaunchResult(LaunchOutcome.Started);
    }

    public PixelBuffer? LoadIcon(AppEntry app, int size)
    {
        IconLoads++;
        if (NoIcon.Contains(app.Name)) return null;
        var icon = new PixelBuffer(size, size);
        icon.Clear(Rgba.FromHex(0x3060C0).ToPremultiplied());
        return icon;
    }

    public IDisposable Watch(Action changed)
    {
        _watcher = changed;
        return new Watcher(this);
    }

    public void RaiseChanged() => _watcher?.Invoke();

    private sealed class Watcher : IDisposable
    {
        private readonly FakeAppSource _owner;
        public Watcher(FakeAppSource owner) => _owner = owner;
        public void Dispose() => _owner._watcher = null;
    }
}

/// <summary>Records the sounds played.</summary>
public sealed class FakeSound : ISoundPlayer
{
    public List<byte[]> Played { get; } = new();
    public int Stops { get; private set; }
    public void Play(byte[] wavFile) => Played.Add(wavFile);
    public void Stop() => Stops++;
}

/// <summary>Dialogs that answer as a test says and remember what they were asked.</summary>
public sealed class FakeDialogs : IDialogs
{
    public List<(string Title, string Message, DialogKind Kind)> Shown { get; } = new();
    public List<(string Title, string Message)> Asked { get; } = new();
    public bool ConfirmAnswer { get; set; }

    public void Show(string title, string message, DialogKind kind = DialogKind.Information) => Shown.Add((title, message, kind));

    public bool Confirm(string title, string message)
    {
        Asked.Add((title, message));
        return ConfirmAnswer;
    }
}

/// <summary>The folded windows of a test.</summary>
public sealed class FakeFolded : IFoldedWindows
{
    private readonly List<FoldedItem> _items = new();
    public IReadOnlyList<FoldedItem> Items => _items;
    public List<nint> Reopened { get; } = new();
    public bool RefuseReopen { get; set; }
    public event Action? Changed;

    public nint Fold(string title, nint? handle = null)
    {
        var h = handle ?? 0x2000 + _items.Count * 0x10;
        _items.Add(new FoldedItem(h, title, DateTimeOffset.UnixEpoch));
        Changed?.Invoke();
        return h;
    }

    public bool Reopen(nint handle)
    {
        Reopened.Add(handle);
        if (RefuseReopen) return false;
        var removed = _items.RemoveAll(i => i.Handle == handle) > 0;
        if (removed) Changed?.Invoke();
        return removed;
    }
}

/// <summary>What the desk would do when a panel asks, recorded.</summary>
public sealed class FakeDeskActions : IDeskActions
{
    private readonly FakeAppSource _apps;
    private readonly FakeFolded _folded;

    public FakeDeskActions(FakeAppSource apps, FakeFolded folded)
    {
        _apps = apps;
        _folded = folded;
    }

    public List<PanelId> Opened { get; } = new();
    public List<string> Exports { get; } = new();
    public List<DeskSound> Sounds { get; } = new();
    public int RestoredAll { get; private set; }
    public int LogFolderOpened { get; private set; }
    public bool Quit_ { get; private set; }
    public bool RefuseStartup { get; set; }
    public bool RefuseExport { get; set; }
    public bool StartWithWindowsEnabled { get; private set; }
    public List<DiagnosticLine> DiagnosticLines { get; } = new() { new DiagnosticLine("Version", "test") };

    public void Open(PanelId panel) => Opened.Add(panel);
    public LaunchResult Launch(AppEntry app) => _apps.Launch(app);
    public bool ReopenFolded(nint handle) => _folded.Reopen(handle);

    public int RestoreAllWindows()
    {
        RestoredAll++;
        var count = _folded.Items.Count;
        foreach (var item in _folded.Items.ToList()) _folded.Reopen(item.Handle);
        return count;
    }

    public string? ExportCalendar(string icsText, out string message)
    {
        if (RefuseExport) { message = "The folder is read-only."; return null; }
        Exports.Add(icsText);
        message = "Saved to Documents.";
        return @"C:\Users\test\Documents\walnut-desk-calendar.ics";
    }

    public bool SetStartWithWindows(bool enabled)
    {
        if (RefuseStartup) return false;
        StartWithWindowsEnabled = enabled;
        return true;
    }

    public IReadOnlyList<DiagnosticLine> Diagnostics() => DiagnosticLines;

    public bool OpenLogFolder()
    {
        LogFolderOpened++;
        return true;
    }

    public void Sound(DeskSound sound) => Sounds.Add(sound);
    public void Quit() => Quit_ = true;
}
