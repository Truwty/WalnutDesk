using System.Numerics;
using System.Text;
using WalnutDesk.Rendering.Drawing;

namespace WalnutDesk.Rendering.Text;

/// <summary>
/// A TrueType font read from a file (outlines in a 'glyf' table; fonts that hold PostScript outlines are not supported and are reported as such). It can say
/// which glyph stands for a character, how wide it is, and what shape it has. It does no shaping: letters are laid out one after another, which is right for
/// Latin, Greek, Cyrillic and similar scripts and not for scripts that join or reorder letters.
/// </summary>
public sealed class FontFile
{
    private readonly byte[] _d;
    private readonly Dictionary<string, (int Offset, int Length)> _tables = new();
    private readonly Dictionary<int, GlyphOutline?> _outlines = new();
    private readonly int _locaOffset;
    private readonly int _glyfOffset;
    private readonly int _glyfLength;
    private readonly bool _longLoca;
    private readonly int _hmtxOffset;
    private readonly int _hMetrics;
    private readonly List<(int Platform, int Encoding, int Offset)> _cmaps = new();
    private (int Format, int Offset)? _unicodeMap;

    private FontFile(byte[] data, int fontOffset)
    {
        _d = data;
        var numTables = U16(fontOffset + 4);
        for (var i = 0; i < numTables; i++)
        {
            var rec = fontOffset + 12 + i * 16;
            if (rec + 16 > data.Length) throw new InvalidDataException("The font's table directory is cut short.");
            var tag = Encoding.ASCII.GetString(data, rec, 4);
            _tables[tag] = ((int)U32(rec + 8), (int)U32(rec + 12));
        }

        if (!_tables.TryGetValue("glyf", out var glyf) || !_tables.TryGetValue("loca", out var loca) || !_tables.ContainsKey("head") || !_tables.ContainsKey("cmap"))
            throw new NotSupportedException("The font does not hold TrueType outlines.");

        _glyfOffset = glyf.Offset;
        _glyfLength = glyf.Length;
        _locaOffset = loca.Offset;
        var head = _tables["head"].Offset;
        UnitsPerEm = Math.Max(16, (int)U16(head + 18));
        _longLoca = S16(head + 50) != 0;
        var maxp = _tables["maxp"].Offset;
        GlyphCount = U16(maxp + 4);

        var hhea = _tables["hhea"].Offset;
        Ascent = S16(hhea + 4) / (float)UnitsPerEm;
        Descent = S16(hhea + 6) / (float)UnitsPerEm;                    // negative
        LineGap = S16(hhea + 8) / (float)UnitsPerEm;
        _hMetrics = Math.Max(1, (int)U16(hhea + 34));
        _hmtxOffset = _tables["hmtx"].Offset;

        var cmap = _tables["cmap"].Offset;
        var n = U16(cmap + 2);
        for (var i = 0; i < n; i++)
            _cmaps.Add((U16(cmap + 4 + i * 8), U16(cmap + 6 + i * 8), cmap + (int)U32(cmap + 8 + i * 8)));
        _unicodeMap = PickMap();
        (Family, Style) = ReadNames(data, _tables);
    }

    public string Family { get; }
    public string Style { get; }
    public int UnitsPerEm { get; }
    public int GlyphCount { get; }
    /// <summary>Distance from the baseline to the top of the line, in ems.</summary>
    public float Ascent { get; }
    /// <summary>Distance from the baseline to the bottom of the line, in ems (negative).</summary>
    public float Descent { get; }
    public float LineGap { get; }
    public float LineHeight => Ascent - Descent + LineGap;
    public bool IsBold => Style.Contains("Bold", StringComparison.OrdinalIgnoreCase);
    public bool IsItalic => Style.Contains("Italic", StringComparison.OrdinalIgnoreCase) || Style.Contains("Oblique", StringComparison.OrdinalIgnoreCase);

    // ------------------------------------------------------------------------------------------------ loading

    public static FontFile FromBytes(byte[] data, int fontIndex = 0)
    {
        if (data.Length < 12) throw new InvalidDataException("The file is too small to be a font.");
        var offset = 0;
        var tag = Encoding.ASCII.GetString(data, 0, 4);
        if (tag == "ttcf")
        {
            var count = (int)ReadU32(data, 8);
            if (fontIndex < 0 || fontIndex >= count) throw new ArgumentOutOfRangeException(nameof(fontIndex));
            offset = (int)ReadU32(data, 12 + fontIndex * 4);
        }
        else if (tag == "OTTO") throw new NotSupportedException("The font holds PostScript outlines.");
        else if (ReadU32(data, 0) != 0x00010000 && tag != "true") throw new InvalidDataException("The file is not a TrueType font.");
        return new FontFile(data, offset);
    }

