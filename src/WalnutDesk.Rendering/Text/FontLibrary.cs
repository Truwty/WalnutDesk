using WalnutDesk.Core.IO;

namespace WalnutDesk.Rendering.Text;

public enum FontRole
{
    /// <summary>Headings and labels on paper (Georgia where it exists).</summary>
    Serif,
    SerifBold,
    SerifItalic,
    /// <summary>Everything that is plain text (Segoe UI where it exists).</summary>
    Sans,
    SansBold,
    /// <summary>Typewriter and code (Consolas where it exists).</summary>
    Mono,
    MonoBold,
}

/// <summary>A font with the fonts to try for characters it does not have.</summary>
public sealed class Font
{
    public Font(FontFile file, string name, IReadOnlyList<Font>? fallbacks = null)
    {
        File = file;
        Name = name;
        Fallbacks = fallbacks ?? Array.Empty<Font>();
    }

    public FontFile File { get; }
    public string Name { get; }
    public IReadOnlyList<Font> Fallbacks { get; internal set; }

    /// <summary>The font in this chain that has the character (this one first), or this one when none does.</summary>
    public FontFile For(int codepoint)
    {
        if (File.HasGlyph(codepoint)) return File;
        foreach (var f in Fallbacks)
            if (f.File.HasGlyph(codepoint)) return f.File;
        return File;
    }
}

/// <summary>
/// Finds fonts by family name in the folders where fonts are kept (Windows' own fonts folder, the person's fonts folder, the fonts shipped with the program).
/// Looking is done once, reading only the names inside each file.
/// </summary>
public sealed class FontLibrary
{
    private sealed record Record(string Path, int Index, string Family, string Style, bool Bold, bool Italic);

    private readonly List<string> _folders;
    private readonly ILog _log;
    private readonly object _gate = new();
    private List<Record>? _index;
    private readonly Dictionary<string, FontFile?> _loaded = new();
    private readonly Dictionary<FontRole, Font> _roles = new();

    public FontLibrary(IEnumerable<string> folders, ILog? log = null)
    {
        _folders = folders.Where(f => !string.IsNullOrWhiteSpace(f)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        _log = log ?? NullLog.Instance;
    }

    /// <summary>The usual places: Windows' fonts, the person's own fonts, the folder beside the program, and where Linux keeps them (for the preview tool).</summary>
    public static IReadOnlyList<string> DefaultFolders(string? programFolder = null)
    {
        var list = new List<string>();
        if (!string.IsNullOrEmpty(programFolder)) { list.Add(System.IO.Path.Combine(programFolder, "assets", "fonts")); list.Add(System.IO.Path.Combine(programFolder, "fonts")); }
        var fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        if (!string.IsNullOrEmpty(fonts)) list.Add(fonts);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrEmpty(local)) list.Add(System.IO.Path.Combine(local, "Microsoft", "Windows", "Fonts"));
        list.Add("/usr/share/fonts/truetype");
        list.Add("/usr/share/fonts");
        return list;
    }

    private static readonly Dictionary<FontRole, string[]> Preferred = new()
    {
        [FontRole.Serif] = new[] { "Georgia", "Cambria", "Palatino Linotype", "Times New Roman", "DejaVu Serif", "Liberation Serif", "Caladea", "FreeSerif" },
        [FontRole.SerifBold] = new[] { "Georgia", "Cambria", "Palatino Linotype", "Times New Roman", "DejaVu Serif", "Liberation Serif", "Caladea", "FreeSerif" },
        [FontRole.SerifItalic] = new[] { "Georgia", "Cambria", "Palatino Linotype", "Times New Roman", "DejaVu Serif", "Liberation Serif", "Caladea", "FreeSerif" },
        [FontRole.Sans] = new[] { "Segoe UI", "Calibri", "Tahoma", "Arial", "DejaVu Sans", "Liberation Sans", "Carlito", "FreeSans" },
        [FontRole.SansBold] = new[] { "Segoe UI", "Calibri", "Tahoma", "Arial", "DejaVu Sans", "Liberation Sans", "Carlito", "FreeSans" },
        [FontRole.Mono] = new[] { "Consolas", "Cascadia Mono", "Courier New", "DejaVu Sans Mono", "Liberation Mono", "FreeMono" },
        [FontRole.MonoBold] = new[] { "Consolas", "Cascadia Mono", "Courier New", "DejaVu Sans Mono", "Liberation Mono", "FreeMono" },
    };

