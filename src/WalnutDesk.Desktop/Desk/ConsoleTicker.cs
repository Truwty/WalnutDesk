using System.Globalization;
using WalnutDesk.Components.Panels;
using WalnutDesk.Core.Scheduling;
using WalnutDesk.Core.Windows;
using WalnutDesk.Desktop.Room;
using WalnutDesk.Settings;

namespace WalnutDesk.Desktop.Desk;

/// <summary>
/// Keeps the lit display on the console right: the time to the second and the master volume. It wakes once a second while the desk is showing and not at all while the
/// desk is put away. The volume is not asked for every second; it is read again when Windows says it changed.
/// </summary>
public sealed class ConsoleTicker : IDisposable
{
    private readonly IScheduler _scheduler;
    private readonly Func<DateTime> _now;
    private readonly Func<TimeSettings> _time;
    private readonly Func<CultureInfo> _culture;
    private readonly Func<VolumeState> _volume;
    private readonly Func<bool> _steady;
    private readonly Action<ConsoleReading> _publish;
    private IDisposable? _timer;
    private bool _running;
    private bool _disposed;

    /// <param name="steady">True when the colon should not blink (the person asked for less movement).</param>
    public ConsoleTicker(IScheduler scheduler, Func<DateTime> now, Func<TimeSettings> time, Func<CultureInfo> culture, Func<VolumeState> volume, Func<bool> steady, Action<ConsoleReading> publish)
    {
        _scheduler = scheduler;
        _now = now;
        _time = time;
        _culture = culture;
        _volume = volume;
        _steady = steady;
        _publish = publish;
    }

    public bool IsRunning => _running;

    /// <summary>What the display should show now.</summary>
    public ConsoleReading Reading()
    {
        var now = _now();
        var volume = _volume();
        var reading = ConsoleReading.At(now, ClockText.Uses24Hour(_time().Clock, _culture()), volume.Available ? (int)Math.Round(volume.Level * 100) : 0, volume.Muted || !volume.Available);
        return _steady() ? reading with { Colon = true } : reading;
    }

    public void Start()
    {
        if (_disposed || _running) return;
        _running = true;
        Tick();
    }

    public void Stop()
    {
        _running = false;
        _timer?.Dispose();
        _timer = null;
    }

    /// <summary>Shows the display again now (the volume or the clock's way of writing changed).</summary>
    public void Refresh()
    {
        if (_disposed || !_running) return;
        _publish(Reading());
    }

    private void Tick()
    {
        _timer?.Dispose();
        _timer = null;
        if (!_running || _disposed) return;
        _publish(Reading());
        // a few milliseconds after the next second begins, so that the reading made then shows the new second
        var wait = 1005 - _now().Millisecond;
        _timer = _scheduler.After(TimeSpan.FromMilliseconds(Math.Clamp(wait, 25, 1005)), Tick);
    }

    public void Dispose()
    {
        _disposed = true;
        Stop();
    }
}
