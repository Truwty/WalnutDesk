using System.Runtime.InteropServices;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Windows;
using WalnutDesk.WindowsInterop.Native;

namespace WalnutDesk.WindowsInterop.Win32;

/// <summary>
/// The program's icon in the notification area, with the menu that is the way back to everything when the desk is out of sight. If Explorer restarts, Windows
/// tells every program ("TaskbarCreated") and the icon is added again.
/// </summary>
internal sealed class Win32Tray : ITrayIcon
{
    private const uint CallbackMessage = Wm.App + 10;
    private const uint IconId = 1;

    private readonly MessageHost _host;
    private readonly ILog _log;
    private readonly Func<int, PixelBuffer>? _paintIcon;
    private readonly uint _taskbarCreated;
    private nint _icon;
    private bool _visible;
    private string _tooltip = string.Empty;
    private IReadOnlyList<TrayMenuItem> _menu = Array.Empty<TrayMenuItem>();
    private bool _disposed;

    public Win32Tray(MessageHost host, ILog log, Func<int, PixelBuffer>? paintIcon)
    {
        _host = host;
        _log = log;
        _paintIcon = paintIcon;
        _taskbarCreated = User32.RegisterWindowMessageW("TaskbarCreated");
        host.Add(CallbackMessage, OnTray);
        if (_taskbarCreated != 0) host.Add(_taskbarCreated, OnTaskbarCreated);
    }

    public event Action<TrayCommand>? CommandChosen;
    public event Action? Clicked;

    /// <summary>Raised when Explorer has made the taskbar again (after the icon has been added again).</summary>
    public event Action? TaskbarCreated;

    public void Show(string tooltip)
    {
        _tooltip = tooltip;
        _visible = true;
        Add();
    }

    public void Hide()
    {
        if (!_visible) return;
        _visible = false;
        var data = NewData();
        Shell32.Shell_NotifyIconW(Tray.Delete, ref data);
    }

    public void SetTooltip(string tooltip)
    {
        _tooltip = tooltip;
        if (!_visible) return;
        var data = NewData();
        data.UFlags = Tray.FlagTip;
        data.SzTip = Fit(tooltip, 127);
        Shell32.Shell_NotifyIconW(Tray.Modify, ref data);
    }

    public void SetMenu(IReadOnlyList<TrayMenuItem> items) => _menu = items;

    private NOTIFYICONDATAW NewData() => new()
    {
        CbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(),
        HWnd = _host.Handle,
        UId = IconId,
        SzTip = string.Empty,
        SzInfo = string.Empty,
        SzInfoTitle = string.Empty,
    };

    private void Add()
    {
        if (_disposed || _host.Handle == 0) return;
        var data = NewData();
        data.UFlags = Tray.FlagMessage | Tray.FlagIcon | Tray.FlagTip;
        data.UCallbackMessage = CallbackMessage;
        data.HIcon = EnsureIcon();
        data.SzTip = Fit(_tooltip, 127);
        if (!Shell32.Shell_NotifyIconW(Tray.Add, ref data))
        {
            _log.Warn("tray", "add-failed", ("error", Marshal.GetLastWin32Error()));
            return;
        }
        data.UTimeoutOrVersion = Tray.Version4;   // the newer way of reporting clicks (with the place on the screen)
        Shell32.Shell_NotifyIconW(Tray.SetVersion, ref data);
    }

    private static string Fit(string text, int max) => text.Length <= max ? text : text[..max];

    // ------------------------------------------------------------------------------------------------------------------------------- the icon

    private nint EnsureIcon()
    {
        if (_icon != 0) return _icon;
        if (_paintIcon is null) return 0;
        try
        {
            var size = Math.Max(16, User32.GetSystemMetrics(49));   // SM_CXSMICON
            _icon = CreateIcon(_paintIcon(size));
        }
        catch (Exception ex) { _log.Error("tray", "icon-failed", ex); }
        return _icon;
    }