    public static FontFile Load(string path, int fontIndex = 0) => FromBytes(File.ReadAllBytes(path), fontIndex);

    /// <summary>Reads only the names of a font file (cheap enough to do for every file in the fonts folder). Returns an entry for each font in a collection.</summary>
    public static IReadOnlyList<(int Index, string Family, string Style)> ReadNamesOnly(string path)
    {
        var result = new List<(int, string, string)>();
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var header = new byte[16];
        if (fs.Read(header, 0, 16) < 12) return result;
        var tag = Encoding.ASCII.GetString(header, 0, 4);
        var offsets = new List<int>();
        if (tag == "ttcf")
        {
            var count = (int)Math.Min(ReadU32(header, 8), 32u);
            var table = new byte[count * 4];
            fs.Seek(12, SeekOrigin.Begin);
            if (fs.Read(table, 0, table.Length) < table.Length) return result;
            for (var i = 0; i < count; i++) offsets.Add((int)ReadU32(table, i * 4));
        }
        else if (ReadU32(header, 0) == 0x00010000 || tag == "true") offsets.Add(0);
        else return result;

        for (var idx = 0; idx < offsets.Count; idx++)
        {
            try
            {
                fs.Seek(offsets[idx], SeekOrigin.Begin);
                var dir = new byte[12];
                if (fs.Read(dir, 0, 12) < 12) continue;
                var numTables = ReadU16(dir, 4);
                var recs = new byte[numTables * 16];
                if (fs.Read(recs, 0, recs.Length) < recs.Length) continue;
                int nameOff = -1, nameLen = 0;
                var hasGlyf = false;
                for (var i = 0; i < numTables; i++)
                {
                    var t = Encoding.ASCII.GetString(recs, i * 16, 4);
                    if (t == "name") { nameOff = (int)ReadU32(recs, i * 16 + 8); nameLen = (int)ReadU32(recs, i * 16 + 12); }
                    else if (t == "glyf") hasGlyf = true;
                }
                if (nameOff < 0 || !hasGlyf || nameLen <= 0 || nameLen > 1_000_000) continue;
                var nameBytes = new byte[nameLen];
                fs.Seek(nameOff, SeekOrigin.Begin);
                if (fs.Read(nameBytes, 0, nameLen) < nameLen) continue;
                var (family, style) = ParseNames(nameBytes, 0);
                if (!string.IsNullOrEmpty(family)) result.Add((idx, family, style));
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or InvalidDataException) { }
        }
        return result;
    }

    // ------------------------------------------------------------------------------------------------ characters and metrics

    public int GlyphIndex(int codepoint)
    {
        if (_unicodeMap is not { } map) return 0;
        var o = map.Offset;
        switch (map.Format)
        {
            case 4:
            {
                if (codepoint > 0xFFFF) return 0;
                var segX2 = U16(o + 6);
                var endCodes = o + 14;
                var startCodes = endCodes + segX2 + 2;
                var deltas = startCodes + segX2;
                var rangeOffsets = deltas + segX2;
                var lo = 0;
                var hi = segX2 / 2 - 1;
                while (lo <= hi)
                {
                    var mid = (lo + hi) / 2;
                    var end = U16(endCodes + mid * 2);
                    if (codepoint > end) lo = mid + 1;
                    else
                    {
                        var start = U16(startCodes + mid * 2);
                        if (codepoint < start) hi = mid - 1;
                        else
                        {
                            var delta = S16(deltas + mid * 2);
                            var ro = U16(rangeOffsets + mid * 2);
                            if (ro == 0) return (codepoint + delta) & 0xFFFF;
                            var addr = rangeOffsets + mid * 2 + ro + (codepoint - start) * 2;
                            if (addr + 2 > _d.Length) return 0;
                            var g = U16(addr);
                            return g == 0 ? 0 : (g + delta) & 0xFFFF;
                        }
                    }
                }
                return 0;
            }
            case 12:
            {
                var groups = (int)U32(o + 12);
                var lo = 0;
                var hi = groups - 1;
                while (lo <= hi)
                {
                    var mid = (lo + hi) / 2;
                    var g = o + 16 + mid * 12;
                    var start = (int)U32(g);
                    var end = (int)U32(g + 4);
                    if (codepoint < start) hi = mid - 1;
                    else if (codepoint > end) lo = mid + 1;
                    else return (int)U32(g + 8) + (codepoint - start);
                }
                return 0;
            }
            case 6:
            {
                var first = U16(o + 6);
                var count = U16(o + 8);
                return codepoint >= first && codepoint < first + count ? U16(o + 10 + (codepoint - first) * 2) : 0;
            }
            default:
                return 0;
        }
    }

    public bool HasGlyph(int codepoint) => GlyphIndex(codepoint) != 0;

