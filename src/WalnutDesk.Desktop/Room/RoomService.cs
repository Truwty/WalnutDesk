using System.Diagnostics;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Scheduling;
using WalnutDesk.Rendering.Room;
using WalnutDesk.Rendering.Text;

namespace WalnutDesk.Desktop.Room;

/// <summary>
/// Makes the pictures of the room, one for each screen, without holding up the desk. Drawing a room takes a second or two on the processor, so it is done on another
/// thread, one picture at a time. A quick coarse draft comes first when there is nothing yet to show; the real picture follows. Pictures are kept on disk, so most of
/// the time starting the desk draws nothing at all. A change that arrives while a picture is being made replaces it: only the newest request is ever shown.
/// All the events are raised on the interface thread.
/// </summary>
public sealed class RoomService : IDisposable
{
    private sealed class Slot
    {
        public string Name = string.Empty;
        public RoomSpec? Wanted;
        public ConsoleReading Console;
        public int Generation;
        public CancellationTokenSource? Cancel;
        public IDisposable? Timer;
        public RoomFrame? Current;
    }

    private readonly IScheduler _scheduler;
    private readonly FontLibrary _fonts;
    private readonly string? _cacheFolder;
    private readonly ILog _log;
    private readonly Action<Action> _background;
    private readonly TimeSpan _settle;
    private readonly int _cacheLimit;
    private readonly int _threads;
    private readonly string _salt;
    private readonly Dictionary<string, Slot> _slots = new(StringComparer.Ordinal);
    private readonly object _renderLock = new();
    private volatile bool _cacheEnabled = true;
    private bool _disposed;

    /// <param name="cacheFolder">Where pictures are kept; null keeps none.</param>
    /// <param name="background">Runs work on another thread. A test passes one that runs it at once.</param>
    /// <param name="settle">How long a change to a picture already on the screen waits (a slider still being dragged) before the new one is drawn.</param>
    /// <param name="cacheLimit">The most pictures kept on disk.</param>
    public RoomService(IScheduler scheduler, FontLibrary fonts, string? cacheFolder, ILog? log = null, Action<Action>? background = null, TimeSpan? settle = null,
        int cacheLimit = 8, int? threads = null)
    {
        _scheduler = scheduler;
        _fonts = fonts;
        _cacheFolder = cacheFolder;
        _log = log ?? NullLog.Instance;
        _background = background ?? (work => { var t = new Thread(() => work()) { IsBackground = true, Name = "Room drawing", Priority = ThreadPriority.BelowNormal }; t.Start(); });
        _settle = settle ?? TimeSpan.FromMilliseconds(400);
        _cacheLimit = Math.Max(1, cacheLimit);
        _threads = threads ?? Math.Max(1, Environment.ProcessorCount - 1);
        // the fonts the nameplates are lettered in are part of what a picture looks like
        _salt = string.Join(",", Enum.GetValues<FontRole>().Select(role => fonts.Get(role).Name));
    }

    /// <summary>
    /// Whether pictures are read from and kept on disk (the person can switch this off in Settings). Pictures already kept stay where they are; they are simply not
    /// used and not added to while it is off.
    /// </summary>
    public bool CacheEnabled
    {
        get => _cacheEnabled;
        set => _cacheEnabled = value;
    }

    /// <summary>A picture is ready to show: a draft, a copy read from disk, or the real thing. Raised for each, in that order.</summary>
    public event Action<RoomFrame>? Ready;

    /// <summary>A picture could not be drawn at all (the screen shows what it had).</summary>
    public event Action<string, Exception>? Failed;

    /// <summary>The console's display was drawn again, so the screen should show its part again. The area is in screen pixels.</summary>
    public event Action<RoomFrame, Core.Geometry.RectI>? ConsoleDrawn;

    /// <summary>The picture a screen has now (the newest one that was delivered), or null.</summary>
    public RoomFrame? Current(string slot) => _slots.TryGetValue(slot, out var s) ? s.Current : null;

    /// <summary>True while a picture is being drawn (or waiting to be).</summary>
    public bool IsBusy => _slots.Values.Any(s => s.Cancel is not null || s.Timer is not null);

    /// <summary>The name of the file a picture would be kept in (for tests and the diagnostics page), or null when none are kept.</summary>
    public string? CachePathFor(RoomSpec spec) => _cacheFolder is null ? null : RoomCache.PathFor(_cacheFolder, spec.Key(_salt));

    // ------------------------------------------------------------------------------------------------------------------------------- asking

