using WalnutDesk.Core.Quality;

namespace WalnutDesk.Settings;

/// <summary>Where the lamp stands. It is at the lower corner of the view, nearer the person than the things at the back of the desk, so shadows fall up and away.</summary>
public enum LampSide { LowerRight, LowerLeft }

public enum WeekStart { Monday, Sunday }

public enum ClockFormat { Auto, TwentyFourHour, TwelveHour }

public enum PanelPolling { Fast, Normal, Slow }

/// <summary>1. When the desk starts, what it puts in the notification area, and whether it has been set up.</summary>
public sealed record StartupSettings
{
    public bool FirstRunCompleted { get; init; }
    /// <summary>Whether the person asked for the desk to start when they sign in. The Run key is the truth; this remembers the person's wish so it can be put back.</summary>
    public bool StartWithWindows { get; init; }
    public bool ShowTrayIcon { get; init; } = true;
    /// <summary>Start with the desk away (only the notification-area icon and the hot keys), instead of showing it.</summary>
    public bool StartHidden { get; init; }
    public bool RestoreFoldedWindowsOnExit { get; init; } = true;
}

/// <summary>2. The room: the desk's wood and its planks.</summary>
public sealed record RoomSettings
{
    /// <summary>0 is a light walnut, 1 a very dark one.</summary>
    public double WoodTone { get; init; } = 0.45;
    public int PlankCount { get; init; } = 7;
    public double Grain { get; init; } = 1.0;
    public bool StainRings { get; init; } = true;
    /// <summary>Seeds the wood: the same number always gives the same desk.</summary>
    public int Seed { get; init; } = 20260;
}

/// <summary>3. The lamp that lights the room. This is a picture of a lamp: it does not change the brightness of the screen.</summary>
public sealed record LightingSettings
{
    public double LampIntensity { get; init; } = 1.0;
    /// <summary>0 is a cool white, 1 a deep amber.</summary>
    public double LampWarmth { get; init; } = 0.42;
    public LampSide LampSide { get; init; } = LampSide.LowerRight;
    public double Ambient { get; init; } = 0.35;
    public double ShadowSoftness { get; init; } = 0.6;
}

/// <summary>4. The paper around each program's window.</summary>
public sealed record PaperSettings
{
    public bool FramesEnabled { get; init; } = true;
    /// <summary>A window opened out to fill the screen has no paper round it; this keeps a small corner tab at its lower right so it can be refolded.</summary>
    public bool FrameMaximizedWindows { get; init; } = true;
    public bool ShowDogEar { get; init; } = true;
    public int DogEarHoverMs { get; init; } = 140;
    public double ShadowStrength { get; init; } = 1.0;
    public double PaperWarmth { get; init; } = 0.5;
    /// <summary>Programs that never get paper (their file names, such as "game.exe").</summary>
    public List<string> ExcludedPrograms { get; init; } = new();
    public bool ShowFoldedCards { get; init; } = true;

    // A record compares a list by reference, so two settings holding the same programs would differ. Settings are compared to see whether anything changed (and so
    // whether to tell the rest of the desk, redraw and write the file), hence the list is compared by what it holds.
    public bool Equals(PaperSettings? other) =>
        other is not null && FramesEnabled == other.FramesEnabled && FrameMaximizedWindows == other.FrameMaximizedWindows && ShowDogEar == other.ShowDogEar
        && DogEarHoverMs == other.DogEarHoverMs && ShadowStrength.Equals(other.ShadowStrength) && PaperWarmth.Equals(other.PaperWarmth) && ShowFoldedCards == other.ShowFoldedCards
        && ExcludedPrograms.SequenceEqual(other.ExcludedPrograms, StringComparer.Ordinal);

    public override int GetHashCode()
    {
        var h = new HashCode();
        h.Add(FramesEnabled); h.Add(FrameMaximizedWindows); h.Add(ShowDogEar); h.Add(DogEarHoverMs); h.Add(ShadowStrength); h.Add(PaperWarmth); h.Add(ShowFoldedCards);
        foreach (var program in ExcludedPrograms) h.Add(program, StringComparer.Ordinal);
        return h.ToHashCode();
    }
}

/// <summary>5. The drawer that holds the pinned programs and folded windows.</summary>
public sealed record DrawerSettings
{
    public bool OpenOnScreenEdge { get; init; }
    public bool CloseWhenLaunching { get; init; } = true;
    public int IconSize { get; init; } = 64;
}

/// <summary>6. The bookshelf of binders and the ALL APPS book.</summary>
public sealed record BookshelfSettings
{
    public bool ShowAllAppsBook { get; init; } = true;
    public bool CloseWhenLaunching { get; init; } = true;
    public bool WatchStartMenu { get; init; } = true;
    /// <summary>
    /// The person's own filing: a program (by its name, or the file name of what it runs, such as "chrome.exe") to a binder (Accessories, Development, Internet,
    /// Multimedia, Productivity, System Tools, Utilities, Games or Other). A binder name that is not one of these files the program in Other.
    /// </summary>
    public Dictionary<string, string> CategoryOverrides { get; init; } = new();
    /// <summary>Extra words that put a program in a binder: the binder's name, then the words that, found in a program's name, file it there.</summary>
    public Dictionary<string, List<string>> CategoryKeywords { get; init; } = new();

