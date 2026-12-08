using System.Globalization;
using WalnutDesk.Components.Apps;
using WalnutDesk.Components.Furniture;
using WalnutDesk.Components.Ui;
using WalnutDesk.Core.Animation;
using WalnutDesk.Core.Apps;
using WalnutDesk.Core.Data;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Scheduling;
using WalnutDesk.Core.Windows;
using WalnutDesk.Rendering.Text;
using WalnutDesk.Settings;

namespace WalnutDesk.Components.Panels;

/// <summary>The things on the desk that open into something to read and use.</summary>
public enum PanelId { Drawer, Bookshelf, Post, Control, Calendar, Memo, Clock, Settings, FirstRun }

/// <summary>
/// One thing on the desk that opens: the drawer, the shelf, the Control Panel and so on. A panel paints itself into a picture of its own size and is handed the pointer,
/// key and text events by the desk; it never touches Windows directly. Everything it does to the machine goes through the services it was given.
/// </summary>
public interface IDeskPanel : IDisposable
{
    PanelId Id { get; }
    string Title { get; }

    /// <summary>How big it would like to be on a screen with this scale and this much room (in pixels).</summary>
    SizeI PreferredSize(float scale, SizeI available);

    /// <summary>Tells the panel its size (in pixels) and the scale of the screen it is on. Called before the first paint and whenever either changes.</summary>
    void Resize(SizeI size, float scale);

    /// <summary>Paints the whole panel into a picture of the size given to <see cref="Resize"/>. Pixels outside its shape are left clear.</summary>
    void Paint(PixelBuffer target);

    bool Pointer(PointerEvent e);
    bool Key(KeyEvent e);
    bool Text(string text);
    bool Composition(CompositionEvent e);

    CursorKind Cursor { get; }
    /// <summary>Where the text caret is, for the input method; null when no text is being typed.</summary>
    RectI? CaretRect { get; }
    /// <summary>True while something on the panel is moving by itself and needs painting every frame.</summary>
    bool IsAnimating { get; }

    /// <summary>True while the panel's picture is a 3D drawing of a piece of furniture that already carries its own soft shadow on the desk, so the desk adds none of its own.</summary>
    bool DrawsOwnShadow => false;

    /// <summary>The picture is out of date: paint again.</summary>
    event Action? Invalidated;
    /// <summary>The panel wants to be put away (the Close button, Escape, or a program was launched).</summary>
    event Action? CloseRequested;
    /// <summary>Something a screen reader should say.</summary>
    event Action<string>? Announced;

    /// <summary>
    /// Reads what the panel will show when it opens (the state of the computer, say) and lays itself out for it, without opening it: no timers are started, nothing is marked as
    /// read, nothing is said. Called when a panel is only painted in advance, so that the 3D furniture drawn then is the one the first opening needs. The default does nothing.
    /// </summary>
    void Prepare() { }

    /// <summary>The panel is about to be shown: bring what it shows up to date and start whatever it does while open.</summary>
    void Opening();
    /// <summary>The panel was put away: stop timers and write down anything not yet written.</summary>
    void Closed();

    /// <summary>The widgets on the panel as a screen reader would list them.</summary>
    IReadOnlyList<AccessibleNode> Accessible();
}

/// <summary>One line of the diagnostics page: what was measured and what it was.</summary>
public sealed record DiagnosticLine(string Name, string Value);

/// <summary>What the panels may ask the desk to do. Each is something the person asked for by clicking or pressing a key.</summary>
public interface IDeskActions
{
    /// <summary>Opens another panel in place of this one.</summary>
    void Open(PanelId panel);

    /// <summary>Starts a program from the Start Menu. Nothing else can be started this way.</summary>
    LaunchResult Launch(AppEntry app);

    /// <summary>Unfolds a window that was folded onto the desk and brings it forward.</summary>
    bool ReopenFolded(nint handle);

    /// <summary>Unfolds every folded window.</summary>
    int RestoreAllWindows();

    /// <summary>Writes the calendar where the person can find it and says where. Null when it could not be written (the message says why).</summary>
    string? ExportCalendar(string icsText, out string message);

    /// <summary>Whether the desk starts when the person signs in (what Windows says, not what was remembered).</summary>
    bool StartWithWindowsEnabled { get; }

