using System.Diagnostics;
using WalnutDesk.Core;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Windows;
using WalnutDesk.Desktop.Startup;
using WalnutDesk.Rendering.Icons;
using WalnutDesk.WindowsInterop.Win32;

namespace WalnutDesk.App;

/// <summary>The real machine behind <see cref="ProgramMain"/>: Windows, with the console it was started from and the dialogs it can show.</summary>
internal sealed class WindowsHost : IProgramHost
{
    public string ProgramFolder => AppContext.BaseDirectory;

    public string? ProcessPath => Environment.ProcessPath;

    public int SessionId
    {
        get
        {
            using var self = Process.GetCurrentProcess();
            return self.SessionId;
        }
    }

    public IDeskPlatform CreatePlatform(ILog log) => Win32Platform.Create(new Win32PlatformOptions { Log = log, TrayIcon = DeskIcon.Paint });

    public IWindowSystem CreateRescueWindowSystem(ILog log) => Win32Rescue.CreateWindowSystem(log);

    public void Say(string text, bool isError, bool dialogIfNoConsole)
    {
        if (StartupOutput.TryWrite(text, isError)) return;
        if (dialogIfNoConsole) StartupOutput.ShowDialog(Branding.ProductName, text, isError);
    }

    public void Wait(TimeSpan time) => Thread.Sleep(time);

    public IDisposable WatchForCrashes(Action<Exception> onCrash)
    {
        void OnUnhandled(object? sender, UnhandledExceptionEventArgs e)
        {
            if (e.ExceptionObject is Exception ex) onCrash(ex);
            else onCrash(new InvalidOperationException("Something that was not an exception was thrown: " + e.ExceptionObject));
        }

        AppDomain.CurrentDomain.UnhandledException += OnUnhandled;
        return new Unsubscribe(() => AppDomain.CurrentDomain.UnhandledException -= OnUnhandled);
    }

    private sealed class Unsubscribe(Action undo) : IDisposable
    {
        private Action? _undo = undo;

        public void Dispose() => Interlocked.Exchange(ref _undo, null)?.Invoke();
    }
}