    /// <summary>The distance to move after drawing the glyph, in ems.</summary>
    public float Advance(int glyph)
    {
        var i = Math.Min(Math.Max(glyph, 0), _hMetrics - 1);
        return U16(_hmtxOffset + i * 4) / (float)UnitsPerEm;
    }

    // ------------------------------------------------------------------------------------------------ outlines

    /// <summary>The outline of a glyph in font units with y pointing up, or null for a glyph with no outline (a space).</summary>
    public VectorPath? Outline(int glyph)
    {
        lock (_outlines)
        {
            if (_outlines.TryGetValue(glyph, out var cached)) return cached?.VectorPath;
        }
        var built = Build(glyph, 0);
        lock (_outlines) _outlines[glyph] = built;
        return built?.VectorPath;
    }

    private sealed record GlyphOutline(VectorPath VectorPath);

    private GlyphOutline? Build(int glyph, int depth)
    {
        if (glyph < 0 || glyph >= GlyphCount || depth > 6) return null;
        var start = LocaAt(glyph);
        var end = LocaAt(glyph + 1);
        if (end <= start || start + 10 > _glyfLength) return null;
        var g = _glyfOffset + start;
        var contours = S16(g);
        if (contours >= 0) return BuildSimple(g, contours);
        return BuildComposite(g + 10, depth);
    }

    private int LocaAt(int glyph) => _longLoca ? (int)U32(_locaOffset + glyph * 4) : U16(_locaOffset + glyph * 2) * 2;

    private GlyphOutline? BuildSimple(int g, int contours)
    {
        if (contours == 0) return null;
        var p = g + 10;
        var ends = new int[contours];
        for (var i = 0; i < contours; i++) ends[i] = U16(p + i * 2);
        p += contours * 2;
        var pointCount = ends[^1] + 1;
        if (pointCount <= 0 || pointCount > 20000) return null;
        var instr = U16(p);
        p += 2 + instr;

        var flags = new byte[pointCount];
        for (var i = 0; i < pointCount;)
        {
            var f = _d[p++];
            flags[i++] = f;
            if ((f & 8) != 0)
            {
                var repeat = _d[p++];
                while (repeat-- > 0 && i < pointCount) flags[i++] = f;
            }
        }

        var xs = new int[pointCount];
        var ys = new int[pointCount];
        var v = 0;
        for (var i = 0; i < pointCount; i++)
        {
            var f = flags[i];
            if ((f & 2) != 0) { var dx = _d[p++]; v += (f & 16) != 0 ? dx : -dx; }
            else if ((f & 16) == 0) { v += S16(p); p += 2; }
            xs[i] = v;
        }
        v = 0;
        for (var i = 0; i < pointCount; i++)
        {
            var f = flags[i];
            if ((f & 4) != 0) { var dy = _d[p++]; v += (f & 32) != 0 ? dy : -dy; }
            else if ((f & 32) == 0) { v += S16(p); p += 2; }
            ys[i] = v;
        }

        var path = new VectorPath();
        var first = 0;
        for (var c = 0; c < contours; c++)
        {
            var last = ends[c];
            AddContour(path, xs, ys, flags, first, last);
            first = last + 1;
        }
        return new GlyphOutline(path);
    }

    private static void AddContour(VectorPath path, int[] xs, int[] ys, byte[] flags, int first, int last)
    {
        var n = last - first + 1;
        if (n < 2) return;
        Vector2 P(int i) => new(xs[first + i], ys[first + i]);
        bool On(int i) => (flags[first + i] & 1) != 0;

        // Start on the outline: at an on-curve point, or (when every point is off the curve) in the middle between two of them.
        var s = -1;
        for (var i = 0; i < n; i++) if (On(i)) { s = i; break; }

        Vector2 start;
        var seq = new List<(Vector2 Pt, bool On)>(n + 1);
        if (s >= 0)
        {
            start = P(s);
            for (var i = 1; i <= n; i++) seq.Add((P((s + i) % n), On((s + i) % n)));
        }
        else
        {
            start = (P(0) + P(n - 1)) / 2f;
            for (var i = 0; i < n; i++) seq.Add((P(i), false));
            seq.Add((start, true));
        }

        path.MoveTo(start.X, start.Y);
        Vector2? pending = null;
        foreach (var (pt, on) in seq)
        {
            if (on)
            {
                if (pending is { } c) { path.QuadTo(c.X, c.Y, pt.X, pt.Y); pending = null; }
                else path.LineTo(pt.X, pt.Y);
            }
            else
            {
                if (pending is { } c) path.QuadTo(c.X, c.Y, (c.X + pt.X) / 2f, (c.Y + pt.Y) / 2f);
                pending = pt;
            }
        }
        if (pending is { } last2) path.QuadTo(last2.X, last2.Y, start.X, start.Y);
        path.Close();
    }