    /// <summary>Makes an icon from a picture. Icons hold colour that is not multiplied by its opacity, so the picture is converted.</summary>
    private static nint CreateIcon(PixelBuffer picture)
    {
        var w = picture.Width;
        var h = picture.Height;
        var info = new BITMAPINFO
        {
            Header = new BITMAPINFOHEADER { BiSize = 40, BiWidth = w, BiHeight = -h, BiPlanes = 1, BiBitCount = 32, BiCompression = 0 },
        };
        var color = Gdi32.CreateDIBSection(0, ref info, 0, out var bits, 0, 0);
        if (color == 0 || bits == 0) return 0;
        var straight = picture.ToStraightRgba();
        var bgra = new byte[w * h * 4];
        for (var i = 0; i < w * h; i++)
        {
            bgra[i * 4 + 0] = straight[i * 4 + 2];
            bgra[i * 4 + 1] = straight[i * 4 + 1];
            bgra[i * 4 + 2] = straight[i * 4 + 0];
            bgra[i * 4 + 3] = straight[i * 4 + 3];
        }
        Marshal.Copy(bgra, 0, bits, bgra.Length);
        var mask = Gdi32.CreateBitmap(w, h, 1, 1, 0);   // all zero: the colour picture's own opacity is used
        var icon = new ICONINFO { FIcon = 1, HbmColor = color, HbmMask = mask };
        var handle = User32.CreateIconIndirect(ref icon);
        Gdi32.DeleteObject(color);
        if (mask != 0) Gdi32.DeleteObject(mask);
        return handle;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- messages

    private bool OnTray(uint message, nuint wParam, nint lParam, out nint result)
    {
        result = 0;
        var notification = (uint)(lParam & 0xFFFF);
        switch (notification)
        {
            case Tray.Select:
            case Tray.KeySelect:
                Clicked?.Invoke();
                break;
            case Wm.ContextMenu:
                // version 4 gives the place of the click in the low and high words of wParam
                var x = (short)(wParam & 0xFFFF);
                var y = (short)((wParam >> 16) & 0xFFFF);
                if (x == 0 && y == 0 && User32.GetCursorPos(out var p)) { x = (short)p.X; y = (short)p.Y; }
                ShowMenu(x, y);
                break;
        }
        return true;
    }

    private void ShowMenu(int x, int y)
    {
        if (_menu.Count == 0) return;
        var menu = User32.CreatePopupMenu();
        if (menu == 0) return;
        try
        {
            var commands = new Dictionary<uint, TrayCommand>();
            uint id = 100;
            foreach (var item in _menu)
            {
                if (item.Separator) { User32.AppendMenuW(menu, Mf.Separator, 0, null); continue; }
                var flags = Mf.String | (item.Checked ? Mf.Checked : 0) | (item.Enabled ? Mf.Enabled : Mf.Grayed);
                User32.AppendMenuW(menu, flags, id, item.Text);
                commands[id++] = item.Command;
            }
            // the menu only goes away when the person clicks elsewhere if the window that owns it is in front
            User32.SetForegroundWindow(_host.Handle);
            var chosen = User32.TrackPopupMenuEx(menu, Tpm.ReturnCmd | Tpm.RightButton | Tpm.BottomAlign | Tpm.LeftAlign, x, y, _host.Handle, 0);
            User32.PostMessageW(_host.Handle, Wm.Null, 0, 0);
            if (chosen != 0 && commands.TryGetValue(chosen, out var command)) CommandChosen?.Invoke(command);
        }
        finally { User32.DestroyMenu(menu); }
    }

    private bool OnTaskbarCreated(uint message, nuint wParam, nint lParam, out nint result)
    {
        result = 0;
        _log.Info("tray", "taskbar-created");
        if (_visible) Add();
        TaskbarCreated?.Invoke();
        return true;
    }

    public void Dispose()
    {
        if (_disposed) return;
        Hide();
        _disposed = true;
        _host.Remove(CallbackMessage);
        if (_taskbarCreated != 0) _host.Remove(_taskbarCreated);
        if (_icon != 0) { User32.DestroyIcon(_icon); _icon = 0; }
    }
}
