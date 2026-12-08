using System.Runtime.InteropServices;

namespace WalnutDesk.WindowsInterop.Native;

// More Windows declarations, grouped with what uses them: the message loop, the timer it waits on, device control, and a few values.

internal static partial class User32
{
    private const string Dll2 = "user32.dll";

    [DllImport(Dll2, SetLastError = true)]
    public static extern uint MsgWaitForMultipleObjectsEx(uint count, nint[]? handles, uint milliseconds, uint wakeMask, uint flags);

    [DllImport(Dll2, SetLastError = true)] public static extern bool SetProcessDpiAwarenessContext(nint value);
    [DllImport(Dll2)] public static extern nint GetDesktopWindow();
    [DllImport(Dll2)] public static extern bool BringWindowToTop(nint hwnd);
    [DllImport(Dll2)] public static extern bool ScreenToClient(nint hwnd, ref POINT point);
}

internal static partial class Kernel32
{
    private const string Dll2 = "kernel32.dll";

    [DllImport(Dll2, CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern nint CreateWaitableTimerExW(nint attributes, string? name, uint flags, uint access);

    [DllImport(Dll2, SetLastError = true)]
    public static extern bool SetWaitableTimer(nint timer, ref long dueTime, int period, nint completion, nint argument, bool resume);

    [DllImport(Dll2, SetLastError = true)] public static extern bool CancelWaitableTimer(nint timer);

    [DllImport(Dll2, CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern nint CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [DllImport(Dll2, SetLastError = true)]
    public static extern unsafe bool DeviceIoControl(nint device, uint code, void* inBuffer, uint inSize, void* outBuffer, uint outSize, out uint returned, nint overlapped);

    // the console a windowed program was started from (to answer --help and --version where the person typed them)
    [DllImport(Dll2, SetLastError = true)] public static extern nint GetStdHandle(int which);
    [DllImport(Dll2, SetLastError = true)] public static extern bool AttachConsole(uint processId);
    [DllImport(Dll2)] public static extern bool GetConsoleMode(nint handle, out uint mode);
    [DllImport(Dll2, CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool WriteConsoleW(nint handle, string text, uint length, out uint written, nint reserved);
    [DllImport(Dll2, SetLastError = true)] public static extern bool WriteFile(nint handle, byte[] buffer, uint count, out uint written, nint overlapped);

    public const int StdOutputHandle = -11, StdErrorHandle = -12;
    public const uint AttachParentProcess = 0xFFFFFFFF;

    public const uint CreateWaitableTimerHighResolution = 0x00000002;
    public const uint TimerAllAccess = 0x1F0003;
    public const uint GenericRead = 0x80000000, GenericWrite = 0x40000000;
    public const uint FileShareRead = 1, FileShareWrite = 2, OpenExisting = 3;
    public static readonly nint InvalidHandleValue = -1;
}

internal static class Qs
{
    public const uint AllInput = 0x04FF;
    public const uint MwmoInputAvailable = 0x0004;
    public const uint Infinite = 0xFFFFFFFF;
    public const uint WaitTimeout = 258;
    public const uint WaitFailed = 0xFFFFFFFF;
}

internal static class Pm
{
    public const uint Remove = 1, NoRemove = 0;
}

internal static class Sc
{
    public const uint Minimize = 0xF020, Maximize = 0xF030, Restore = 0xF120, Close = 0xF060;
    public const uint MoveMask = 0xFFF0;
}

internal static class Ht
{
    public const int Client = 1, Caption = 2, Transparent = -1;
}

internal static class Vk
{
    public const int Shift = 0x10, Control = 0x11, Menu = 0x12, LWin = 0x5B, RWin = 0x5C, Return = 0x0D, Escape = 0x1B, Tab = 0x09;
}

internal static class DpiContext
{
    /// <summary>DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 is the handle value -4.</summary>
    public static readonly nint PerMonitorV2 = -4;
}

internal static class Ma
{
    public const int Activate = 1, ActivateAndEat = 2, NoActivate = 3, NoActivateAndEat = 4;
}

internal static class Mk
{
    public const uint LButton = 0x0001, RButton = 0x0002, Shift = 0x0004, Control = 0x0008, MButton = 0x0010;
}

internal static class Cs
{
    public const uint DblClks = 0x0008, DropShadow = 0x00020000;
}

internal static partial class Wm
{
    public const uint SysCommand = 0x0112, MouseFirst = 0x0200, EraseBkgnd = 0x0014, Quit = 0x0012;
    public const uint ImeChar = 0x0286, ImeRequest = 0x0288;
    public const uint PowerStatusChanged = 0x000A;     // wParam of WM_POWERBROADCAST
}

internal static class Ioctl
{
    public const uint VideoQuerySupportedBrightness = 0x230494, VideoQueryDisplayBrightness = 0x230498, VideoSetDisplayBrightness = 0x23049C;
}

internal static class Ewx
{
    public const uint Logoff = 0, Shutdown = 1, Reboot = 2, PowerOff = 8;
    public const uint ReasonPlannedOther = 0x80000000;
}

[StructLayout(LayoutKind.Sequential)]
internal struct DISPLAY_BRIGHTNESS
{
    public byte DisplayPolicy;
    public byte AcBrightness;
    public byte DcBrightness;
}