    /// <summary>
    /// Asks for the room for a screen. Asking again for what is already shown (or already being made) does nothing. The first picture for a screen is started at
    /// once; a change to one already there waits a little in case more changes follow.
    /// </summary>
    public void Request(string slotName, RoomSpec spec, ConsoleReading console)
    {
        if (_disposed) return;
        var slot = GetSlot(slotName);
        slot.Console = console;
        var showing = slot.Current is { IsDraft: false } c && c.Spec == spec;
        if (slot.Wanted == spec && (showing || slot.Cancel is not null)) return;   // nothing new

        slot.Wanted = spec;
        slot.Generation++;
        slot.Cancel?.Cancel();
        slot.Cancel = null;
        slot.Timer?.Dispose();
        slot.Timer = null;
        if (showing) return;                        // what was wanted last is what is on the screen after all
        var generation = slot.Generation;
        var firstForThisSize = slot.Current is null || slot.Current.Screen != spec.Screen;
        if (firstForThisSize) Start(slot, generation);
        else slot.Timer = _scheduler.After(_settle, () => { if (!_disposed && slot.Generation == generation) Start(slot, generation); });
    }

    /// <summary>Stops caring about a screen (it was unplugged).</summary>
    public void Forget(string slotName)
    {
        if (!_slots.Remove(slotName, out var slot)) return;
        slot.Generation++;
        slot.Cancel?.Cancel();
        slot.Timer?.Dispose();
    }

    private Slot GetSlot(string name)
    {
        if (!_slots.TryGetValue(name, out var slot)) _slots[name] = slot = new Slot { Name = name };
        return slot;
    }

    private void Start(Slot slot, int generation)
    {
        if (_disposed || slot.Generation != generation || slot.Wanted is not { } spec) return;
        slot.Timer = null;
        var cancel = new CancellationTokenSource();
        slot.Cancel = cancel;
        var name = slot.Name;
        var console = slot.Console;
        var haveSomething = slot.Current is not null && slot.Current.Screen == spec.Screen;
        _background(() => Work(name, spec, console, generation, haveSomething, cancel.Token));
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the work (on another thread)

    private void Work(string name, RoomSpec spec, ConsoleReading console, int generation, bool haveSomething, CancellationToken cancel)
    {
        lock (_renderLock)
        {
            try
            {
                if (cancel.IsCancellationRequested) return;
                var key = spec.Key(_salt);
                var path = _cacheFolder is null || !_cacheEnabled ? null : RoomCache.PathFor(_cacheFolder, key);

                // 1. a copy kept on disk
                if (path is not null && File.Exists(path))
                {
                    var kept = TryLoad(path, key, spec);
                    if (kept is not null)
                    {
                        try { File.SetLastWriteTimeUtc(path, DateTime.UtcNow); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                        Deliver(name, generation, new RoomFrame(name, spec, kept, isDraft: false, fromCache: true, TimeSpan.Zero, null, null, null), cancel);
                        return;
                    }
                }

                // 2. a quick coarse picture first, when there is nothing at all on the screen yet
                if (!haveSomething && spec.Quality.RoomScale > 0.3f && spec.Look.SoftShadows)
                {
                    var draft = Draw(name, spec.Draft(), console, isDraft: true, cancel);
                    Deliver(name, generation, draft, cancel);
                }

                // 3. the picture
                var frame = Draw(name, spec, console, isDraft: false, cancel);
                Deliver(name, generation, frame, cancel);
                if (path is not null && !cancel.IsCancellationRequested) Keep(path, key, frame);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                _log.Error("Room", "draw.failed", ex, ("screen", name), ("width", spec.Screen.Width), ("height", spec.Screen.Height));
                _scheduler.Post(() =>
                {
                    if (_disposed || !_slots.TryGetValue(name, out var s) || s.Generation != generation) return;
                    s.Cancel = null;
                    Failed?.Invoke(name, ex);
                });
            }
        }
    }

    private RoomFrame Draw(string name, RoomSpec spec, ConsoleReading console, bool isDraft, CancellationToken cancel)
    {
        var view = spec.View;
        var textures = MakeTextures(view, console);
        var tracer = new RoomTracer(view, spec.Look, textures);
        var clock = Stopwatch.StartNew();
        var image = tracer.Render(cancel, _threads);
        clock.Stop();
        _log.Info("Room", isDraft ? "draft.drawn" : "room.drawn", ("screen", name), ("size", $"{image.Width}x{image.Height}"), ("quality", spec.Quality.Mode), ("ms", (long)clock.ElapsedMilliseconds));
        return new RoomFrame(name, spec, image, isDraft, fromCache: false, clock.Elapsed, tracer, textures, console);
    }

    private RoomTextures MakeTextures(RoomView view, ConsoleReading c)
    {
        var textures = RoomArt.DefaultTextures(_fonts, new DateTime(2000, 1, 1, Math.Clamp(c.Hour, 0, 23), Math.Clamp(c.Minute, 0, 59), Math.Clamp(c.Second, 0, 59)), c.VolumePercent, c.Muted, RoomArt.TexelsFor(view));
        return textures;
    }

    private RoomImage? TryLoad(string path, string key, RoomSpec spec)
    {
        try
        {
            var clock = Stopwatch.StartNew();
            var image = RoomCache.Load(path, key, spec);
            _log.Info("Room", "cache.hit", ("file", Path.GetFileName(path)), ("ms", (long)clock.ElapsedMilliseconds));
            return image;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or EndOfStreamException or ArgumentException or OutOfMemoryException)
        {
            _log.Warn("Room", "cache.unusable", ("file", Path.GetFileName(path)), ("error", ex.Message));
            try { File.Delete(path); } catch (Exception inner) when (inner is IOException or UnauthorizedAccessException) { }
            return null;
        }
    }

    private void Keep(string path, string key, RoomFrame frame)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            RoomCache.Save(path, key, frame.Image);
            RoomCache.Trim(_cacheFolder!, _cacheLimit, path, _log);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // the picture is only a copy kept for next time: failing to keep it costs nothing but the time to draw it again
            _log.Warn("Room", "cache.write.failed", ("file", Path.GetFileName(path)), ("error", ex.Message));
        }
    }

