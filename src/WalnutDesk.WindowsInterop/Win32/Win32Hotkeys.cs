using System.Runtime.InteropServices;
using WalnutDesk.Core.Input;
using WalnutDesk.Core.IO;
using WalnutDesk.WindowsInterop.Native;

namespace WalnutDesk.WindowsInterop.Win32;

/// <summary>
/// System-wide key chords through Windows' own RegisterHotKey. A chord that another program already holds is reported as taken and is left alone; the program
/// never installs a keyboard hook, never reads other keys, and cannot take the chords Windows keeps for itself (Win+L, Ctrl+Alt+Del).
/// </summary>
internal sealed class Win32Hotkeys : IHotkeyService
{
    private readonly MessageHost _host;
    private readonly ILog _log;
    private readonly Dictionary<int, Hotkey> _registered = new();
    private bool _disposed;

    public Win32Hotkeys(MessageHost host, ILog log)
    {
        _host = host;
        _log = log;
        host.Add(Wm.Hotkey, OnHotkey);
    }

    public event Action<int>? Pressed;

    public HotkeyResult Register(int id, Hotkey hotkey)
    {
        if (_disposed) return new HotkeyResult(HotkeyOutcome.Failed);
        if (!hotkey.IsValid) return new HotkeyResult(HotkeyOutcome.Invalid);
        Unregister(id);   // registering an id again replaces its chord
        // KeyModifiersFlag uses the values Windows uses (Alt 1, Control 2, Shift 4, Windows 8); a held key must not repeat the command
        var modifiers = (uint)hotkey.Modifiers | Mod.NoRepeat;
        if (User32.RegisterHotKey(_host.Handle, id, modifiers, (uint)hotkey.VirtualKey))
        {
            _registered[id] = hotkey;
            _log.Info("hotkeys", "registered", ("id", id), ("chord", hotkey.ToString()));
            return new HotkeyResult(HotkeyOutcome.Registered);
        }
        var error = Marshal.GetLastWin32Error();
        var outcome = error == ErrorCodes.HotkeyAlreadyRegistered ? HotkeyOutcome.Taken : HotkeyOutcome.Failed;
        _log.Warn("hotkeys", "not-registered", ("id", id), ("chord", hotkey.ToString()), ("error", error), ("outcome", outcome));
        return new HotkeyResult(outcome, error);
    }

    public void Unregister(int id)
    {
        if (!_registered.Remove(id)) return;
        if (_host.Handle != 0) User32.UnregisterHotKey(_host.Handle, id);
    }

    private bool OnHotkey(uint message, nuint wParam, nint lParam, out nint result)
    {
        result = 0;
        var id = (int)wParam;
        if (_registered.ContainsKey(id)) Pressed?.Invoke(id);
        return true;
    }

    public void Dispose()
    {
        if (_disposed) return;
        foreach (var id in _registered.Keys.ToArray()) Unregister(id);   // every chord is given back, so nothing stays held after the program ends
        _disposed = true;
        _host.Remove(Wm.Hotkey);
    }
}
