namespace WalnutDesk.Core.Animation;

public enum TweenState { Running, Finished, Cancelled }

/// <summary>One value moving from one number to another over a time. It can be reversed in the middle (it turns round from where it is) and cancelled (it stays where it is).</summary>
public sealed class Tween
{
    private readonly Action<float> _update;
    private readonly Action? _done;
    private float _from;
    private float _to;
    private double _elapsed;
    private double _duration;

    internal Tween(float from, float to, double seconds, Easing easing, Action<float> update, Action? done)
    {
        _from = from;
        _to = to;
        _duration = Math.Max(0, seconds);
        Easing = easing;
        _update = update;
        _done = done;
        Value = from;
    }

    public Easing Easing { get; }
    public TweenState State { get; private set; } = TweenState.Running;
    public float Value { get; private set; }
    public float Target => _to;
    public float Progress => _duration <= 0 ? 1f : (float)Math.Clamp(_elapsed / _duration, 0, 1);

    internal void Step(double dt)
    {
        if (State != TweenState.Running) return;
        _elapsed += dt;
        var t = Progress;
        Value = _from + (_to - _from) * Easings.Apply(Easing, t);
        if (t >= 1f)
        {
            Value = _to;
            State = TweenState.Finished;
            _update(Value);
            _done?.Invoke();
        }
        else _update(Value);
    }

    /// <summary>Turns the motion round: it goes back to where it started, from where it is now, in the time it had spent getting here (at least a moment).</summary>
    public void Reverse()
    {
        if (State != TweenState.Running) return;
        var spent = Math.Max(0.05, Math.Min(_duration, _elapsed));
        (_from, _to) = (Value, _from);
        _duration = spent;
        _elapsed = 0;
    }

    public void Cancel()
    {
        if (State == TweenState.Running) State = TweenState.Cancelled;
    }

    internal void Complete()
    {
        if (State != TweenState.Running) return;
        Value = _to;
        State = TweenState.Finished;
        _update(Value);
        _done?.Invoke();
    }
}

/// <summary>The one place motion is driven from: every animation in the program is a <see cref="Tween"/> started here and stepped by <see cref="Tick"/>.</summary>
public sealed class Animator
{
    private readonly List<Tween> _running = new();

    /// <summary>When set, every motion finishes at once (the person has asked for no animation, or Windows has).</summary>
    public bool ReducedMotion { get; set; }

    /// <summary>A multiplier for how long motions take (the person's animation-speed setting): 1 is as designed, 2 is twice as fast.</summary>
    public float Speed { get; set; } = 1f;

    public bool IsAnimating => _running.Count > 0;
    public int Count => _running.Count;

    public event Action? Started;

    public Tween Start(float from, float to, double seconds, Easing easing, Action<float> update, Action? done = null)
    {
        var scaled = Speed <= 0.01f ? seconds : seconds / Speed;
        var tween = new Tween(from, to, ReducedMotion ? 0 : scaled, easing, update, done);
        if (tween.Progress >= 1f)
        {
            tween.Complete();
            return tween;
        }
        var wasIdle = _running.Count == 0;
        _running.Add(tween);
        update(from);
        if (wasIdle) Started?.Invoke();
        return tween;
    }

    /// <summary>Moves every motion on by <paramref name="seconds"/>. Motions started while stepping begin on the next tick.</summary>
    public void Tick(double seconds)
    {
        if (_running.Count == 0) return;
        var snapshot = _running.ToArray();
        foreach (var t in snapshot) t.Step(seconds);
        _running.RemoveAll(t => t.State != TweenState.Running);
    }

    public void CancelAll()
    {
        foreach (var t in _running) t.Cancel();
        _running.Clear();
    }

    /// <summary>Finishes every motion at once (used when the desk is going away).</summary>
    public void CompleteAll()
    {
        foreach (var t in _running.ToArray()) t.Complete();
        _running.Clear();
    }
}
