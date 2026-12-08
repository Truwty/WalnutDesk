using System.Globalization;
using System.Text;

namespace WalnutDesk.Core.Apps;

public enum AppKind
{
    /// <summary>A shortcut (.lnk) or program (.exe) found in a Start Menu folder.</summary>
    Shortcut,
    /// <summary>A packaged (Store) app, started by its application user model id.</summary>
    Packaged,
    /// <summary>A web shortcut (.url).</summary>
    Url,
}

/// <summary>One program as the Start Menu lists it. Nothing here is invented: every entry was found by reading the Start Menu.</summary>
public sealed record AppEntry(string Id, string Name, string Target, AppKind Kind, string Folder = "", string? IconPath = null)
{
    /// <summary>Whether two entries are the same program as far as the person is concerned (same name and target).</summary>
    public string Key => (Name.Trim() + "|" + Target.Trim()).ToLowerInvariant();
}

/// <summary>The binders on the bookshelf. Anything that fits none of them goes in <see cref="Other"/>.</summary>
public enum AppCategory
{
    Accessories,
    Development,
    Internet,
    Multimedia,
    Productivity,
    SystemTools,
    Utilities,
    Games,
    Other,
}

public static class AppCategories
{
    public static string Title(AppCategory c) => c switch
    {
        AppCategory.Accessories => "Accessories",
        AppCategory.Development => "Development",
        AppCategory.Internet => "Internet",
        AppCategory.Multimedia => "Multimedia",
        AppCategory.Productivity => "Productivity",
        AppCategory.SystemTools => "System Tools",
        AppCategory.Utilities => "Utilities",
        AppCategory.Games => "Games",
        _ => "Other",
    };

    /// <summary>
    /// The binder a name stands for: its title, its enum name (with or without a space) in any case, or one of the names the shelves used to have. A name that is
    /// none of these is <see cref="AppCategory.Other"/>.
    /// </summary>
    public static AppCategory FromName(string? name)
    {
        var n = (name ?? string.Empty).Trim().Replace(" ", string.Empty).Replace("-", string.Empty).Replace("_", string.Empty).ToLowerInvariant();
        return n switch
        {
            "accessories" => AppCategory.Accessories,
            "development" or "dev" or "developer" or "developertools" => AppCategory.Development,
            "internet" or "web" or "network" => AppCategory.Internet,
            "multimedia" or "media" or "graphics" or "sound" or "video" => AppCategory.Multimedia,
            "productivity" or "office" => AppCategory.Productivity,
            "systemtools" or "system" or "administration" => AppCategory.SystemTools,
            "utilities" or "utility" => AppCategory.Utilities,
            "games" or "game" => AppCategory.Games,
            _ => AppCategory.Other,
        };
    }

    /// <summary>The binders in the order they stand on the shelf.</summary>
    public static IReadOnlyList<AppCategory> InShelfOrder { get; } = Enum.GetValues<AppCategory>();

    /// <summary>Start Menu folders whose name says what is in them.</summary>
    private static readonly (string Folder, AppCategory Category)[] FolderHints =
    {
        ("games", AppCategory.Games),
        ("windows accessories", AppCategory.Accessories),
        ("accessories", AppCategory.Accessories),
        ("windows ease of access", AppCategory.Accessories),
        ("accessibility", AppCategory.Accessories),
        ("windows administrative tools", AppCategory.SystemTools),
        ("administrative tools", AppCategory.SystemTools),
        ("windows system", AppCategory.SystemTools),
        ("windows tools", AppCategory.SystemTools),
        ("system tools", AppCategory.SystemTools),
        ("development", AppCategory.Development),
        ("visual studio", AppCategory.Development),
        ("windows powershell", AppCategory.Development),
        ("microsoft office", AppCategory.Productivity),
        ("office", AppCategory.Productivity),
        ("libreoffice", AppCategory.Productivity),
        ("startup", AppCategory.Other),
    };

