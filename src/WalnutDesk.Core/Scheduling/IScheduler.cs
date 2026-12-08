namespace WalnutDesk.Core.Scheduling;

/// <summary>
/// Running work on the program's one interface thread, now or later. The real one rides on the message loop; tests use one whose clock they move by hand,
/// so no test ever waits for time to pass.
/// </summary>
public interface IScheduler
{
    /// <summary>Milliseconds on a clock that only goes forward.</summary>
    double NowMs { get; }

    /// <summary>Runs <paramref name="work"/> on the interface thread as soon as it is free (from any thread).</summary>
    void Post(Action work);

    /// <summary>Runs <paramref name="work"/> once after <paramref name="delay"/>. Disposing the result cancels it.</summary>
    IDisposable After(TimeSpan delay, Action work);

    /// <summary>Runs <paramref name="work"/> every <paramref name="period"/> until the result is disposed.</summary>
    IDisposable Every(TimeSpan period, Action work);
}

/// <summary>A disposable that does nothing, for code that has nothing to cancel.</summary>
public sealed class NoDisposable : IDisposable
{
    public static readonly NoDisposable Instance = new();
    public void Dispose() { }
}
