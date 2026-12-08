using WalnutDesk.Core.Geometry;
using WalnutDesk.Rendering.Room;

namespace WalnutDesk.Desktop.Room;

/// <summary>What the lit display on the console shows: the time, and the master volume as a row of bars.</summary>
/// <param name="Time">The local time. The hours are shown as given, so a twelve-hour clock passes them already turned into 1 to 12.</param>
public readonly record struct ConsoleReading(int Hour, int Minute, int Second, bool Colon, int VolumePercent, bool Muted)
{
    /// <summary>A reading for a time, with the colon blinking once a second.</summary>
    public static ConsoleReading At(DateTime time, bool twentyFourHour, int volumePercent, bool muted)
    {
        var hour = time.Hour;
        if (!twentyFourHour) hour = hour % 12 == 0 ? 12 : hour % 12;
        return new ConsoleReading(hour, time.Minute, time.Second, time.Second % 2 == 0, Math.Clamp(volumePercent, 0, 100), muted);
    }
}

/// <summary>
/// A picture of the room made for one screen, kept with the map of which thing is under each pixel. All the places here are in <em>screen</em> pixels (those of the
/// monitor's work area), whatever size the picture was drawn at: the picture may be smaller than the screen (a lower quality) and is stretched to it.
/// </summary>
public sealed class RoomFrame
{
    internal RoomFrame(string slot, RoomSpec spec, RoomImage image, bool isDraft, bool fromCache, TimeSpan renderTime, RoomTracer? tracer, RoomTextures? textures, ConsoleReading? console)
    {
        Slot = slot;
        Spec = spec;
        Image = image;
        IsDraft = isDraft;
        FromCache = fromCache;
        RenderTime = renderTime;
        Tracer = tracer;
        Textures = textures;
        LastConsole = console;
    }

    /// <summary>Which screen it is for (the monitor's name).</summary>
    public string Slot { get; }
    public RoomSpec Spec { get; }
    public RoomImage Image { get; }
    public SizeI Screen => Spec.Screen;

    /// <summary>A coarse, quick picture shown while the real one is made.</summary>
    public bool IsDraft { get; }

    /// <summary>It was read from the copy kept on disk, not drawn.</summary>
    public bool FromCache { get; }

    /// <summary>How long drawing took (zero when it was read from disk).</summary>
    public TimeSpan RenderTime { get; }

    /// <summary>Counts the times a part of the picture was drawn again (the console's clock), so a screen knows its copy is out of date.</summary>
    public int Revision { get; internal set; }

    internal RoomTracer? Tracer { get; set; }
    internal RoomTextures? Textures { get; set; }
    internal ConsoleReading? LastConsole { get; set; }
    internal ConsoleReading? PendingConsole { get; set; }
    internal bool ConsoleBusy { get; set; }

    /// <summary>Picture pixels per screen pixel, across and down.</summary>
    public float ScaleX => Image.Width / (float)Math.Max(1, Screen.Width);
    public float ScaleY => Image.Height / (float)Math.Max(1, Screen.Height);

    /// <summary>The thing under a screen point (the desk itself where there is nothing else).</summary>
    public RoomObject ObjectAt(float x, float y)
    {
        if (float.IsNaN(x) || float.IsNaN(y)) return RoomObject.Desk;
        return Image.ObjectAt((int)Math.Floor(x * ScaleX), (int)Math.Floor(y * ScaleY));
    }

    /// <summary>The box round a thing on the screen, or empty when it is not in the picture.</summary>
    public RectF BoundsOf(RoomObject o) => Image.Bounds.TryGetValue(o, out var r) ? ToScreen(r.ToF()) : default;

    /// <summary>Where the picture on a face of the room (the console's display, a nameplate) lies on the screen.</summary>
    public RectF FaceRect(int slot) => Image.Faces.TryGetValue(slot, out var r) ? ToScreen(r) : default;

    /// <summary>One of the four small buttons on the console (0 clock, 1 day, 2 memo, 3 power), or empty when the console is not in the picture.</summary>
    public RectF ConsoleButtonRect(int index)
    {
        var face = FaceRect(RoomTextures.ConsoleFace);
        if (face.IsEmpty) return default;
        var b = RoomArt.ConsoleButton(index);
        var across = RoomArt.ConsoleFaceX1 - RoomArt.ConsoleFaceX0;
        var up = RoomArt.ConsoleFaceY1 - RoomArt.ConsoleFaceY0;
        var left = face.X + (b.X - RoomArt.ConsoleFaceX0) / across * face.Width;
        var top = face.Y + (RoomArt.ConsoleFaceY1 - (b.Y + b.Height)) / up * face.Height;
        return new RectF(left, top, b.Width / across * face.Width, b.Height / up * face.Height);
    }

    private RectF ToScreen(RectF picture)
    {
        var sx = Image.Width / (float)Math.Max(1, Screen.Width);
        var sy = Image.Height / (float)Math.Max(1, Screen.Height);
        return new RectF(picture.X / sx, picture.Y / sy, picture.Width / sx, picture.Height / sy);
    }
}
