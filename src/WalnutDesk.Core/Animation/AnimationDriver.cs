using WalnutDesk.Core.Scheduling;

namespace WalnutDesk.Core.Animation;

/// <summary>
/// Moves an <see cref="Animator"/> forward from the scheduler. A timer exists only while something is moving: when the last animation ends the timer is dropped, so a
/// desk at rest wakes up for nothing and costs nothing.
/// </summary>
public sealed class AnimationDriver : IDisposable
{
    /// <summary>About sixty steps a second while something moves.</summary>
    public static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(16);

    private readonly IScheduler _scheduler;
    private readonly Animator _animator;
    private IDisposable? _timer;
    private double _last;
    private bool _disposed;

    public AnimationDriver(IScheduler scheduler, Animator animator)
    {
        _scheduler = scheduler;
        _animator = animator;
        _animator.Started += Wake;
        if (_animator.IsAnimating) Wake();
    }

    /// <summary>True while the timer is running.</summary>
    public bool IsRunning => _timer is not null;

    private void Wake()
    {
        if (_disposed || _timer is not null) return;
        _last = _scheduler.NowMs;
        _timer = _scheduler.Every(Frame, Step);
    }

    private void Step()
    {
        if (_disposed) return;
        var now = _scheduler.NowMs;
        // a step that was held up (the machine was busy) is not allowed to make everything jump
        var dt = Math.Clamp((now - _last) / 1000.0, 0.0, 0.1);
        _last = now;
        _animator.Tick(dt);
        if (!_animator.IsAnimating)
        {
            _timer?.Dispose();
            _timer = null;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _animator.Started -= Wake;
        _timer?.Dispose();
        _timer = null;
    }
}