    private static readonly (AppCategory Category, string[] Words)[] Rules =
    {
        (AppCategory.Games, new[] { "game", "steam", "xbox", "solitaire", "minecraft", "epic games", "battle.net", "gog galaxy" }),
        (AppCategory.Development, new[] { "visual studio", "code", "git", "python", "node", "powershell", "terminal", "command prompt", "developer", "sdk", "android studio", "intellij", "docker", "wsl", "debug", "compiler", "cmd" }),
        (AppCategory.Accessories, new[] { "notepad", "paint", "calculator", "snipping", "wordpad", "character map", "sticky notes", "voice recorder", "steps recorder", "magnifier", "narrator", "on-screen keyboard", "math input", "xps viewer" }),
        (AppCategory.Productivity, new[] { "word", "excel", "powerpoint", "outlook", "onenote", "office", "libreoffice", "writer", "calc", "impress", "access", "publisher", "teams", "acrobat", "pdf", "notepad++", "sticky", "calendar", "mail", "to do", "todo", "planner", "notion", "obsidian", "evernote" }),
        (AppCategory.Internet, new[] { "chrome", "firefox", "edge", "browser", "opera", "brave", "thunderbird", "discord", "slack", "zoom", "skype", "telegram", "whatsapp", "signal", "ftp", "putty", "vpn", "onedrive", "dropbox", "filezilla", "internet explorer" }),
        (AppCategory.Multimedia, new[] { "media", "music", "video", "photos", "vlc", "spotify", "player", "groove", "movies", "audio", "camera", "recorder", "podcast", "itunes", "obs", "photoshop", "gimp", "inkscape", "blender", "illustrator", "krita", "draw", "figma", "canva", "3d", "audacity", "paint.net" }),
        (AppCategory.SystemTools, new[] { "settings", "control panel", "task manager", "registry", "device manager", "disk", "defender", "security", "administrative", "event viewer", "services", "system information", "recovery", "backup", "update", "system", "file explorer", "this pc", "windows tools" }),
        (AppCategory.Utilities, new[] { "winrar", "7-zip", "zip", "everything", "clock", "alarm", "utility", "tool", "cleaner", "remote desktop", "quick assist", "powertoys", "ccleaner", "uninstall", "launcher" }),
    };

    /// <summary>The binder for an entry using only the built-in rules.</summary>
    public static AppCategory Categorize(AppEntry app) => AppCategorizer.Default.Categorize(app);

    internal static AppCategory? FromFolder(string folder)
    {
        var f = (folder ?? string.Empty).Trim().Replace('\\', '/').ToLowerInvariant();
        if (f.Length == 0) return null;
        foreach (var part in f.Split('/', StringSplitOptions.RemoveEmptyEntries))
            foreach (var (name, cat) in FolderHints)
                if (part == name || part.StartsWith(name + " ", StringComparison.Ordinal)) return cat == AppCategory.Other && name == "startup" ? null : cat;
        return null;
    }

    internal static AppCategory? FromWords(string text, IEnumerable<(AppCategory Category, string[] Words)> rules)
    {
        foreach (var (category, words) in rules)
            foreach (var w in words)
                if (ContainsWord(text, w)) return category;
        return null;
    }

    internal static IEnumerable<(AppCategory Category, string[] Words)> BuiltInRules => Rules;

    internal static bool ContainsWord(string text, string word)
    {
        if (string.IsNullOrEmpty(word)) return false;
        var from = 0;
        while (true)
        {
            var i = text.IndexOf(word, from, StringComparison.Ordinal);
            if (i < 0) return false;
            var before = i == 0 || !char.IsLetterOrDigit(text[i - 1]);
            var end = i + word.Length;
            var after = end >= text.Length || !char.IsLetterOrDigit(text[end]) || word.Length >= 5;
            if (before && after) return true;
            from = i + 1;
        }
    }
}

/// <summary>
/// Decides which binder a program is filed in. The person's own choices come first (a program by name, by target, or by the file name of its target), then the
/// name of the Start Menu folder it sits in, then words the person added for a binder, then the built-in words, and a program none of these place goes in Other.
/// </summary>
public sealed class AppCategorizer
{
    private readonly Dictionary<string, AppCategory> _overrides = new(StringComparer.Ordinal);
    private readonly List<(AppCategory Category, string[] Words)> _extra = new();

    public static AppCategorizer Default { get; } = new();