    private GlyphOutline? BuildComposite(int p, int depth)
    {
        var path = new VectorPath();
        var more = true;
        var guard = 0;
        while (more && guard++ < 64)
        {
            var flags = U16(p);
            var index = U16(p + 2);
            p += 4;
            float dx, dy;
            if ((flags & 1) != 0) { dx = S16(p); dy = S16(p + 2); p += 4; }
            else { dx = (sbyte)_d[p]; dy = (sbyte)_d[p + 1]; p += 2; }
            if ((flags & 2) == 0) { dx = 0; dy = 0; }                 // point matching is not supported: the part is placed at the origin
            float a = 1, b = 0, c = 0, d = 1;
            if ((flags & 8) != 0) { a = d = F2Dot14(p); p += 2; }
            else if ((flags & 0x40) != 0) { a = F2Dot14(p); d = F2Dot14(p + 2); p += 4; }
            else if ((flags & 0x80) != 0) { a = F2Dot14(p); b = F2Dot14(p + 2); c = F2Dot14(p + 4); d = F2Dot14(p + 6); p += 8; }
            var part = Build(index, depth + 1);
            if (part is not null)
            {
                var m = new Matrix3x2(a, b, c, d, dx, dy);
                AppendTo(path, part.VectorPath.Transformed(m));
            }
            more = (flags & 0x20) != 0;
        }
        return path.IsEmpty ? null : new GlyphOutline(path);
    }

    private static void AppendTo(VectorPath target, VectorPath source)
    {
        foreach (var contour in source.Flatten(0.02f))
        {
            for (var i = 0; i < contour.Points.Length; i++)
            {
                var pt = contour.Points[i];
                if (i == 0) target.MoveTo(pt.X, pt.Y); else target.LineTo(pt.X, pt.Y);
            }
            target.Close();
        }
    }

    // ------------------------------------------------------------------------------------------------ names and tables

    private (int Format, int Offset)? PickMap()
    {
        (int, int)[] preference = { (3, 10), (0, 4), (0, 6), (3, 1), (0, 3), (0, 2), (0, 1), (0, 0) };
        foreach (var (plat, enc) in preference)
        {
            foreach (var m in _cmaps)
            {
                if (m.Platform != plat || m.Encoding != enc) continue;
                var fmt = U16(m.Offset);
                if (fmt is 4 or 12 or 6) return (fmt, m.Offset);
            }
        }
        foreach (var m in _cmaps)
        {
            var fmt = U16(m.Offset);
            if (fmt is 4 or 12 or 6) return (fmt, m.Offset);
        }
        return null;
    }

    private static (string, string) ReadNames(byte[] data, Dictionary<string, (int Offset, int Length)> tables)
    {
        if (!tables.TryGetValue("name", out var t) || t.Offset + t.Length > data.Length) return ("Unknown", "Regular");
        return ParseNames(data, t.Offset);
    }

    private static (string Family, string Style) ParseNames(byte[] data, int nameTable)
    {
        var count = ReadU16(data, nameTable + 2);
        var stringBase = nameTable + ReadU16(data, nameTable + 4);
        string? family = null, style = null, family16 = null, style17 = null;
        for (var i = 0; i < count; i++)
        {
            var rec = nameTable + 6 + i * 12;
            if (rec + 12 > data.Length) break;
            var platform = ReadU16(data, rec);
            var id = ReadU16(data, rec + 6);
            if (id is not (1 or 2 or 16 or 17)) continue;
            var len = ReadU16(data, rec + 8);
            var off = stringBase + ReadU16(data, rec + 10);
            if (off + len > data.Length) continue;
            string text;
            if (platform is 3 or 0) text = Encoding.BigEndianUnicode.GetString(data, off, len);
            else if (platform == 1) text = Encoding.Latin1.GetString(data, off, len);
            else continue;
            if (platform == 1 && (id == 1 && family is not null || id == 2 && style is not null)) continue;
            switch (id)
            {
                case 1: family = text; break;
                case 2: style = text; break;
                case 16: family16 = text; break;
                case 17: style17 = text; break;
            }
        }
        return (family16 ?? family ?? "Unknown", style17 ?? style ?? "Regular");
    }

    private ushort U16(int o) => ReadU16(_d, o);
    private short S16(int o) => (short)ReadU16(_d, o);
    private uint U32(int o) => ReadU32(_d, o);
    private float F2Dot14(int o) => S16(o) / 16384f;

    private static ushort ReadU16(byte[] d, int o) => o + 2 > d.Length || o < 0 ? (ushort)0 : (ushort)((d[o] << 8) | d[o + 1]);
    private static uint ReadU32(byte[] d, int o) => o + 4 > d.Length || o < 0 ? 0 : ((uint)d[o] << 24) | ((uint)d[o + 1] << 16) | ((uint)d[o + 2] << 8) | d[o + 3];
}
