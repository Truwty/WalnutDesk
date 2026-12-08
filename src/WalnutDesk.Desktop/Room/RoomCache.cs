using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.IO;
using WalnutDesk.Rendering.Room;

namespace WalnutDesk.Desktop.Room;

/// <summary>
/// Keeps drawn rooms on disk, so that starting the desk again (or going back to a look used before) shows the room at once instead of drawing it for a second or two.
/// A file holds the picture, which object is under each pixel, and where things are. It is only ever a copy: anything wrong with a file (cut short, from another
/// version, the wrong size) means it is ignored and removed, and the room is drawn instead.
/// </summary>
internal static class RoomCache
{
    private const uint Magic = 0x4D524457;      // "WDRM"
    private const int FormatVersion = 1;
    private const int MostEntries = 64;
    public const string Extension = ".wdr";
    private const string Prefix = "room-";

    public static string PathFor(string folder, string key) => Path.Combine(folder, Prefix + key + Extension);

    /// <summary>Writes a picture. Pixels are kept as the machine holds them (a copy is only ever read by the machine that wrote it).</summary>
    public static void Save(string path, string key, RoomImage image)
    {
        using var buffer = new MemoryStream(image.Width * image.Height * 3 / 2 + 4096);
        using (var w = new BinaryWriter(buffer, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            w.Write(Magic);
            w.Write(FormatVersion);
            w.Write(key);
            w.Write(image.Width);
            w.Write(image.Height);
            w.Write(image.Bounds.Count);
            foreach (var kv in image.Bounds)
            {
                w.Write((ushort)kv.Key);
                w.Write(kv.Value.X); w.Write(kv.Value.Y); w.Write(kv.Value.Width); w.Write(kv.Value.Height);
            }
            w.Write(image.Faces.Count);
            foreach (var kv in image.Faces)
            {
                w.Write(kv.Key);
                w.Write(kv.Value.X); w.Write(kv.Value.Y); w.Write(kv.Value.Width); w.Write(kv.Value.Height);
            }
            var lamp = image.Lighting;
            w.Write(lamp.LampPosition.X); w.Write(lamp.LampPosition.Y); w.Write(lamp.LampPosition.Z);
            w.Write(lamp.ShadowDirectionOnScreen.X); w.Write(lamp.ShadowDirectionOnScreen.Y);
            w.Write(lamp.LampHeightCm);
        }
        using (var deflate = new DeflateStream(buffer, CompressionLevel.Fastest, leaveOpen: true))
        {
            deflate.Write(MemoryMarshal.AsBytes(image.Picture.Pixels.AsSpan()));
            deflate.Write(MemoryMarshal.AsBytes(image.Owners.AsSpan()));
        }
        AtomicFile.WriteAllBytes(path, buffer.ToArray());
    }

    /// <summary>Reads a picture back. Throws when the file is not a good copy of the picture asked for.</summary>
    public static RoomImage Load(string path, string key, RoomSpec spec)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
        using var r = new BinaryReader(file, System.Text.Encoding.UTF8, leaveOpen: true);
        if (r.ReadUInt32() != Magic) throw new InvalidDataException("Not a kept room picture.");
        if (r.ReadInt32() != FormatVersion) throw new InvalidDataException("Kept by another version.");
        if (r.ReadString() != key) throw new InvalidDataException("Kept for another room.");
        var width = r.ReadInt32();
        var height = r.ReadInt32();
        if (width != spec.RenderSize.Width || height != spec.RenderSize.Height) throw new InvalidDataException("Kept at another size.");

        var boundsCount = r.ReadInt32();
        if (boundsCount < 0 || boundsCount > MostEntries) throw new InvalidDataException("Bad list of objects.");
        var bounds = new Dictionary<RoomObject, RectI>();
        for (var i = 0; i < boundsCount; i++)
        {
            var id = r.ReadUInt16();
            bounds[(RoomObject)id] = new RectI(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32());
        }
        var facesCount = r.ReadInt32();
        if (facesCount < 0 || facesCount > MostEntries) throw new InvalidDataException("Bad list of faces.");
        var faces = new Dictionary<int, RectF>();
        for (var i = 0; i < facesCount; i++)
        {
            var slot = r.ReadInt32();
            faces[slot] = new RectF(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        }
        var lamp = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        var away = new Vector2(r.ReadSingle(), r.ReadSingle());
        var lampHeight = r.ReadSingle();

        var picture = new PixelBuffer(width, height);
        var owners = new ushort[width * height];
        using (var inflate = new DeflateStream(file, CompressionMode.Decompress, leaveOpen: true))
        {
            inflate.ReadExactly(MemoryMarshal.AsBytes(picture.Pixels.AsSpan()));
            inflate.ReadExactly(MemoryMarshal.AsBytes(owners.AsSpan()));
            if (inflate.ReadByte() >= 0) throw new InvalidDataException("Extra data at the end.");
        }
        return new RoomImage(picture, owners, spec.View, bounds, faces, new RoomLighting(lamp, away, lampHeight));
    }

    /// <summary>Removes the oldest kept pictures beyond <paramref name="keep"/>, and any file left half written. Never throws.</summary>
    public static void Trim(string folder, int keep, string? keepPath, ILog log)
    {
        try
        {
            if (!Directory.Exists(folder)) return;
            var files = new DirectoryInfo(folder).GetFiles(Prefix + "*" + Extension).OrderByDescending(f => f.LastWriteTimeUtc).ToList();
            for (var i = keep; i < files.Count; i++)
            {
                if (keepPath is not null && string.Equals(files[i].FullName, keepPath, StringComparison.OrdinalIgnoreCase)) continue;
                try { files[i].Delete(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { log.Warn("Room", "cache.trim.failed", ("file", files[i].Name), ("error", ex.Message)); }
            }
            AtomicFile.SweepLeftovers(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Warn("Room", "cache.trim.failed", ("error", ex.Message));
        }
    }
}
