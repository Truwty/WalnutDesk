using System.Diagnostics;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Scheduling;
using WalnutDesk.Rendering.Stage;

namespace WalnutDesk.Components.Furniture;

/// <summary>One finished picture of a piece of furniture: the lit, shaded and shadowed 3D drawing of it, with a see-through background.</summary>
public sealed class FurnitureShot
{
    internal FurnitureShot(string key, PixelBuffer picture, long milliseconds)
    {
        Key = key;
        Picture = picture;
        Milliseconds = milliseconds;
    }

    /// <summary>What the picture was made for (the layout, the scale, the look); the same key always gives the same picture.</summary>
    public string Key { get; }

    public PixelBuffer Picture { get; }

    /// <summary>How long it took to draw, for the diagnostics page.</summary>
    public long Milliseconds { get; }
}

/// <summary>
/// Draws the 3D furniture the panels are built on (the console, the bookcase, the post box, the drawer) without holding anything up. A piece is described by a scene
/// built round the panel's own layout; drawing it takes a second or two on the processor, so it is done on another thread, one at a time, and the picture is kept.
/// Until it is ready a panel shows its flat drawing, and when it arrives <see cref="Ready"/> is raised (on the interface thread) so the panel paints again. A newer
/// request from the same panel (it was resized) replaces an older one that is not finished; a request that is asked for again moves to the front of the queue, so
/// the panel the person is looking at is drawn before one being got ready in advance.
/// </summary>
public sealed class FurnitureStudio : IDisposable
{
    private sealed class Job
    {
        public Job(string slot, string key, Func<StageScene> build)
        {
            Slot = slot;
            Key = key;
            Build = build;
        }

        public string Slot { get; }
        public string Key { get; }
        public Func<StageScene> Build { get; }
        public CancellationTokenSource Cancel { get; } = new();
    }

    private readonly IScheduler _scheduler;
    private readonly Action<Action> _background;
    private readonly Func<StageScene, CancellationToken, int, PixelBuffer>? _render;
    private readonly ILog _log;
    private readonly int _threads;
    private readonly int _keep;
    private readonly object _lock = new();
    private readonly Dictionary<string, FurnitureShot> _shots = new(StringComparer.Ordinal);
    private readonly LinkedList<string> _recent = new();
    private readonly HashSet<string> _failed = new(StringComparer.Ordinal);
    private readonly List<Job> _queue = new();
    private readonly Dictionary<string, Job> _bySlot = new(StringComparer.Ordinal);
    private bool _pumping;
    private bool _disposed;

    /// <param name="scheduler">Brings the news that a picture is ready back to the interface thread.</param>
    /// <param name="background">Runs the drawing on another thread. A test passes one that runs it at once, so a panel shows its furniture on the very first paint.</param>
    /// <param name="threads">How many processors may draw at once (0 leaves one free for the interface).</param>
    /// <param name="keep">How many pictures are kept.</param>
    /// <param name="render">Draws a scene instead of the 3D renderer: it is given the scene, a token that says when the picture is no longer wanted, and how many processors it may use.
    /// A test passes a quick one; the tool that makes the pictures for the documents passes one that keeps the scene it was given.</param>
    public FurnitureStudio(IScheduler scheduler, ILog? log = null, Action<Action>? background = null, int threads = 0, int keep = 10,
        Func<StageScene, CancellationToken, int, PixelBuffer>? render = null)
    {
        _scheduler = scheduler;
        _render = render;
        _log = log ?? NullLog.Instance;
        _background = background ?? (work => { var t = new Thread(() => work()) { IsBackground = true, Name = "Furniture drawing", Priority = ThreadPriority.BelowNormal }; t.Start(); });
        _threads = threads > 0 ? threads : Math.Max(1, Environment.ProcessorCount - 1);
        _keep = Math.Max(2, keep);
    }

    /// <summary>A picture is ready to show. Raised on the interface thread.</summary>
    public event Action? Ready;

    /// <summary>Asked before every request: false (on a slow machine, in compatibility mode) means nothing is drawn and the panels keep their flat drawing.</summary>
    public Func<bool>? Allowed { get; set; }

    /// <summary>How many pictures are waiting to be drawn or being drawn.</summary>
    public int Pending
    {
        get { lock (_lock) return _queue.Count + (_pumping ? 1 : 0); }
    }

    /// <summary>How many pictures are kept now.</summary>
    public int Count
    {
        get { lock (_lock) return _shots.Count; }
    }

