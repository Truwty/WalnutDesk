using System.ComponentModel;
using System.Runtime.InteropServices;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Windows;
using WalnutDesk.WindowsInterop.Native;

namespace WalnutDesk.WindowsInterop.Win32;

/// <summary>
/// One window of the desk's own. It is a layered window: its picture (with a soft edge and transparent parts) is handed to Windows whole, and Windows composes
/// it with what is behind it. Where the picture is fully transparent the pointer goes to the window underneath, which is what lets a paper frame lie around a
/// program's window without ever being in the way of it.
/// </summary>
internal sealed unsafe class LayeredOverlay : IOverlay
{
    private const string ClassName = "WalnutDesk.Overlay";

    private static readonly WndProc Proc = Dispatch;
    private static readonly Dictionary<nint, LayeredOverlay> Map = new();
    [ThreadStatic] private static LayeredOverlay? s_creating;
    private static bool s_classRegistered;
    private static readonly nint[] Cursors = new nint[Enum.GetValues<CursorKind>().Length];

    private readonly OverlayRole _role;
    private readonly ILog _log;
    private nint _hwnd;
    private RectI _bounds = new(0, 0, 1, 1);
    private bool _visible;
    private bool _disposed;
    private OverlayInput _input;
    private CursorKind _cursor = CursorKind.Arrow;
    private nint _dc;
    private nint _dib;
    private nint _oldBitmap;
    private nint _bits;
    private int _dibWidth;
    private int _dibHeight;
    private PixelBuffer? _last;
    private bool _tracking;
    private bool _inside;
    private int _buttons;
    private int _lastX, _lastY;
    private char _pendingHigh;
    private RectI _caret = new(0, 0, 0, 20);

    public LayeredOverlay(OverlayRole role, string name, ILog log)
    {
        _role = role;
        Name = name;
        _log = log;
        _input = role switch { OverlayRole.Desk or OverlayRole.Object => OverlayInput.Opaque, OverlayRole.Toast => OverlayInput.None, _ => OverlayInput.Drawn };

        var instance = Kernel32.GetModuleHandleW(null);
        RegisterClass(instance);

        // Only an object opened over everything may take the keyboard. Paper, cards, the desk and toasts never take it from the program the person is using.
        var ex = Ws.ExLayered | Ws.ExToolWindow;
        if (role != OverlayRole.Object) ex |= Ws.ExNoActivate;
        if (_input == OverlayInput.None) ex |= Ws.ExTransparent;

        s_creating = this;
        try { _hwnd = User32.CreateWindowExW(ex, ClassName, name, Ws.Popup, 0, 0, 1, 1, 0, 0, instance, 0); }
        finally { s_creating = null; }
        if (_hwnd == 0) throw new Win32Exception(Marshal.GetLastWin32Error(), $"The window '{name}' could not be created.");
        _dc = Gdi32.CreateCompatibleDC(0);
    }

    private static void RegisterClass(nint instance)
    {
        if (s_classRegistered) return;
        var cls = new WNDCLASSEXW
        {
            CbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
            Style = Cs.DblClks,
            LpfnWndProc = Marshal.GetFunctionPointerForDelegate(Proc),
            HInstance = instance,
            HCursor = User32.LoadCursorW(0, Native.Cursors.Arrow),
            LpszClassName = ClassName,
        };
        if (User32.RegisterClassExW(ref cls) == 0)
        {
            var error = Marshal.GetLastWin32Error();
            if (error != 1410) throw new Win32Exception(error, "The window class of the desk's windows could not be registered.");
        }
        s_classRegistered = true;
    }

    public nint Handle => _hwnd;
    public string Name { get; }
    public RectI Bounds => _bounds;
    public bool IsVisible => _visible && !_disposed;
    public bool IsDisposed => _disposed;

    public event Action<PointerEvent>? Pointer;
    public event Action<KeyEvent>? Key;
    public event Action<string>? Text;
    public event Action<CompositionEvent>? Composition;
    public event Action? FocusLost;
    public event Action? CloseRequested;

    // ------------------------------------------------------------------------------------------------------------------------------- the picture

    public void SetBounds(RectI bounds)
    {
        if (_disposed) return;
        _bounds = new RectI(bounds.X, bounds.Y, Math.Max(1, bounds.Width), Math.Max(1, bounds.Height));
        User32.SetWindowPos(_hwnd, 0, _bounds.X, _bounds.Y, _bounds.Width, _bounds.Height, Swp.NoZOrder | Swp.NoActivate);
    }

