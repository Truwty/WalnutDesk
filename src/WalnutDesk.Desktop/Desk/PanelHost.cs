using WalnutDesk.Components.Panels;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Windows;

namespace WalnutDesk.Desktop.Desk;

/// <summary>Makes the panel for a thing on the desk.</summary>
public static class PanelFactory
{
    public static IDeskPanel Create(PanelId id, PanelServices services) => id switch
    {
        PanelId.Drawer => new DrawerPanel(services),
        PanelId.Bookshelf => new BookshelfPanel(services),
        PanelId.Post => new PostBoxPanel(services),
        PanelId.Control => new ControlPanelPanel(services),
        PanelId.Calendar => new CalendarPanel(services),
        PanelId.Memo => new MemoPanel(services),
        PanelId.Clock => new ClockPanel(services),
        PanelId.Settings => new SettingsPanel(services),
        PanelId.FirstRun => new FirstRunPanel(services),
        _ => throw new ArgumentOutOfRangeException(nameof(id), id, "There is no such panel."),
    };
}

/// <summary>How a panel is to be opened, beyond which one.</summary>
public sealed record PanelOpenOptions
{
    /// <summary>The shelf opens at its ALL APPS index book (the brass plate on the desk) instead of at the binders.</summary>
    public bool ShowAllApps { get; init; }
}

/// <summary>Where on the screen a panel goes.</summary>
public static class PanelPlacement
{
    /// <summary>How far round a panel its layer reaches, for the shadow it casts on the screen.</summary>
    public static int ShadowMargin(float scale) => Math.Max(8, (int)MathF.Round(22f * scale));

    /// <summary>The scale of a monitor (1 at 96 dots to the inch). A monitor that does not say gets 1.</summary>
    public static float ScaleFor(uint dpi) => dpi == 0 ? 1f : Math.Clamp(dpi / 96f, 0.5f, 6f);

    /// <summary>
    /// The place a panel takes in the free part of a monitor (<paramref name="work"/>): in the middle, a little above the middle of the height, so that it sits where
    /// the eye goes first. The drawer comes out of the bottom edge of the desk. A panel never goes beyond the work area, and one bigger than it is made to fit.
    /// </summary>
    public static RectI Place(PanelId id, SizeI size, RectI work, float scale)
    {
        var w = Math.Clamp(size.Width, 1, Math.Max(1, work.Width));
        var h = Math.Clamp(size.Height, 1, Math.Max(1, work.Height));
        var x = work.X + (work.Width - w) / 2;
        var y = id == PanelId.Drawer
            ? work.Bottom - h - (int)MathF.Round(10f * scale)
            : work.Y + (int)((work.Height - h) * 0.46f);
        y = Math.Clamp(y, work.Y, Math.Max(work.Y, work.Bottom - h));
        return new RectI(x, y, w, h);
    }
}

public sealed class PanelHostServices
{
    public required IOverlayFactory Overlays { get; init; }
    public required PanelServices Panels { get; init; }
    public ILog Log { get; init; } = NullLog.Instance;

    /// <summary>How many pictures a second the graphics quality allows while a panel changes.</summary>
    public Func<int> MaxFramesPerSecond { get; init; } = () => 60;

    /// <summary>Makes a panel (the real ones unless a test says otherwise).</summary>
    public Func<PanelId, PanelServices, IDeskPanel> Factory { get; init; } = PanelFactory.Create;
}

/// <summary>
/// Opens the panels that belong to the things on the desk. A panel is put in a layer of its own above everything, drawn with a soft shadow, and given the pointer,
/// keyboard and input-method events of that layer; it comes up with a short rise and fade and goes away the same way. It is put away when it asks to be (Escape,
/// its Close button, a program started), when the person clicks beside it, and when the keyboard goes elsewhere. One panel is open at a time: opening another puts
/// the first away. A panel that fails is closed and the failure logged; it never takes the desk down with it.
/// </summary>
public sealed class PanelHost : IDisposable
{
    private readonly PanelHostServices _s;
    private readonly List<PanelSession> _fading = new();
    private PanelSession? _current;
    private MonitorInfo? _monitor;
    private bool _disposed;

    public PanelHost(PanelHostServices services)
    {
        _s = services;
        _s.Panels.Themes.Changed += OnThemeChanged;
    }

    /// <summary>The panel that is open (null while none is, and while the one that was is only fading away).</summary>
    public PanelId? Current => _current is { IsClosing: false } s ? s.Id : null;

    public bool IsOpen => Current is not null;

    /// <summary>The panel itself, for a test or for reading it aloud.</summary>
    public IDeskPanel? Panel => _current is { IsClosing: false } s ? s.Panel : null;

    /// <summary>Where the open panel is on the virtual screen (without its shadow); empty when none is open.</summary>
    public RectI Bounds => _current is { IsClosing: false } s ? s.Bounds : RectI.Empty;

    /// <summary>The monitor the open panel is on.</summary>
    public MonitorInfo? Monitor => IsOpen ? _monitor : null;

    /// <summary>How many layers the host has now (the open panel's and any still fading). For tests.</summary>
    public int LayerCount => (_current is null ? 0 : 1) + _fading.Count;

    public event Action<PanelId>? Opened;

