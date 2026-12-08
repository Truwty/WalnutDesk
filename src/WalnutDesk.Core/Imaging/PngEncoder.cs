using System.Buffers.Binary;
using System.IO.Compression;

namespace WalnutDesk.Core.Imaging;

/// <summary>Writes pictures as PNG files (8-bit RGBA, straight alpha). Used for the preview tool, test fixtures and the icon.</summary>
public static class PngEncoder
{
    private static readonly byte[] Signature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    public static byte[] Encode(PixelBuffer picture, bool dropAlpha = false)
    {
        var rgba = picture.ToStraightRgba();
        var channels = dropAlpha ? 3 : 4;
        var rowBytes = picture.Width * channels;
        var raw = new byte[(rowBytes + 1) * picture.Height];
        for (var y = 0; y < picture.Height; y++)
        {
            var o = y * (rowBytes + 1);
            raw[o] = 1;                                         // filter: Sub
            for (var x = 0; x < picture.Width; x++)
            {
                for (var c = 0; c < channels; c++)
                {
                    var v = rgba[(y * picture.Width + x) * 4 + c];
                    var left = x == 0 ? 0 : rgba[(y * picture.Width + x - 1) * 4 + c];
                    raw[o + 1 + x * channels + c] = (byte)(v - left);
                }
            }
        }

        using var compressed = new MemoryStream();
        using (var z = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true)) z.Write(raw, 0, raw.Length);

        using var output = new MemoryStream();
        output.Write(Signature);
        var header = new byte[13];
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(0), (uint)picture.Width);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), (uint)picture.Height);
        header[8] = 8;
        header[9] = dropAlpha ? (byte)2 : (byte)6;
        WriteChunk(output, "IHDR", header);
        WriteChunk(output, "IDAT", compressed.ToArray());
        WriteChunk(output, "IEND", Array.Empty<byte>());
        return output.ToArray();
    }

    public static void Save(PixelBuffer picture, string path, bool dropAlpha = false)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllBytes(path, Encode(picture, dropAlpha));
    }

    private static void WriteChunk(Stream s, string type, byte[] data)
    {
        Span<byte> len = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(len, (uint)data.Length);
        s.Write(len);
        var typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        s.Write(typeBytes);
        s.Write(data);
        var crc = Crc32(typeBytes, data);
        BinaryPrimitives.WriteUInt32BigEndian(len, crc);
        s.Write(len);
    }

    private static readonly uint[] CrcTable = BuildTable();

    private static uint[] BuildTable()
    {
        var t = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            t[n] = c;
        }
        return t;
    }

    private static uint Crc32(byte[] type, byte[] data)
    {
        var c = 0xFFFFFFFFu;
        foreach (var b in type) c = CrcTable[(c ^ b) & 255] ^ (c >> 8);
        foreach (var b in data) c = CrcTable[(c ^ b) & 255] ^ (c >> 8);
        return c ^ 0xFFFFFFFFu;
    }
}
