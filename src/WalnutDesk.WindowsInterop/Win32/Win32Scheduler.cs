using System.Collections.Concurrent;
using System.Diagnostics;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Scheduling;
using WalnutDesk.WindowsInterop.Native;

namespace WalnutDesk.WindowsInterop.Win32;

/// <summary>
/// Work for the interface thread, now or later. Timers are kept here (not in Windows) and one high-resolution waitable timer is set to the earliest of them, so
/// a 16 ms animation step arrives every 16 ms instead of every 15.6 or 31 ms the way a plain window timer would. While nothing is scheduled no timer runs at all.
/// A window timer is also kept as a back-up, because a menu or a message box runs its own message loop and the main loop does not turn while it is open.
/// </summary>
internal sealed class Win32Scheduler : IScheduler, IDisposable
{
    public const uint MessageRun = Wm.App + 1;
    public const uint MessageRearm = Wm.App + 2;
    private const nuint BackupTimerId = 0x57444B54;
    private const double BackupSlackMs = 30;

    private sealed class Entry
    {
        public double Due;
        public double Period;
        public Action Work = null!;
        public volatile bool Cancelled;
    }

    private sealed class Cancel(Entry entry) : IDisposable
    {
        public void Dispose() => entry.Cancelled = true;
    }

    private readonly MessageHost _host;
    private readonly ILog _log;
    private readonly ConcurrentQueue<Action> _queue = new();
    private readonly List<Entry> _timers = new();
    private readonly object _gate = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private int _runPending;
    private bool _disposed;

    public Win32Scheduler(MessageHost host, ILog log)
    {
        _host = host;
        _log = log;
        TimerHandle = Kernel32.CreateWaitableTimerExW(0, null, Kernel32.CreateWaitableTimerHighResolution, Kernel32.TimerAllAccess);
        if (TimerHandle == 0) TimerHandle = Kernel32.CreateWaitableTimerExW(0, null, 0, Kernel32.TimerAllAccess);   // older than Windows 10 version 1803
        host.Add(MessageRun, OnRun);
        host.Add(MessageRearm, OnRearm);
        host.Add(Wm.Timer, OnBackupTimer);
    }

    /// <summary>The waitable timer the message loop waits on (0 when Windows would not make one; the backup timer still runs the work).</summary>
    public nint TimerHandle { get; private set; }

    public double NowMs => _clock.Elapsed.TotalMilliseconds;

    public void Post(Action work)
    {
        _queue.Enqueue(work);
        if (Interlocked.Exchange(ref _runPending, 1) == 0 && !_disposed) User32.PostMessageW(_host.Handle, MessageRun, 0, 0);
    }

    public IDisposable After(TimeSpan delay, Action work) => Add(delay.TotalMilliseconds, 0, work);

    public IDisposable Every(TimeSpan period, Action work) => Add(period.TotalMilliseconds, Math.Max(1, period.TotalMilliseconds), work);

    private IDisposable Add(double delayMs, double periodMs, Action work)
    {
        var entry = new Entry { Due = NowMs + Math.Max(0, delayMs), Period = periodMs, Work = work };
        lock (_gate) _timers.Add(entry);
        if (_host.OnOwnThread) ArmBackup();
        else User32.PostMessageW(_host.Handle, MessageRearm, 0, 0);
        return new Cancel(entry);
    }

    private bool OnRun(uint message, nuint wParam, nint lParam, out nint result)
    {
        result = 0;
        Interlocked.Exchange(ref _runPending, 0);
        // run what was waiting when this started; work that posts more work is run on the next turn so the message loop is never starved
        var count = _queue.Count;
        while (count-- > 0 && _queue.TryDequeue(out var work)) Run(work);
        if (!_queue.IsEmpty && Interlocked.Exchange(ref _runPending, 1) == 0) User32.PostMessageW(_host.Handle, MessageRun, 0, 0);
        return true;
    }

    private bool OnRearm(uint message, nuint wParam, nint lParam, out nint result)
    {
        result = 0;
        ArmBackup();
        return true;
    }

    private bool OnBackupTimer(uint message, nuint wParam, nint lParam, out nint result)
    {
        result = 0;
        if (wParam != BackupTimerId) return false;
        User32.KillTimer(_host.Handle, BackupTimerId);
        RunDue();
        return true;
    }

    private void Run(Action work)
    {
        try { work(); }
        catch (Exception ex) { _log.Error("scheduler", "work-failed", ex); }
    }

    /// <summary>Runs every timer that is due. Called by the message loop each time round, and by the backup timer.</summary>
    public void RunDue()
    {
        var now = NowMs;
        for (var guard = 0; guard < 1000; guard++)
        {
            Entry? next = null;
            lock (_gate)
            {
                _timers.RemoveAll(e => e.Cancelled);
                foreach (var e in _timers)
                    if (e.Due <= now && (next is null || e.Due < next.Due)) next = e;
                if (next is null) break;
                if (next.Period > 0)
                {
                    next.Due += next.Period;
                    if (next.Due <= now) next.Due = now + next.Period;   // do not try to catch up on missed steps
                }
                else _timers.Remove(next);
            }
            Run(next.Work);
        }
        ArmBackup();
    }

    /// <summary>Milliseconds until the next timer is due (0 if one is overdue), or -1 when nothing is scheduled.</summary>
    public double NextDelayMs()
    {
        lock (_gate)
        {
            double? due = null;
            foreach (var e in _timers)
                if (!e.Cancelled && (due is null || e.Due < due)) due = e.Due;
            return due is null ? -1 : Math.Max(0, due.Value - NowMs);
        }
    }

    /// <summary>Sets the waitable timer to the next due time (or stops it). Called by the message loop just before it waits.</summary>
    public void ArmWaitable()
    {
        if (TimerHandle == 0) return;
        var ms = NextDelayMs();
        if (ms < 0)
        {
            Kernel32.CancelWaitableTimer(TimerHandle);
            return;
        }
        var due = -Math.Max(1L, (long)(ms * 10_000));   // negative: relative, in units of 100 nanoseconds
        Kernel32.SetWaitableTimer(TimerHandle, ref due, 0, 0, 0, false);
    }

    private void ArmBackup()
    {
        if (_disposed || _host.Handle == 0) return;
        var ms = NextDelayMs();
        if (ms < 0) User32.KillTimer(_host.Handle, BackupTimerId);
        else User32.SetTimer(_host.Handle, BackupTimerId, (uint)Math.Clamp(ms + BackupSlackMs, 10, int.MaxValue), 0);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        lock (_gate) { foreach (var e in _timers) e.Cancelled = true; _timers.Clear(); }
        if (_host.Handle != 0) User32.KillTimer(_host.Handle, BackupTimerId);
        if (TimerHandle != 0) { Kernel32.CancelWaitableTimer(TimerHandle); Kernel32.CloseHandle(TimerHandle); TimerHandle = 0; }
    }
}