    /// <summary>Asks Windows to start the desk at sign-in, or not to. False when Windows refused.</summary>
    bool SetStartWithWindows(bool enabled);

    /// <summary>What the desk knows about itself: its version, how it draws, how long drawing takes, where its files are.</summary>
    IReadOnlyList<DiagnosticLine> Diagnostics();

    /// <summary>Opens the folder with the desk's log files in Explorer.</summary>
    bool OpenLogFolder();

    /// <summary>Plays a short sound of the desk's own (if sounds are on).</summary>
    void Sound(DeskSound sound);

    /// <summary>Ends the desk: the folded windows are unfolded first.</summary>
    void Quit();
}

/// <summary>The few sounds the desk makes itself.</summary>
public enum DeskSound { Paper, Drawer, Click, Bell }

/// <summary>The colours and fonts in use, replaced as a whole when the person changes contrast or text size.</summary>
public sealed class ThemeSource
{
    private readonly FontLibrary _fonts;
    private bool _highContrast;
    private double _textScale = 1.0;
    private bool _focusRings = true;

    public ThemeSource(FontLibrary fonts, bool highContrast = false, double textScale = 1.0, bool focusRings = true)
    {
        _fonts = fonts;
        _highContrast = highContrast;
        _textScale = textScale;
        _focusRings = focusRings;
        Current = Theme.Create(fonts, highContrast, textScale, focusRings);
    }

    public Theme Current { get; private set; }
    public event Action? Changed;

    /// <summary>Makes the theme the settings ask for. Nothing happens (and nobody is told) when it is the one already in use.</summary>
    public void Update(bool highContrast, double textScale, bool focusRings)
    {
        if (highContrast == _highContrast && Math.Abs(textScale - _textScale) < 1e-6 && focusRings == _focusRings) return;
        _highContrast = highContrast;
        _textScale = textScale;
        _focusRings = focusRings;
        Current = Theme.Create(_fonts, highContrast, textScale, focusRings);
        Changed?.Invoke();
    }

    /// <summary>
    /// Makes the theme the accessibility settings ask for now, and again whenever they change. Dispose the result to stop following. (The desk does this once when it
    /// starts; every panel then follows the theme.)
    /// </summary>
    public IDisposable Follow(SettingsStore settings)
    {
        void Apply(AccessibilitySettings a) => Update(a.HighContrast, a.TextScale, a.KeyboardFocusRings);
        void OnChanged(DeskSettings before, DeskSettings after)
        {
            if (before.Accessibility != after.Accessibility) Apply(after.Accessibility);
        }
        Apply(settings.Current.Accessibility);
        settings.Changed += OnChanged;
        return new Unsubscribe(() => settings.Changed -= OnChanged);
    }

    private sealed class Unsubscribe : IDisposable
    {
        private Action? _undo;
        public Unsubscribe(Action undo) { _undo = undo; }
        public void Dispose() => Interlocked.Exchange(ref _undo, null)?.Invoke();
    }
}

/// <summary>Everything a panel is given when it is made. Nothing here reaches Windows except through the contracts, so a panel can be run against fakes.</summary>
public sealed class PanelServices
{
    public required ThemeSource Themes { get; init; }
    public required IClipboard Clipboard { get; init; }
    public required IScheduler Scheduler { get; init; }
    public required Animator Animator { get; init; }
    public required SettingsStore Settings { get; init; }
    public required AppCatalog Apps { get; init; }
    public required DrawerStore Drawer { get; init; }
    public required CalendarStore Calendar { get; init; }
    public required MemoStore Memo { get; init; }
    public required PostBox Post { get; init; }
    public required IFoldedWindows Folded { get; init; }
    public required ISystemControls System { get; init; }
    public required IDeskActions Actions { get; init; }
    /// <summary>Draws the 3D furniture the panels stand on. Null draws none: every panel then shows its flat drawing (tests do this, so they stay quick).</summary>
    public FurnitureStudio? Furniture { get; init; }
    public ILog Log { get; init; } = NullLog.Instance;
    /// <summary>The time the panels show, so a test can say what time it is. Local time.</summary>
    public Func<DateTime> Now { get; init; } = () => DateTime.Now;
    /// <summary>The language and conventions dates and times are written in (month and day names, 12 or 24 hours). The person's own, unless a test says otherwise.</summary>
    public CultureInfo Culture { get; init; } = CultureInfo.CurrentCulture;
}