    // compared by what the lists and maps hold (see PaperSettings); the names of programs and binders are not case sensitive
    public bool Equals(BookshelfSettings? other) =>
        other is not null && ShowAllAppsBook == other.ShowAllAppsBook && CloseWhenLaunching == other.CloseWhenLaunching && WatchStartMenu == other.WatchStartMenu
        && SameMap(CategoryOverrides, other.CategoryOverrides, (a, b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
        && SameMap(CategoryKeywords, other.CategoryKeywords, (a, b) => a.SequenceEqual(b, StringComparer.OrdinalIgnoreCase));

    // names are matched without regard to case whatever comparer either map was made with (the settings the store holds are made with one that ignores case, but a map
    // someone built by hand is not), so that "equal" means the same both ways round
    private static bool SameMap<T>(Dictionary<string, T> a, Dictionary<string, T> b, Func<T, T, bool> same)
    {
        if (a.Count != b.Count) return false;
        var other = new Dictionary<string, T>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in b)
            if (!other.TryAdd(kv.Key, kv.Value)) return false;                      // two names that differ only in case cannot be matched one to one
        return a.All(kv => other.TryGetValue(kv.Key, out var o) && same(kv.Value, o));
    }

    public override int GetHashCode()
    {
        var h = new HashCode();
        h.Add(ShowAllAppsBook); h.Add(CloseWhenLaunching); h.Add(WatchStartMenu);
        // the order of a map's entries does not matter, so neither does it to the hash
        var entries = 0;
        foreach (var kv in CategoryOverrides) entries += StringComparer.OrdinalIgnoreCase.GetHashCode(kv.Key) ^ StringComparer.OrdinalIgnoreCase.GetHashCode(kv.Value);
        foreach (var kv in CategoryKeywords) entries += StringComparer.OrdinalIgnoreCase.GetHashCode(kv.Key) ^ kv.Value.Count;
        h.Add(entries);
        return h.ToHashCode();
    }
}

/// <summary>7. The post box that holds the desk's own messages.</summary>
public sealed record PostSettings
{
    public bool Enabled { get; init; } = true;
    public int MaxLetters { get; init; } = 100;
    public bool ShowToast { get; init; } = true;
}

/// <summary>8. The Control Panel at the back of the desk.</summary>
public sealed record PanelSettings
{
    public PanelPolling Polling { get; init; } = PanelPolling.Normal;
    public bool ShowLoad { get; init; } = true;
}

/// <summary>9. The clock, the calendar and the memo pad.</summary>
public sealed record TimeSettings
{
    public ClockFormat Clock { get; init; } = ClockFormat.Auto;
    public bool ShowSeconds { get; init; } = true;
    public WeekStart WeekStartsOn { get; init; } = WeekStart.Monday;
    public int MemoAutosaveSeconds { get; init; } = 2;
    public int MemoFontSize { get; init; } = 18;
}

/// <summary>10. How things move.</summary>
public sealed record MotionSettings
{
    public bool Enabled { get; init; } = true;
    public double Speed { get; init; } = 1.0;
    public bool FollowWindowsSetting { get; init; } = true;
}

/// <summary>11. Sounds the desk makes itself (paper, wood, a bell). They are made by the program; no recordings are used.</summary>
public sealed record AudioSettings
{
    public bool Enabled { get; init; }
    public double Volume { get; init; } = 0.5;
}

/// <summary>12. Key chords. Each must be a modifier and a key, and different from the others.</summary>
public sealed record HotkeySettings
{
    public bool Enabled { get; init; } = true;
    public string Drawer { get; init; } = "Ctrl+Alt+D";
    public string Bookshelf { get; init; } = "Ctrl+Alt+A";
    public string PostBox { get; init; } = "Ctrl+Alt+N";
    public string ControlPanel { get; init; } = "Ctrl+Alt+C";
    public string Memo { get; init; } = "Ctrl+Alt+M";
}

/// <summary>13. Making the desk easier to see and use.</summary>
public sealed record AccessibilitySettings
{
    public bool ReduceMotion { get; init; }
    public bool HighContrast { get; init; }
    public double TextScale { get; init; } = 1.0;
    public bool KeyboardFocusRings { get; init; } = true;
}

/// <summary>14. How hard the desk works, and what it writes down about itself.</summary>
public sealed record PerformanceSettings
{
    public QualityMode Quality { get; init; } = QualityMode.Auto;
    public bool CacheRoom { get; init; } = true;
    public Core.IO.LogLevel LogLevel { get; init; } = Core.IO.LogLevel.Info;
    public bool ShowFrameRate { get; init; }
}

/// <summary>Everything the person can set. It is a value: changing a setting makes a new one.</summary>
public sealed record DeskSettings
{
    public const int CurrentSchema = 1;

    public int Schema { get; init; } = CurrentSchema;
    public StartupSettings Startup { get; init; } = new();
    public RoomSettings Room { get; init; } = new();
    public LightingSettings Lighting { get; init; } = new();
    public PaperSettings Paper { get; init; } = new();
    public DrawerSettings Drawer { get; init; } = new();
    public BookshelfSettings Bookshelf { get; init; } = new();
    public PostSettings Post { get; init; } = new();
    public PanelSettings Panel { get; init; } = new();
    public TimeSettings Time { get; init; } = new();
    public MotionSettings Motion { get; init; } = new();
    public AudioSettings Audio { get; init; } = new();
    public HotkeySettings Hotkeys { get; init; } = new();
    public AccessibilitySettings Accessibility { get; init; } = new();
    public PerformanceSettings Performance { get; init; } = new();

    public static DeskSettings Defaults { get; } = new();

    /// <summary>The names of the fourteen categories, in the order the Settings notebook lists them.</summary>
    public static IReadOnlyList<string> CategoryNames { get; } =
        new[] { "Startup", "Room", "Lighting", "Paper", "Drawer", "Bookshelf", "Post", "Panel", "Time", "Motion", "Audio", "Hotkeys", "Accessibility", "Performance" };
}