    private void Deliver(string name, int generation, RoomFrame frame, CancellationToken cancel)
    {
        if (cancel.IsCancellationRequested) return;
        _scheduler.Post(() =>
        {
            if (_disposed || !_slots.TryGetValue(name, out var slot) || slot.Generation != generation) return;
            if (slot.Cancel is { } c && c.Token == cancel && !frame.IsDraft) slot.Cancel = null;
            slot.Current = frame;
            Ready?.Invoke(frame);
        });
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the clock on the console

    /// <summary>
    /// Shows a new reading on the console's display: only the part of the picture that holds it is drawn again. Readings that arrive while one is being drawn are
    /// held and the newest is drawn next, so a busy machine never builds up a queue.
    /// </summary>
    public void UpdateConsole(RoomFrame frame, ConsoleReading reading)
    {
        if (_disposed || frame.IsDraft) return;
        if (frame.LastConsole == reading) return;
        if (frame.ConsoleBusy)
        {
            frame.PendingConsole = reading;       // the newest reading waits its turn; older ones are never drawn
            return;
        }
        // while a new room is being drawn (or about to be) this picture will be replaced: its clock is not worth the work
        if (IsBusy) return;
        frame.ConsoleBusy = true;
        _background(() => DrawConsole(frame, reading));
    }

    private void DrawConsole(RoomFrame frame, ConsoleReading reading)
    {
        try
        {
            if (frame.Tracer is null || frame.Textures is null)
            {
                // a picture read from disk has no tracer yet: make one (the scene is quick to build; nothing is drawn by it until asked)
                var view = frame.Spec.View;
                var textures = MakeTextures(view, reading);
                frame.Textures = textures;
                frame.Tracer = new RoomTracer(view, frame.Spec.Look, textures);
            }
            var texels = RoomArt.TexelsFor(frame.Spec.View);
            var display = RoomArt.ConsoleDisplay(_fonts, reading.Hour, reading.Minute, reading.Second, reading.Colon, reading.VolumePercent, reading.Muted, null, texels);
            frame.Textures!.Set(RoomTextures.ConsoleDisplay, new FaceTexture(display, glows: true, glowStrength: 1.15f));
            frame.Tracer!.RedrawFace(frame.Image, RoomTextures.ConsoleDisplay);
            frame.LastConsole = reading;
            var area = frame.FaceRect(RoomTextures.ConsoleDisplay);
            _scheduler.Post(() =>
            {
                frame.ConsoleBusy = false;
                if (_disposed) return;
                frame.Revision++;
                ConsoleDrawn?.Invoke(frame, area.Inflate(3f).Outer());
                if (frame.PendingConsole is { } next)
                {
                    frame.PendingConsole = null;
                    UpdateConsole(frame, next);
                }
            });
        }
        catch (Exception ex)
        {
            _log.Warn("Room", "console.failed", ("error", ex.Message));
            _scheduler.Post(() => { frame.ConsoleBusy = false; frame.PendingConsole = null; });
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var s in _slots.Values)
        {
            s.Generation++;
            s.Cancel?.Cancel();
            s.Timer?.Dispose();
        }
        _slots.Clear();
    }
}
