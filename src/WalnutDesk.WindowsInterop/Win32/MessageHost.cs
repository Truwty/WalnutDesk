using System.ComponentModel;
using System.Runtime.InteropServices;
using WalnutDesk.Core.IO;
using WalnutDesk.WindowsInterop.Native;

namespace WalnutDesk.WindowsInterop.Win32;

/// <summary>Handles one window message. Returns true when it dealt with the message (and sets the value Windows is to be given back).</summary>
internal delegate bool MessageHandler(uint message, nuint wParam, nint lParam, out nint result);

/// <summary>
/// The program's one hidden window. Windows speaks to a program through a window: hotkeys, the notification-area icon, "the display changed", "the session was
/// locked", "the taskbar was made again" and the clock of the fallback timer all arrive here. It is a top-level window (not a message-only one) because
/// broadcast messages are not sent to message-only windows. It is never shown.
/// </summary>
internal sealed class MessageHost : IDisposable
{
    private const string ClassName = "WalnutDesk.MessageWindow";

    // Windows calls this delegate for as long as the window class exists, so it is kept in a static field and never collected.
    private static readonly WndProc Proc = Dispatch;
    private static readonly Dictionary<nint, MessageHost> Hosts = new();
    [ThreadStatic] private static MessageHost? s_creating;
    private static bool s_classRegistered;

    private readonly Dictionary<uint, MessageHandler> _handlers = new();
    private readonly ILog _log;
    private bool _disposed;

    public MessageHost(ILog log)
    {
        _log = log;
        var instance = Kernel32.GetModuleHandleW(null);
        if (!s_classRegistered)
        {
            var cls = new WNDCLASSEXW
            {
                CbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
                Style = 0,
                LpfnWndProc = Marshal.GetFunctionPointerForDelegate(Proc),
                HInstance = instance,
                LpszClassName = ClassName,
            };
            if (User32.RegisterClassExW(ref cls) == 0)
            {
                var error = Marshal.GetLastWin32Error();
                if (error != 1410) throw new Win32Exception(error, "The program's message window could not be set up.");   // 1410: already registered
            }
            s_classRegistered = true;
        }

        s_creating = this;
        try
        {
            Handle = User32.CreateWindowExW(Ws.ExToolWindow | Ws.ExNoActivate, ClassName, Core.Branding.ShortName + " message window", Ws.Popup, 0, 0, 0, 0, 0, 0, instance, 0);
        }
        finally { s_creating = null; }

        if (Handle == 0) throw new Win32Exception(Marshal.GetLastWin32Error(), "The program's message window could not be created.");
        ThreadId = Kernel32.GetCurrentThreadId();
    }

    /// <summary>The window handle (0 once the host is disposed).</summary>
    public nint Handle { get; private set; }

    /// <summary>The thread that owns the window and runs the message loop.</summary>
    public uint ThreadId { get; }

    public bool OnOwnThread => Kernel32.GetCurrentThreadId() == ThreadId;

    /// <summary>Takes charge of one message. A message has one owner: a second owner for the same message is a mistake in the program, not a condition to run into.</summary>
    public void Add(uint message, MessageHandler handler)
    {
        if (!_handlers.TryAdd(message, handler)) throw new InvalidOperationException($"Message 0x{message:X} already has a handler.");
    }

    public void Remove(uint message) => _handlers.Remove(message);

    private static nint Dispatch(nint hwnd, uint message, nuint wParam, nint lParam)
    {
        if (!Hosts.TryGetValue(hwnd, out var host))
        {
            // messages sent while the window is being made arrive before CreateWindowEx has returned the handle
            host = s_creating;
            if (host is null) return User32.DefWindowProcW(hwnd, message, wParam, lParam);
            Hosts[hwnd] = host;
        }
        return host.OnMessage(hwnd, message, wParam, lParam);
    }

    private nint OnMessage(nint hwnd, uint message, nuint wParam, nint lParam)
    {
        if (_handlers.TryGetValue(message, out var handler))
        {
            try
            {
                if (handler(message, wParam, lParam, out var result)) return result;
            }
            catch (Exception ex)
            {
                // an exception must never travel back through Windows' own frames; it would end the program
                _log.Error("win32", "message-handler-failed", ex, ("message", $"0x{message:X}"));
            }
        }
        if (message == Wm.NcDestroy) Hosts.Remove(hwnd);
        return User32.DefWindowProcW(hwnd, message, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        var h = Handle;
        Handle = 0;
        if (h != 0 && User32.IsWindow(h)) User32.DestroyWindow(h);
        Hosts.Remove(h);
        _handlers.Clear();
    }
}
