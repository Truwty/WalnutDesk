using System.Collections.Concurrent;
using WalnutDesk.Core.Scheduling;

namespace WalnutDesk.TestSupport;

/// <summary>A scheduler whose clock only moves when a test says so, so no test ever waits for time to pass.</summary>
public sealed class FakeScheduler : IScheduler
{
    private sealed class Entry : IDisposable
    {
        public double Due;
        public double Period;
        public Action Work = () => { };
        public bool Cancelled;
        public void Dispose() => Cancelled = true;
    }

    private readonly List<Entry> _entries = new();
    private readonly ConcurrentQueue<Action> _posted = new();      // work is posted from any thread, as with the real thing
    private double _now;

    public double NowMs => _now;

    public int PendingTimers => _entries.Count(e => !e.Cancelled);

    public void Post(Action work) => _posted.Enqueue(work);

    public IDisposable After(TimeSpan delay, Action work)
    {
        var e = new Entry { Due = _now + delay.TotalMilliseconds, Work = work };
        _entries.Add(e);
        return e;
    }

    public IDisposable Every(TimeSpan period, Action work)
    {
        var ms = Math.Max(1, period.TotalMilliseconds);
        var e = new Entry { Due = _now + ms, Period = ms, Work = work };
        _entries.Add(e);
        return e;
    }

    /// <summary>Runs everything that was posted (and anything those post in turn).</summary>
    public void Drain()
    {
        var guard = 0;
        while (_posted.TryDequeue(out var work))
        {
            work();
            if (++guard > 100000) throw new InvalidOperationException("Posted work never ends.");
        }
    }

    /// <summary>Moves the clock forward, running posted work and every timer that falls due, in order.</summary>
    public void Advance(TimeSpan span)
    {
        var target = _now + span.TotalMilliseconds;
        var guard = 0;
        Drain();
        while (true)
        {
            _entries.RemoveAll(e => e.Cancelled);
            var next = _entries.Where(e => e.Due <= target).OrderBy(e => e.Due).FirstOrDefault();
            if (next is null) break;
            _now = Math.Max(_now, next.Due);
            if (next.Period > 0) next.Due += next.Period;
            else next.Cancelled = true;
            next.Work();
            Drain();
            if (++guard > 1000000) throw new InvalidOperationException("Timers never end.");
        }
        _now = target;
        _entries.RemoveAll(e => e.Cancelled);
    }

    public void Advance(double milliseconds) => Advance(TimeSpan.FromMilliseconds(milliseconds));
}