    private static readonly string[] FallbackFamilies =
    {
        "Segoe UI", "Arial", "Segoe UI Symbol", "Microsoft YaHei", "Malgun Gothic", "Yu Gothic", "DejaVu Sans", "Noto Sans", "Liberation Sans", "FreeSans",
    };

    public Font Get(FontRole role)
    {
        lock (_gate)
        {
            if (_roles.TryGetValue(role, out var f)) return f;
            var bold = role is FontRole.SerifBold or FontRole.SansBold or FontRole.MonoBold;
            var italic = role == FontRole.SerifItalic;
            Font? found = null;
            foreach (var family in Preferred[role])
            {
                found = FindLocked(family, bold, italic);
                if (found is not null) break;
            }
            found ??= AnyFontLocked() ?? throw new FileNotFoundException("No usable TrueType font was found in " + string.Join(", ", _folders));
            _roles[role] = found;
            AttachFallbacksLocked(found);
            return found;
        }
    }

    public Font? Find(string family, bool bold = false, bool italic = false)
    {
        lock (_gate) return FindLocked(family, bold, italic);
    }

    private void AttachFallbacksLocked(Font font)
    {
        var list = new List<Font>();
        foreach (var fam in FallbackFamilies)
        {
            var f = FindLocked(fam, false, false);
            if (f is not null && f.File != font.File && list.All(x => x.File != f.File)) list.Add(f);
            if (list.Count >= 4) break;
        }
        font.Fallbacks = list;
    }

    private Font? FindLocked(string family, bool bold, bool italic)
    {
        var index = IndexLocked();
        var matches = index.Where(r => string.Equals(r.Family, family, StringComparison.OrdinalIgnoreCase)).ToList();
        if (matches.Count == 0) return null;
        var best = matches.OrderBy(r => (r.Bold == bold ? 0 : 4) + (r.Italic == italic ? 0 : 2) + (IsPlain(r.Style) ? 0 : 1)).First();
        var file = LoadLocked(best);
        return file is null ? null : new Font(file, best.Family);
    }

    private static bool IsPlain(string style) => style.Equals("Regular", StringComparison.OrdinalIgnoreCase) || style.Equals("Book", StringComparison.OrdinalIgnoreCase) || style.Equals("Bold", StringComparison.OrdinalIgnoreCase);

    private Font? AnyFontLocked()
    {
        foreach (var r in IndexLocked())
        {
            var f = LoadLocked(r);
            if (f is not null) return new Font(f, r.Family);
        }
        return null;
    }

    private FontFile? LoadLocked(Record r)
    {
        var key = r.Path + "#" + r.Index;
        if (_loaded.TryGetValue(key, out var cached)) return cached;
        FontFile? file = null;
        try { file = FontFile.Load(r.Path, r.Index); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or ArgumentException)
        {
            _log.Warn("Fonts", "load.failed", ("file", System.IO.Path.GetFileName(r.Path)), ("error", ex.Message));
        }
        _loaded[key] = file;
        return file;
    }

    private List<Record> IndexLocked()
    {
        if (_index is not null) return _index;
        var records = new List<Record>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in _folders)
        {
            if (!Directory.Exists(folder)) continue;
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(folder, "*.*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 4 }); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
            foreach (var path in files)
            {
                var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
                if (ext is not (".ttf" or ".ttc" or ".otf") || !seen.Add(path)) continue;
                try
                {
                    foreach (var (idx, fam, style) in FontFile.ReadNamesOnly(path))
                        records.Add(new Record(path, idx, fam, style, style.Contains("Bold", StringComparison.OrdinalIgnoreCase), style.Contains("Italic", StringComparison.OrdinalIgnoreCase) || style.Contains("Oblique", StringComparison.OrdinalIgnoreCase)));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
        _log.Info("Fonts", "indexed", ("fonts", records.Count), ("folders", _folders.Count));
        _index = records;
        return records;
    }
}