    /// <summary>A panel was put away (it may still be fading out).</summary>
    public event Action<PanelId>? Closed;

    /// <summary>Something a screen reader should say.</summary>
    public event Action<string>? Announced;

    /// <summary>Opens a panel on a monitor. Another that is open is put away at once. Returns false when the panel could not be made or opened.</summary>
    public bool Open(PanelId id, MonitorInfo monitor, PanelOpenOptions? options = null)
    {
        if (_disposed) return false;
        if (_current is { } old)
        {
            _current = null;
            var oldId = old.Id;
            var wasClosing = old.IsClosing;
            old.Kill();
            if (!wasClosing) Closed?.Invoke(oldId);
        }

        IDeskPanel panel;
        try
        {
            panel = _s.Factory(id, _s.Panels);
        }
        catch (Exception ex)
        {
            _s.Log.Error("Panels", "make.failed", ex, ("panel", id.ToString()));
            return false;
        }

        IOverlay overlay;
        try
        {
            overlay = _s.Overlays.Create(OverlayRole.Object, "Panel - " + id);
        }
        catch (Exception ex)
        {
            _s.Log.Error("Panels", "layer.failed", ex, ("panel", id.ToString()));
            try { panel.Dispose(); } catch (Exception inner) { _s.Log.Error("Panels", "dispose.failed", inner, ("panel", id.ToString())); }
            return false;
        }

        var session = new PanelSession(_s, panel, overlay);
        session.Dismissed += () => OnDismissed(session);
        session.Announced += text => Announced?.Invoke(text);
        session.Finished += () => _fading.Remove(session);
        if (!session.Start(monitor, options)) return false;

        _current = session;
        _monitor = monitor;
        try { _s.Panels.Actions.Sound(id == PanelId.Drawer ? DeskSound.Drawer : DeskSound.Paper); }
        catch (Exception ex) { _s.Log.Warn("Panels", "sound.failed", ("error", ex.Message)); }
        _s.Log.Info("Panels", "opened", ("panel", id.ToString()), ("screen", monitor.Name));
        Opened?.Invoke(id);
        return true;
    }

    /// <summary>
    /// Makes a panel and paints it once into a scratch picture without showing it, so that the wood it is built from is made and kept before the person first asks for it.
    /// Nothing is shown and nothing is kept but the wood and the furniture. Returns false when the panel could not be made or painted (that is only logged).
    /// </summary>
    public bool WarmUp(PanelId id, MonitorInfo monitor)
    {
        if (_disposed) return false;
        IDeskPanel? panel = null;
        try
        {
            panel = _s.Factory(id, _s.Panels);
            var work = monitor.WorkArea;
            var scale = PanelPlacement.ScaleFor(monitor.Dpi);
            var size = panel.PreferredSize(scale, new SizeI(Math.Max(1, work.Width), Math.Max(1, work.Height)));
            size = new SizeI(Math.Clamp(size.Width, 1, Math.Max(1, work.Width)), Math.Clamp(size.Height, 1, Math.Max(1, work.Height)));
            panel.Resize(size, scale);
            // what the panel will show when it opens, so that the furniture drawn now is the furniture the opening needs (nothing is started or marked as read)
            panel.Prepare();
            panel.Paint(new PixelBuffer(size.Width, size.Height));
            return true;
        }
        catch (Exception ex)
        {
            _s.Log.Warn("Panels", "warmup.failed", ("panel", id.ToString()), ("error", ex.Message));
            return false;
        }
        finally
        {
            try { panel?.Dispose(); }
            catch (Exception ex) { _s.Log.Warn("Panels", "warmup.dispose.failed", ("panel", id.ToString()), ("error", ex.Message)); }
        }
    }

    /// <summary>Puts the panel away if it is the one open, and opens it if not. Returns true when it is open afterwards.</summary>
    public bool Toggle(PanelId id, MonitorInfo monitor, PanelOpenOptions? options = null)
    {
        if (Current == id)
        {
            Close();
            return false;
        }
        return Open(id, monitor, options);
    }

    /// <summary>Puts the open panel away (it fades out).</summary>
    public void Close()
    {
        if (_current is not { IsClosing: false } session) return;
        var id = session.Id;
        _current = null;
        _fading.Add(session);
        session.Close();
        _s.Log.Info("Panels", "closed", ("panel", id.ToString()));
        Closed?.Invoke(id);
    }

    /// <summary>The monitor changed (its size, its scale, the part of it the taskbar leaves free): the panel is fitted to it again.</summary>
    public void Refit(MonitorInfo monitor)
    {
        if (_current is not { IsClosing: false } session) return;
        _monitor = monitor;
        session.Refit(monitor);
    }

    private void OnDismissed(PanelSession session)
    {
        if (ReferenceEquals(session, _current)) Close();
    }

    private void OnThemeChanged()
    {
        // larger writing or another contrast may ask the panel for another size
        if (_monitor is { } monitor) Refit(monitor);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _s.Panels.Themes.Changed -= OnThemeChanged;
        var all = _fading.ToList();
        if (_current is { } c) all.Add(c);
        _current = null;
        _fading.Clear();
        foreach (var session in all) session.Kill();
    }
}