    public void Present(PixelBuffer picture)
    {
        if (_disposed || picture.Width <= 0 || picture.Height <= 0) return;
        if (!EnsureBitmap(picture.Width, picture.Height)) return;
        CopyPixels(picture);
        _last = picture;

        var dst = new POINT(_bounds.X, _bounds.Y);
        var size = new SIZE(picture.Width, picture.Height);
        var src = new POINT(0, 0);
        var blend = new BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };   // AC_SRC_OVER, picture has its own alpha (AC_SRC_ALPHA)
        if (!User32.UpdateLayeredWindow(_hwnd, 0, ref dst, ref size, _dc, ref src, 0, ref blend, Ulw.Alpha))
            _log.Warn("overlay", "present-failed", ("name", Name), ("error", Marshal.GetLastWin32Error()));
        _bounds = new RectI(_bounds.X, _bounds.Y, picture.Width, picture.Height);
    }

    private bool EnsureBitmap(int width, int height)
    {
        if (_dib != 0 && _dibWidth == width && _dibHeight == height) return true;
        var info = new BITMAPINFO
        {
            Header = new BITMAPINFOHEADER
            {
                BiSize = (uint)sizeof(BITMAPINFOHEADER),
                BiWidth = width,
                BiHeight = -height,        // a negative height makes the rows run from the top, as the picture's do
                BiPlanes = 1,
                BiBitCount = 32,
                BiCompression = 0,         // BI_RGB
            },
        };
        var bitmap = Gdi32.CreateDIBSection(_dc, ref info, 0, out var bits, 0, 0);
        if (bitmap == 0 || bits == 0)
        {
            _log.Warn("overlay", "bitmap-failed", ("name", Name), ("width", width), ("height", height), ("error", Marshal.GetLastWin32Error()));
            return false;
        }
        var old = Gdi32.SelectObject(_dc, bitmap);
        if (_oldBitmap == 0) _oldBitmap = old;    // the DC's own 1x1 bitmap, put back before the DC is deleted
        if (_dib != 0) Gdi32.DeleteObject(_dib);
        _dib = bitmap;
        _bits = bits;
        _dibWidth = width;
        _dibHeight = height;
        return true;
    }

    private void CopyPixels(PixelBuffer picture)
    {
        var count = (long)picture.Width * picture.Height;
        fixed (uint* source = picture.Pixels)
        {
            var target = (uint*)_bits;
            if (_input != OverlayInput.Opaque)
            {
                Buffer.MemoryCopy(source, target, count * 4, count * 4);
                return;
            }
            // Windows lets the pointer through a pixel whose alpha is 0. An overlay that must catch the pointer everywhere gets alpha 1 (invisible) there.
            for (long i = 0; i < count; i++)
            {
                var v = source[i];
                target[i] = (v >> 24) == 0 ? 0x01000000u : v;
            }
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- state

    public void Show(bool activate = false)
    {
        if (_disposed) return;
        User32.ShowWindow(_hwnd, activate ? Sw.Show : Sw.ShowNa);
        _visible = true;
    }

    public void Hide()
    {
        if (_disposed) return;
        User32.ShowWindow(_hwnd, Sw.Hide);
        _visible = false;
        _inside = false;
    }

    public void SetZ(ZPlacement placement)
    {
        if (_disposed) return;
        var after = ZOrder.InsertAfter(_hwnd, placement);
        if (after is null) return;
        User32.SetWindowPos(_hwnd, after.Value, 0, 0, 0, 0, Swp.NoMove | Swp.NoSize | Swp.NoActivate);
    }

    public void SetInput(OverlayInput mode)
    {
        if (_disposed || mode == _input) return;
        var wasOpaque = _input == OverlayInput.Opaque;
        _input = mode;
        var style = User32.GetWindowLongPtr(_hwnd, Gwl.ExStyle);
        var wanted = mode == OverlayInput.None ? style | (nint)Ws.ExTransparent : style & ~(nint)Ws.ExTransparent;
        if (wanted != style)
        {
            User32.SetWindowLongPtr(_hwnd, Gwl.ExStyle, wanted);
            User32.SetWindowPos(_hwnd, 0, 0, 0, 0, 0, Swp.NoMove | Swp.NoSize | Swp.NoZOrder | Swp.NoActivate | Swp.FrameChanged);
        }
        // the alpha floor of an opaque overlay is part of what was presented, so present it again
        if (wasOpaque != (mode == OverlayInput.Opaque) && _last is not null) Present(_last);
    }

    public void SetCursor(CursorKind cursor)
    {
        _cursor = cursor;
        if (_inside) User32.SetCursor(CursorHandle(cursor));
    }

    public void Focus()
    {
        if (_disposed) return;
        Show(true);
        User32.SetForegroundWindow(_hwnd);
        User32.SetFocus(_hwnd);
    }

    public void SetCaret(RectI caret)
    {
        _caret = caret;
        ApplyImeWindows();
    }

    private static nint CursorHandle(CursorKind kind)
    {
        var index = (int)kind;
        if (Cursors[index] != 0) return Cursors[index];
        var id = kind switch
        {
            CursorKind.Hand => Native.Cursors.Hand,
            CursorKind.Text => Native.Cursors.IBeam,
            CursorKind.Move or CursorKind.Grab or CursorKind.Grabbing => Native.Cursors.SizeAll,
            CursorKind.ResizeNS => Native.Cursors.SizeNs,
            CursorKind.ResizeEW => Native.Cursors.SizeWe,
            CursorKind.ResizeNESW => Native.Cursors.SizeNesw,
            CursorKind.ResizeNWSE => Native.Cursors.SizeNwse,
            _ => Native.Cursors.Arrow,
        };
        return Cursors[index] = User32.LoadCursorW(0, id);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- messages

    private static nint Dispatch(nint hwnd, uint message, nuint wParam, nint lParam)
    {
        if (!Map.TryGetValue(hwnd, out var overlay))
        {
            overlay = s_creating;
            if (overlay is null) return User32.DefWindowProcW(hwnd, message, wParam, lParam);
            overlay._hwnd = hwnd;
            Map[hwnd] = overlay;
        }
        try { return overlay.OnMessage(hwnd, message, wParam, lParam); }
        catch (Exception ex)
        {
            overlay._log.Error("overlay", "message-failed", ex, ("name", overlay.Name), ("message", $"0x{message:X}"));
            return User32.DefWindowProcW(hwnd, message, wParam, lParam);
        }
    }

    private static int X(nint lParam) => (short)(lParam & 0xFFFF);
    private static int Y(nint lParam) => (short)((lParam >> 16) & 0xFFFF);

    private static KeyModifiers Modifiers()
    {
        var m = KeyModifiers.None;
        if ((User32.GetKeyState(Vk.Shift) & 0x8000) != 0) m |= KeyModifiers.Shift;
        if ((User32.GetKeyState(Vk.Control) & 0x8000) != 0) m |= KeyModifiers.Control;
        if ((User32.GetKeyState(Vk.Menu) & 0x8000) != 0) m |= KeyModifiers.Alt;
        if ((User32.GetKeyState(Vk.LWin) & 0x8000) != 0 || (User32.GetKeyState(Vk.RWin) & 0x8000) != 0) m |= KeyModifiers.Windows;
        return m;
    }

    private nint OnMessage(nint hwnd, uint message, nuint wParam, nint lParam)
    {
        switch (message)
        {
            case Wm.MouseMove:
                {
                    _lastX = X(lParam); _lastY = Y(lParam);
                    _inside = true;
                    if (!_tracking)
                    {
                        var track = new TRACKMOUSEEVENT { CbSize = (uint)sizeof(TRACKMOUSEEVENT), DwFlags = 2, HwndTrack = hwnd };   // TME_LEAVE
                        _tracking = User32.TrackMouseEvent(ref track);
                    }
                    Raise(Pointer, new PointerEvent(PointerKind.Move, PointerButton.None, _lastX, _lastY, 0, Modifiers()));
                    return 0;
                }
            case Wm.MouseLeave:
                _tracking = false;
                _inside = false;
                Raise(Pointer, new PointerEvent(PointerKind.Leave, PointerButton.None, _lastX, _lastY, 0, Modifiers()));
                return 0;
            case Wm.LButtonDown: return Button(hwnd, PointerKind.Down, PointerButton.Left, lParam);
            case Wm.RButtonDown: return Button(hwnd, PointerKind.Down, PointerButton.Right, lParam);
            case Wm.MButtonDown: return Button(hwnd, PointerKind.Down, PointerButton.Middle, lParam);
            case Wm.LButtonDblClk: return Button(hwnd, PointerKind.DoubleClick, PointerButton.Left, lParam);
            case Wm.RButtonDblClk: return Button(hwnd, PointerKind.DoubleClick, PointerButton.Right, lParam);
            case Wm.MButtonDblClk: return Button(hwnd, PointerKind.DoubleClick, PointerButton.Middle, lParam);
            case Wm.LButtonUp: return Button(hwnd, PointerKind.Up, PointerButton.Left, lParam);
            case Wm.RButtonUp: return Button(hwnd, PointerKind.Up, PointerButton.Right, lParam);
            case Wm.MButtonUp: return Button(hwnd, PointerKind.Up, PointerButton.Middle, lParam);
            case Wm.MouseWheel:
                {
                    // the position of a wheel message is on the screen, not in the window
                    var p = new POINT(X(lParam), Y(lParam));
                    User32.ScreenToClient(hwnd, ref p);
                    var delta = (short)((wParam >> 16) & 0xFFFF);
                    Raise(Pointer, new PointerEvent(PointerKind.Wheel, PointerButton.None, p.X, p.Y, delta, Modifiers()));
                    return 0;
                }
            case Wm.CaptureChanged:
                // something else took the pointer (the system's own move of a program's window, for example): a press that will never be released here ends now
                if (_buttons != 0 && lParam != hwnd)
                {
                    var open = _buttons;
                    _buttons = 0;
                    foreach (var b in new[] { PointerButton.Left, PointerButton.Right, PointerButton.Middle })
                        if ((open & (1 << (int)b)) != 0) Raise(Pointer, new PointerEvent(PointerKind.Up, b, _lastX, _lastY, 0, Modifiers()));
                }
                return 0;
            case Wm.SetCursor:
                if ((lParam & 0xFFFF) == Ht.Client)
                {
                    User32.SetCursor(CursorHandle(_cursor));
                    return 1;
                }
                break;
            case Wm.MouseActivate:
                return _role == OverlayRole.Object ? Ma.Activate : Ma.NoActivate;
            case Wm.KeyDown:
            case Wm.SysKeyDown:
                Raise(Key, new KeyEvent((int)wParam, true, (lParam & 0x40000000) != 0, Modifiers()));
                return message == Wm.SysKeyDown ? User32.DefWindowProcW(hwnd, message, wParam, lParam) : 0;   // Alt+F4 and Alt+Space stay the system's
            case Wm.KeyUp:
            case Wm.SysKeyUp:
                Raise(Key, new KeyEvent((int)wParam, false, false, Modifiers()));
                return message == Wm.SysKeyUp ? User32.DefWindowProcW(hwnd, message, wParam, lParam) : 0;
            case Wm.Char:
                OnChar((char)wParam);
                return 0;
            case Wm.UniChar:
                if (wParam == 0xFFFF) return 1;                 // UNICODE_NOCHAR: yes, characters outside the basic plane are understood
                if (wParam >= 0x20 && wParam != 0x7F && wParam <= 0x10FFFF && !(wParam is >= 0xD800 and <= 0xDFFF)) Raise(Text, char.ConvertFromUtf32((int)wParam));
                return 1;
            case Wm.ImeSetContext:
                // the program draws the text being composed itself; the input method keeps its candidate list and its mode indicator
                return User32.DefWindowProcW(hwnd, message, wParam, (nint)((uint)lParam & 0x7FFFFFFF));
            case Wm.ImeStartComposition:
                ApplyImeWindows();
                return 0;
            case Wm.ImeComposition:
                OnImeComposition(hwnd, (uint)lParam);
                return 0;
            case Wm.ImeEndComposition:
                Raise(Composition, new CompositionEvent(string.Empty, 0, null, true));
                return 0;
            case Wm.KillFocus:
                _pendingHigh = '\0';
                Raise(FocusLost);
                break;
            case Wm.Close:
                Raise(CloseRequested);
                return 0;                                       // closing the desk's own window is the program's business, not Windows'
            case Wm.EraseBkgnd:
                return 1;
            case Wm.NcDestroy:
                Map.Remove(hwnd);
                break;
        }
        return User32.DefWindowProcW(hwnd, message, wParam, lParam);
    }

    private nint Button(nint hwnd, PointerKind kind, PointerButton button, nint lParam)
    {
        _lastX = X(lParam); _lastY = Y(lParam);
        var bit = 1 << (int)button;
        if (kind == PointerKind.Up)
        {
            _buttons &= ~bit;
            if (_buttons == 0 && User32.GetCapture() == hwnd) User32.ReleaseCapture();
        }
        else
        {
            _buttons |= bit;
            if (User32.GetCapture() != hwnd) User32.SetCapture(hwnd);   // keep the pointer for the whole drag, even outside the window
        }
        Raise(Pointer, new PointerEvent(kind, button, _lastX, _lastY, 0, Modifiers()));
        return 0;
    }

    private void OnChar(char c)
    {
        if (char.IsHighSurrogate(c)) { _pendingHigh = c; return; }
        if (char.IsLowSurrogate(c))
        {
            if (_pendingHigh != '\0') Raise(Text, new string(new[] { _pendingHigh, c }));
            _pendingHigh = '\0';
            return;
        }
        _pendingHigh = '\0';
        if (c < 0x20 || c == 0x7F) return;    // Enter, Tab, Backspace and the Ctrl letters arrive as key events
        Raise(Text, c.ToString());
    }

    private void OnImeComposition(nint hwnd, uint flags)
    {
        var himc = Imm32.ImmGetContext(hwnd);
        if (himc == 0) return;
        try
        {
            string? committed = null;
            var composing = string.Empty;
            var caret = 0;
            if ((flags & Ime.GcsResultStr) != 0) committed = ReadImeString(himc, Ime.GcsResultStr);
            if ((flags & Ime.GcsCompStr) != 0) composing = ReadImeString(himc, Ime.GcsCompStr);
            if ((flags & Ime.GcsCursorPos) != 0) caret = Imm32.ImmGetCompositionStringW(himc, Ime.GcsCursorPos, null, 0);   // for this one the result is the position itself
            Raise(Composition, new CompositionEvent(composing, Math.Clamp(caret, 0, composing.Length), committed, false));
        }
        finally { Imm32.ImmReleaseContext(hwnd, himc); }
    }

    private static string ReadImeString(nint himc, uint kind)
    {
        var bytes = Imm32.ImmGetCompositionStringW(himc, kind, null, 0);
        if (bytes <= 0) return string.Empty;
        var buffer = new char[bytes / 2];
        var got = Imm32.ImmGetCompositionStringW(himc, kind, buffer, (uint)bytes);
        return got <= 0 ? string.Empty : new string(buffer, 0, got / 2);
    }

    /// <summary>Tells the input method where the text is, so that its list of candidates opens beside the text and not on top of it.</summary>
    private void ApplyImeWindows()
    {
        if (_disposed || _hwnd == 0) return;
        var himc = Imm32.ImmGetContext(_hwnd);
        if (himc == 0) return;
        try
        {
            var composition = new COMPOSITIONFORM { DwStyle = Ime.CfsPoint, PtCurrentPos = new POINT(_caret.X, _caret.Y) };
            Imm32.ImmSetCompositionWindow(himc, ref composition);
            var candidate = new CANDIDATEFORM
            {
                DwIndex = 0,
                DwStyle = Ime.CfsExclude,
                PtCurrentPos = new POINT(_caret.X, _caret.Bottom),
                RcArea = new RECT { Left = _caret.X, Top = _caret.Y, Right = _caret.Right, Bottom = _caret.Bottom },
            };
            Imm32.ImmSetCandidateWindow(himc, ref candidate);
        }
        finally { Imm32.ImmReleaseContext(_hwnd, himc); }
    }

    private void Raise<T>(Action<T>? handler, T value)
    {
        if (handler is null) return;
        try { handler(value); }
        catch (Exception ex) { _log.Error("overlay", "handler-failed", ex, ("name", Name)); }
    }

    private void Raise(Action? handler)
    {
        if (handler is null) return;
        try { handler(); }
        catch (Exception ex) { _log.Error("overlay", "handler-failed", ex, ("name", Name)); }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- end

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _visible = false;
        var hwnd = _hwnd;
        if (hwnd != 0)
        {
            if (User32.GetCapture() == hwnd) User32.ReleaseCapture();
            if (User32.IsWindow(hwnd)) User32.DestroyWindow(hwnd);
            Map.Remove(hwnd);
        }
        _hwnd = 0;
        if (_dc != 0)
        {
            if (_oldBitmap != 0) Gdi32.SelectObject(_dc, _oldBitmap);
            Gdi32.DeleteDC(_dc);
            _dc = 0;
        }
        if (_dib != 0) { Gdi32.DeleteObject(_dib); _dib = 0; }
        _bits = 0;
        _last = null;
    }
}

/// <summary>Makes the desk's own windows.</summary>
internal sealed class Win32OverlayFactory(ILog log) : IOverlayFactory
{
    public IOverlay Create(OverlayRole role, string name) => new LayeredOverlay(role, name, log);
}
