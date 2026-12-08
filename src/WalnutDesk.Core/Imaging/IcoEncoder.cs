using System.Buffers.Binary;

namespace WalnutDesk.Core.Imaging;

/// <summary>Writes a Windows icon (.ico) holding several sizes: DIB images for the small ones and a PNG for 256 pixels.</summary>
public static class IcoEncoder
{
    public const int MaxSide = 256;

    public static byte[] Encode(IReadOnlyList<PixelBuffer> images)
    {
        if (images.Count == 0) throw new ArgumentException("An icon needs at least one picture.", nameof(images));
        var payloads = new List<byte[]>();
        foreach (var img in images)
        {
            if (img.Width != img.Height || img.Width < 1 || img.Width > MaxSide) throw new ArgumentException($"An icon picture must be square and at most {MaxSide} pixels; this one is {img.Width}x{img.Height}.", nameof(images));
            payloads.Add(img.Width == MaxSide ? PngEncoder.Encode(img) : Dib(img));
        }

        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write((ushort)0);
        w.Write((ushort)1);
        w.Write((ushort)images.Count);
        var offset = 6 + 16 * images.Count;
        for (var i = 0; i < images.Count; i++)
        {
            var side = images[i].Width;
            w.Write((byte)(side == MaxSide ? 0 : side));
            w.Write((byte)(side == MaxSide ? 0 : side));
            w.Write((byte)0);
            w.Write((byte)0);
            w.Write((ushort)1);
            w.Write((ushort)32);
            w.Write((uint)payloads[i].Length);
            w.Write((uint)offset);
            offset += payloads[i].Length;
        }
        foreach (var p in payloads) w.Write(p);
        return ms.ToArray();
    }

    private static byte[] Dib(PixelBuffer img)
    {
        var side = img.Width;
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(40u);
        w.Write(side);
        w.Write(side * 2);                      // the height counts the colour picture and the mask
        w.Write((ushort)1);
        w.Write((ushort)32);
        w.Write(0u);
        w.Write((uint)(side * side * 4));
        w.Write(0); w.Write(0); w.Write(0u); w.Write(0u);
        var straight = img.ToStraightRgba();
        for (var y = side - 1; y >= 0; y--)
            for (var x = 0; x < side; x++)
            {
                var i = (y * side + x) * 4;
                w.Write(straight[i + 2]); w.Write(straight[i + 1]); w.Write(straight[i]); w.Write(straight[i + 3]);
            }
        var maskRow = ((side + 31) / 32) * 4;
        w.Write(new byte[maskRow * side]);
        return ms.ToArray();
    }
}