    public AppCategorizer(IReadOnlyDictionary<string, string>? overrides = null, IReadOnlyDictionary<string, List<string>>? keywords = null)
    {
        if (overrides is not null)
            foreach (var kv in overrides)
                if (!string.IsNullOrWhiteSpace(kv.Key)) _overrides[NameText.Fold(kv.Key.Trim())] = AppCategories.FromName(kv.Value);
        if (keywords is not null)
            foreach (var kv in keywords)
            {
                var words = kv.Value?.Where(w => !string.IsNullOrWhiteSpace(w)).Select(w => NameText.Fold(w.Trim())).ToArray() ?? Array.Empty<string>();
                if (words.Length > 0) _extra.Add((AppCategories.FromName(kv.Key), words));
            }
    }

    public AppCategory Categorize(AppEntry app)
    {
        if (_overrides.Count > 0)
        {
            if (_overrides.TryGetValue(NameText.Fold(app.Name.Trim()), out var byName)) return byName;
            if (_overrides.TryGetValue(app.Key, out var byKey)) return byKey;
            var file = SafeFileName(app.Target);
            if (file.Length > 0 && _overrides.TryGetValue(NameText.Fold(file), out var byFile)) return byFile;
        }
        var fromFolder = AppCategories.FromFolder(app.Folder);
        if (fromFolder is { } f) return f;
        var text = NameText.Fold(app.Name);
        if (_extra.Count > 0 && AppCategories.FromWords(text, _extra) is { } x) return x;
        return AppCategories.FromWords(text, AppCategories.BuiltInRules) ?? AppCategory.Other;
    }

    private static string SafeFileName(string target)
    {
        if (string.IsNullOrWhiteSpace(target)) return string.Empty;
        var t = target.Trim().Trim('"');
        var cut = Math.Max(t.LastIndexOf('\\'), t.LastIndexOf('/'));
        return cut >= 0 ? t[(cut + 1)..] : t;
    }
}

/// <summary>Text comparison that ignores case and accents, for sorting and searching names.</summary>
public static class NameText
{
    public static string Fold(string s)
    {
        if (string.IsNullOrEmpty(s)) return string.Empty;
        var d = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(d.Length);
        foreach (var c in d)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(c));
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>The letter a name is filed under in the A–Z index: its first letter or digit, accents removed; '#' for anything that is not a Latin letter.</summary>
    public static char IndexLetter(string name)
    {
        foreach (var c in Fold(name))
        {
            if (c is >= 'a' and <= 'z') return char.ToUpperInvariant(c);
            if (char.IsLetterOrDigit(c)) return '#';
        }
        return '#';
    }
}

/// <summary>The group of the A–Z index for one letter.</summary>
public sealed record IndexGroup(char Letter, IReadOnlyList<AppEntry> Apps);

/// <summary>
/// The list of programs as the bookshelf's binders and the ALL APPS book use it: one entry per program (duplicates between the two Start Menu folders are
/// merged), filed by binder, ordered A–Z, and searchable.
/// </summary>
public sealed class AppIndex
{
    private readonly List<AppEntry> _all;
    private readonly Dictionary<string, string> _folded = new();
    private readonly Dictionary<string, AppCategory> _category = new();

    public AppIndex(IEnumerable<AppEntry> entries, AppCategorizer? categorizer = null)
    {
        categorizer ??= AppCategorizer.Default;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        _all = new List<AppEntry>();
        foreach (var e in entries)
        {
            if (string.IsNullOrWhiteSpace(e.Name) || string.IsNullOrWhiteSpace(e.Target)) continue;
            if (seen.Add(e.Key)) _all.Add(e);
        }
        _all.Sort((a, b) => string.Compare(NameText.Fold(a.Name), NameText.Fold(b.Name), StringComparison.Ordinal) is var c && c != 0 ? c : string.CompareOrdinal(a.Id, b.Id));
        foreach (var a in _all)
        {
            _folded[a.Id + "|" + a.Key] = NameText.Fold(a.Name);
            _category[a.Id + "|" + a.Key] = categorizer.Categorize(a);
        }
    }

