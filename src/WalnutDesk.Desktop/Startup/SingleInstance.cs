using WalnutDesk.Core;

namespace WalnutDesk.Desktop.Startup;

/// <summary>
/// One desk for each Windows session. The first copy of the program takes a named lock; a later copy finds it taken and knows to hand its command over instead of
/// starting a second desk (two desks would fight over the same screen, the same key chords and the same windows). The lock is let go of when the program ends,
/// including when it is ended from outside.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    private Mutex? _mutex;

    private SingleInstance(Mutex mutex) => _mutex = mutex;

    /// <summary>The name for a Windows session. The lock lives in the session's own space; the pipe's name is machine-wide, which is why the number is in it.</summary>
    public static string NameForSession(int sessionId) => $"{Branding.InstanceName}.s{sessionId}";

    /// <summary>Takes the lock, or returns null when another copy in this session holds it. Must be released (disposed) by the same thread that took it.</summary>
    public static SingleInstance? TryAcquire(string name)
    {
        Mutex? mutex = null;
        try
        {
            mutex = new Mutex(initiallyOwned: true, @"Local\" + name, out var created);
            if (created) return new SingleInstance(mutex);

            // It exists. It is free to take only if the copy that held it ended without letting go (Windows then reports it as abandoned).
            try
            {
                if (mutex.WaitOne(0)) return new SingleInstance(mutex);
            }
            catch (AbandonedMutexException)
            {
                return new SingleInstance(mutex);
            }
            mutex.Dispose();
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            // a copy that runs with other rights (as administrator) made the lock and this one may not open it: that is still "another desk runs"
            mutex?.Dispose();
            return null;
        }
    }

    public void Dispose()
    {
        var mutex = Interlocked.Exchange(ref _mutex, null);
        if (mutex is null) return;
        try { mutex.ReleaseMutex(); }
        catch (ApplicationException) { /* released from another thread, or already free: the handle closing below lets go of it */ }
        mutex.Dispose();
    }
}
