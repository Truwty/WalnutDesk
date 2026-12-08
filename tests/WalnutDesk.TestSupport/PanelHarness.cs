using System.Globalization;
using WalnutDesk.Components.Apps;
using WalnutDesk.Components.Furniture;
using WalnutDesk.Components.Panels;
using WalnutDesk.Components.Ui;
using WalnutDesk.Core.Animation;
using WalnutDesk.Core.Data;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.Windows;
using WalnutDesk.Settings;

namespace WalnutDesk.TestSupport;

/// <summary>
/// Everything a panel needs, made over fakes and a temporary folder, and a way to drive a panel the way a person does: look at what is on it by name, click it, press keys.
/// A test never reaches into a panel; it uses only what a screen reader would see.
/// </summary>
public sealed class PanelHarness : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly IDisposable _themeFollow;
    private IDeskPanel? _panel;

    public readonly FakeScheduler Clock = new();
    public readonly FakeClipboard Clipboard = new();
    public readonly Animator Animator = new();
    public readonly FakeSystemControls System = new();
    public readonly FakeAppSource Source = new();
    public readonly FakeFolded Folded = new();
    public readonly FakeDeskActions Actions;
    public readonly ThemeSource Themes = new(TestFonts.Get());
    public readonly SettingsStore Settings;
    public readonly AppCatalog Apps;
    public readonly DrawerStore Drawer;
    public readonly CalendarStore Calendar;
    public readonly MemoStore Memo;
    public readonly PostBox Post;
    public readonly PanelServices Services;
    /// <summary>Draws the 3D furniture at once, on the calling thread (null unless asked for: a test is quick and looks at the flat drawing).</summary>
    public readonly FurnitureStudio? Furniture;
    public DateTime Now = new(2026, 11, 18, 9, 30, 0);
    public readonly List<string> Announcements = new();
    public int Invalidations;
    public int CloseRequests;

    /// <param name="furniture">True gives the panels their 3D furniture, drawn on the first paint. It takes a second or two for each piece.</param>
    /// <param name="furnitureRender">With <paramref name="furniture"/>: draws the scenes instead of the 3D renderer (see <see cref="FurnitureStudio"/>).</param>
    /// <param name="furnitureBackground">With <paramref name="furniture"/>: where the drawing is done. The default does it at once, on the calling thread; a test that wants to see the
    /// panel before its picture has come hands the work to something it can hold back.</param>
    public PanelHarness(bool furniture = false, Func<WalnutDesk.Rendering.Stage.StageScene, CancellationToken, int, PixelBuffer>? furnitureRender = null,
        Action<Action>? furnitureBackground = null)
    {
        Actions = new FakeDeskActions(Source, Folded);
        Settings = SettingsStore.ForFile(_folder.File("settings.json"), Clock);
        // as in the desk itself: the theme follows the accessibility settings
        _themeFollow = Themes.Follow(Settings);
        Apps = new AppCatalog(Source, Clock, () => Settings.Current.Bookshelf, background: work => work());
        Drawer = new DrawerStore(_folder.File("drawer.json"), Clock);
        Calendar = new CalendarStore(_folder.File("calendar.json"), Clock);
        Memo = new MemoStore(_folder.File("memo.json"), Clock, clock: () => new DateTimeOffset(Now));
        Post = new PostBox(_folder.File("post.json"), Clock, clock: () => new DateTimeOffset(Now));
        Furniture = furniture ? new FurnitureStudio(Clock, background: furnitureBackground ?? (work => work()), threads: 2, render: furnitureRender) : null;
        Services = new PanelServices
        {
            Furniture = Furniture,
            Themes = Themes, Clipboard = Clipboard, Scheduler = Clock, Animator = Animator, Settings = Settings, Apps = Apps, Drawer = Drawer, Calendar = Calendar,
            Memo = Memo, Post = Post, Folded = Folded, System = System, Actions = Actions, Now = () => Now, Culture = CultureInfo.InvariantCulture,
        };
        Drawer.Load();
        Calendar.Load();
        Memo.Load();
        Post.Load();
    }

    public IDeskPanel Panel => _panel ?? throw new InvalidOperationException("No panel is open.");
    public SizeI PanelSize { get; private set; }

    /// <summary>Fills the Start Menu from the fake source and lets the catalog read it.</summary>
    public void LoadApps()
    {
        Apps.Refresh();
        Clock.Drain();
    }

    /// <summary>Opens a panel at a size (in pixels) and scale, as the desk does: sized, then told it is opening.</summary>
    public T Open<T>(T panel, int width = 900, int height = 620, float scale = 1f) where T : IDeskPanel
    {
        _panel?.Closed();
        _panel = panel;
        panel.Invalidated += () => Invalidations++;
        panel.CloseRequested += () => CloseRequests++;
        panel.Announced += s => Announcements.Add(s);
        PanelSize = new SizeI(width, height);
        panel.Resize(PanelSize, scale);
        panel.Opening();
        return panel;
    }

    public void Resize(int width, int height, float scale = 1f)
    {
        PanelSize = new SizeI(width, height);
        Panel.Resize(PanelSize, scale);
    }

    public PixelBuffer Render()
    {
        var buffer = new PixelBuffer(PanelSize.Width, PanelSize.Height);
        Panel.Paint(buffer);
        return buffer;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- reading the panel

    public IReadOnlyList<AccessibleNode> Nodes => Panel.Accessible();

    /// <summary>What a person looking at the panel can see: everything except what has been scrolled out of view.</summary>
    public IEnumerable<AccessibleNode> OnScreenNodes => Nodes.Where(n => n.OnScreen);

    public AccessibleNode? Find(string name, string? role = null) =>
        Nodes.FirstOrDefault(n => n.Name == name && (role is null || n.Role == role)) ?? Nodes.FirstOrDefault(n => n.Name.StartsWith(name, StringComparison.Ordinal) && (role is null || n.Role == role));

    public AccessibleNode Need(string name, string? role = null) =>
        Find(name, role) ?? throw new InvalidOperationException($"Nothing called \"{name}\" is on the panel. What is there: " + string.Join("; ", Nodes.Select(n => $"{n.Name} [{n.Role}]")));

    public bool Has(string name, string? role = null) => Find(name, role) is not null;

    public IEnumerable<string> Texts => Nodes.Where(n => n.Role == "text").Select(n => n.Name);

    public bool ShowsText(string fragment) => Nodes.Any(n => n.Name.Contains(fragment, StringComparison.OrdinalIgnoreCase));

    // ------------------------------------------------------------------------------------------------------------------------------- driving it

    public bool Pointer(PointerKind kind, float x, float y, PointerButton button = PointerButton.Left, int wheel = 0, KeyModifiers mods = KeyModifiers.None) =>
        Panel.Pointer(new PointerEvent(kind, button, (int)x, (int)y, wheel, mods));

    public void ClickAt(float x, float y)
    {
        Pointer(PointerKind.Move, x, y, PointerButton.None);
        Pointer(PointerKind.Down, x, y);
        Pointer(PointerKind.Up, x, y);
    }

    public void DoubleClickAt(float x, float y)
    {
        Pointer(PointerKind.Move, x, y, PointerButton.None);
        Pointer(PointerKind.Down, x, y);
        Pointer(PointerKind.Up, x, y);
        Pointer(PointerKind.DoubleClick, x, y);
        Pointer(PointerKind.Up, x, y);
    }

    /// <summary>Where a person would point at a control: the middle of the part of it that can be seen (a control half scrolled out of view is clicked on its visible half).</summary>
    public (float X, float Y) CentreOf(AccessibleNode n)
    {
        var b = n.VisibleBounds;
        return (b.X + b.Width / 2f, b.Y + b.Height / 2f);
    }

    public void Click(string name, string? role = null) => ClickNode(Need(name, role));

    public void ClickNode(AccessibleNode n)
    {
        // a person cannot point at what is scrolled out of view: the test must scroll to it first (Reveal), as a person would
        if (!n.OnScreen) throw new InvalidOperationException($"\"{n.Name}\" is scrolled out of view, so it cannot be clicked. Bring it into view first (Reveal).");
        var (x, y) = CentreOf(n);
        ClickAt(x, y);
    }

    /// <summary>Brings a control scrolled out of view into view the way the keyboard does (Tab until it has the keyboard); throws when it cannot be reached.</summary>
    public void Reveal(string name, string? role = null)
    {
        if (!TabTo(name, role)) throw new InvalidOperationException($"The keyboard never reached \"{name}\". What is there: " + string.Join("; ", Nodes.Where(n => n.Enabled).Select(n => $"{n.Name} [{n.Role}]")));
    }

    public void Wheel(float x, float y, int delta) => Pointer(PointerKind.Wheel, x, y, PointerButton.None, delta);

    public bool Key(int vk, KeyModifiers mods = KeyModifiers.None)
    {
        var handled = Panel.Key(new KeyEvent(vk, true, false, mods));
        Panel.Key(new KeyEvent(vk, false, false, mods));
        return handled;
    }

    public void Keys(params int[] keys)
    {
        foreach (var k in keys) Key(k);
    }

    public void Type(string text) => Panel.Text(text);

    /// <summary>Presses Tab until the named widget has the keyboard (up to a screenful of presses); false if it never does.</summary>
    public bool TabTo(string name, string? role = null)
    {
        for (var i = 0; i < 80; i++)
        {
            if (Nodes.Any(n => n.Focused && n.Name == name && (role is null || n.Role == role))) return true;
            Key(Components.Ui.Keys.Tab);
        }
        return Nodes.Any(n => n.Focused && n.Name == name);
    }

    public AccessibleNode? Focused => Nodes.FirstOrDefault(n => n.Focused);

    /// <summary>Lets time pass (timers fire, saves happen).</summary>
    public void Wait(double seconds) => Clock.Advance(TimeSpan.FromSeconds(seconds));

    public void Dispose()
    {
        _themeFollow.Dispose();
        Furniture?.Dispose();
        _panel?.Closed();
        _panel?.Dispose();
        Apps.Dispose();
        Drawer.Dispose();
        Calendar.Dispose();
        Memo.Dispose();
        Post.Dispose();
        Settings.Dispose();
        _folder.Dispose();
    }

    public string FilePath(string name) => _folder.File(name);
}
