using System.Diagnostics;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Scheduling;
using WalnutDesk.Core.Windows;

namespace WalnutDesk.WindowsInterop.Win32;

/// <summary>
/// The smallest piece of the Windows layer: a way to look at windows and unfold them, with no hooks, no message loop and no overlays. It is what brings windows
/// back when the desk is not in charge: after a crash, or when the person asks for the windows back and the desk does not answer.
/// </summary>
public static class Win32Rescue
{
    public static IWindowSystem CreateWindowSystem(ILog log) => new Win32WindowSystem(new ClockOnly(), log);

    /// <summary>A clock and nothing else: the window system uses the time to remember answers for a minute, and a rescue schedules nothing.</summary>
    private sealed class ClockOnly : IScheduler
    {
        private readonly long _start = Stopwatch.GetTimestamp();

        public double NowMs => Stopwatch.GetElapsedTime(_start).TotalMilliseconds;

        public void Post(Action work) => throw new NotSupportedException("A rescue has no message loop.");
        public IDisposable After(TimeSpan delay, Action work) => throw new NotSupportedException("A rescue has no message loop.");
        public IDisposable Every(TimeSpan period, Action work) => throw new NotSupportedException("A rescue has no message loop.");
    }
}