    /// <summary>The picture for a piece of furniture if it has been drawn; otherwise null, and it is started (or moved to the front). Ask again, or wait for <see cref="Ready"/>.</summary>
    /// <param name="slot">Which panel is asking: a new request from it replaces an unfinished older one.</param>
    /// <param name="key">What the picture is for. Everything the picture depends on must be in the key.</param>
    /// <param name="build">Makes the scene. It runs on the drawing thread, so it may only use what it captured.</param>
    public FurnitureShot? Get(string slot, string key, Func<StageScene> build)
    {
        var start = false;
        lock (_lock)
        {
            if (_disposed || Allowed?.Invoke() == false) return null;
            if (_shots.TryGetValue(key, out var have))
            {
                _recent.Remove(key);
                _recent.AddFirst(key);
                return have;
            }
            if (_failed.Contains(key)) return null;
            if (_bySlot.TryGetValue(slot, out var pending))
            {
                if (pending.Key == key)
                {
                    // the same picture is already wanted: it goes to the front
                    if (_queue.Remove(pending)) _queue.Insert(0, pending);
                    return null;
                }
                pending.Cancel.Cancel();
                _queue.Remove(pending);
            }
            var job = new Job(slot, key, build);
            _bySlot[slot] = job;
            _queue.Insert(0, job);
            if (!_pumping)
            {
                _pumping = true;
                start = true;
            }
        }
        if (start) _background(Pump);
        lock (_lock) return _shots.GetValueOrDefault(key);
    }

    private int _made;
    private long _lastMilliseconds;

    /// <summary>
    /// For the diagnostics page: how many pictures have been drawn since the desk started, how long the last one took, and how many could not be drawn at all.
    /// </summary>
    public (int Drawn, long LastMilliseconds, int Failed) Statistics
    {
        get { lock (_lock) return (_made, _lastMilliseconds, _failed.Count); }
    }

    /// <summary>The picture for this key if it is ready, without asking for it.</summary>
    public FurnitureShot? Peek(string key)
    {
        lock (_lock) return _shots.GetValueOrDefault(key);
    }

    private void Pump()
    {
        while (true)
        {
            Job? job = null;
            lock (_lock)
            {
                while (_queue.Count > 0 && job is null)
                {
                    var next = _queue[0];
                    _queue.RemoveAt(0);
                    if (!next.Cancel.IsCancellationRequested) job = next;
                }
                if (job is null || _disposed)
                {
                    _pumping = false;
                    return;
                }
            }
            Draw(job);
        }
    }

    private void Draw(Job job)
    {
        FurnitureShot? shot = null;
        try
        {
            var watch = Stopwatch.StartNew();
            var scene = job.Build();
            var picture = _render is null ? new StageTracer(scene).Render(job.Cancel.Token, _threads).Picture : _render(scene, job.Cancel.Token, _threads);
            shot = new FurnitureShot(job.Key, picture, watch.ElapsedMilliseconds);
            _log.Info("furniture", "drawn", ("slot", job.Slot), ("size", $"{picture.Width}x{picture.Height}"), ("ms", shot.Milliseconds));
        }
        catch (OperationCanceledException)
        {
            // replaced by a newer request: nothing to keep
        }
        catch (Exception ex)
        {
            lock (_lock) _failed.Add(job.Key);
            _log.Warn("furniture", "failed", ("slot", job.Slot), ("error", ex.Message));
        }

        var raise = false;
        lock (_lock)
        {
            if (_bySlot.TryGetValue(job.Slot, out var current) && ReferenceEquals(current, job)) _bySlot.Remove(job.Slot);
            if (shot is not null && !_disposed)
            {
                _made++;
                _lastMilliseconds = shot.Milliseconds;
                _shots[shot.Key] = shot;
                _recent.Remove(shot.Key);
                _recent.AddFirst(shot.Key);
                while (_recent.Count > _keep)
                {
                    _shots.Remove(_recent.Last!.Value);
                    _recent.RemoveLast();
                }
                raise = true;
            }
        }
        if (raise) _scheduler.Post(() => { if (!_disposed) Ready?.Invoke(); });
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var job in _queue) job.Cancel.Cancel();
            foreach (var job in _bySlot.Values) job.Cancel.Cancel();
            _queue.Clear();
            _shots.Clear();
            _recent.Clear();
        }
    }
}