    /// <summary>The binder an entry of this index is filed in.</summary>
    public AppCategory CategoryOf(AppEntry app) => _category.TryGetValue(app.Id + "|" + app.Key, out var c) ? c : AppCategories.Categorize(app);

    public static AppIndex Empty { get; } = new(Array.Empty<AppEntry>());

    public IReadOnlyList<AppEntry> All => _all;
    public int Count => _all.Count;

    public IReadOnlyList<AppEntry> In(AppCategory category) => _all.Where(a => CategoryOf(a) == category).ToList();

    /// <summary>The binders that hold at least one program, in the order of <see cref="AppCategory"/>.</summary>
    public IReadOnlyList<(AppCategory Category, IReadOnlyList<AppEntry> Apps)> Binders() =>
        Enum.GetValues<AppCategory>().Select(c => (c, In(c))).Where(b => b.Item2.Count > 0).ToList();

    /// <summary>The A–Z index: a group for each letter that has a program, '#' last.</summary>
    public IReadOnlyList<IndexGroup> Alphabetical()
    {
        var groups = _all.GroupBy(a => NameText.IndexLetter(a.Name)).OrderBy(g => g.Key == '#' ? '~' : g.Key).Select(g => new IndexGroup(g.Key, g.ToList()));
        return groups.ToList();
    }

    /// <summary>
    /// The programs that match what the person typed, best first. Every word typed must be found: a name that begins with it ranks first, then a word of
    /// the name that begins with it, then any place in the name. An empty query returns every program; a query nothing matches returns nothing.
    /// </summary>
    public IReadOnlyList<AppEntry> Search(string? query)
    {
        var words = NameText.Fold(query ?? string.Empty).Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return _all;
        var scored = new List<(AppEntry App, int Score)>();
        foreach (var app in _all)
        {
            var name = _folded[app.Id + "|" + app.Key];
            var total = 0;
            var ok = true;
            foreach (var w in words)
            {
                var s = Score(name, w);
                if (s < 0) { ok = false; break; }
                total += s;
            }
            if (ok) scored.Add((app, total));
        }
        return scored.OrderBy(s => s.Score).ThenBy(s => s.App.Name.Length).ThenBy(s => s.App.Name, StringComparer.CurrentCultureIgnoreCase).Select(s => s.App).ToList();
    }

    private static int Score(string name, string word)
    {
        if (name.StartsWith(word, StringComparison.Ordinal)) return 0;
        var i = name.IndexOf(word, StringComparison.Ordinal);
        while (i > 0)
        {
            if (!char.IsLetterOrDigit(name[i - 1])) return 1;
            i = name.IndexOf(word, i + 1, StringComparison.Ordinal);
        }
        if (name.Contains(word, StringComparison.Ordinal)) return 2;
        return -1;
    }
}

/// <summary>Keyboard movement through a list laid out in rows of a given width, as in the pages of a book or the shelves of a binder.</summary>
public sealed class ListNavigator
{
    private int _count;

    public int Count
    {
        get => _count;
        set
        {
            _count = Math.Max(0, value);
            Selected = _count == 0 ? -1 : Math.Clamp(Selected, 0, _count - 1);
        }
    }

    public int Selected { get; private set; } = -1;
    public int Columns { get; set; } = 1;
    public int PageSize { get; set; } = 8;

    public void SelectFirst() => Selected = _count == 0 ? -1 : 0;
    public void Select(int index) => Selected = _count == 0 ? -1 : Math.Clamp(index, 0, _count - 1);

    public void Move(int dx, int dy)
    {
        if (_count == 0) { Selected = -1; return; }
        if (Selected < 0) { Selected = 0; return; }
        var cols = Math.Max(1, Columns);
        var next = Selected + dx + dy * cols;
        if (dy != 0 && (next < 0 || next >= _count)) return;                     // up from the first row or down from the last row stays where it is
        Selected = Math.Clamp(next, 0, _count - 1);
    }

    public void Home() => Selected = _count == 0 ? -1 : 0;
    public void End() => Selected = _count - 1;
    public void Page(int direction) => Selected = _count == 0 ? -1 : Math.Clamp((Selected < 0 ? 0 : Selected) + direction * PageSize * Math.Max(1, Columns), 0, _count - 1);
}
