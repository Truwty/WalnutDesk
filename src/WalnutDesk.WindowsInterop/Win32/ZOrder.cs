using WalnutDesk.Core.Windows;
using WalnutDesk.WindowsInterop.Native;

namespace WalnutDesk.WindowsInterop.Win32;

/// <summary>
/// Stacking order. Windows stacks top-level windows in one list, topmost first. <c>SetWindowPos(window, X)</c> puts the window directly <em>below</em> X, so
/// "directly above Y" means "directly below the window that is now above Y".
/// </summary>
internal static class ZOrder
{
    private static readonly char[] Buffer = new char[256];

    public static string ClassOf(nint hwnd)
    {
        var n = User32.GetClassNameW(hwnd, Buffer, Buffer.Length);
        return n > 0 ? new string(Buffer, 0, n) : string.Empty;
    }

    public static bool IsTopMost(nint hwnd) => hwnd != 0 && (User32.GetWindowLongPtr(hwnd, Gwl.ExStyle) & (nint)Ws.ExTopMost) != 0;

    private static bool IsDesktopClass(nint hwnd)
    {
        var c = ClassOf(hwnd);
        return c is "Progman" or "WorkerW";
    }

    /// <summary>
    /// The highest window that belongs to the desktop itself: Progman, and any desktop window (WorkerW) stacked directly on it. Everything the desk draws goes
    /// above this and below every program's window. When "show desktop" raises the icons' window above the programs' windows, it is not directly on Progman and
    /// is left out: the person is then looking at Windows' own desktop, and that is as it should be.
    /// </summary>
    public static nint DesktopTop()
    {
        var top = User32.FindWindowW("Progman", null);
        if (top == 0) return 0;
        for (var guard = 0; guard < 8; guard++)
        {
            var above = User32.GetWindow(top, Gw.HwndPrev);
            if (above != 0 && IsDesktopClass(above)) top = above;
            else break;
        }
        return top;
    }

    /// <summary>
    /// The value for SetWindowPos's insert-after argument that puts <paramref name="self"/> where <paramref name="placement"/> asks, or null when it is there
    /// already (asking Windows to put a window behind itself is an error).
    /// </summary>
    public static nint? InsertAfter(nint self, ZPlacement placement)
    {
        switch (placement.Mode)
        {
            case ZMode.Top:
                return Hwnd.TopMost;
            case ZMode.Below:
                if (placement.Reference == 0 || placement.Reference == self || !User32.IsWindow(placement.Reference)) return null;
                return placement.Reference;
            case ZMode.Above:
                return DirectlyAbove(self, placement.Reference);
            case ZMode.Bottom:
            default:
                var d = DesktopTop();
                return d == 0 ? Hwnd.Bottom : DirectlyAbove(self, d);
        }
    }

    private static nint? DirectlyAbove(nint self, nint x)
    {
        if (x == 0 || x == self || !User32.IsWindow(x)) return null;
        var prev = User32.GetWindow(x, Gw.HwndPrev);
        if (prev != 0 && prev == self) return null;   // already directly above x
        if (prev == 0) return IsTopMost(x) ? Hwnd.TopMost : Hwnd.Top;
        // the window above x can be the lowest topmost window; going behind it would make this one topmost too
        if (!IsTopMost(x) && IsTopMost(prev)) return Hwnd.NoTopMost;
        return prev;
    }
}
