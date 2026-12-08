using System.Runtime.InteropServices;

namespace WalnutDesk.WindowsInterop.Native;

// Every declaration here was written from the Windows SDK headers. The sizes and the places of the fields were worked out from the headers by hand and are checked by
// tests/WalnutDesk.WindowsInterop.Tests/NativeLayoutTests.cs; they have not been compiled against the real SDK, which was not available where this was written.

// ==================================================================================================================== plain structures

[StructLayout(LayoutKind.Sequential)]
internal struct POINT
{
    public int X;
    public int Y;
    public POINT(int x, int y) { X = x; Y = y; }
}

[StructLayout(LayoutKind.Sequential)]
internal struct SIZE
{
    public int Cx;
    public int Cy;
    public SIZE(int cx, int cy) { Cx = cx; Cy = cy; }
}

[StructLayout(LayoutKind.Sequential)]
internal struct RECT
{
    public int Left;
    public int Top;
    public int Right;
    public int Bottom;
    public readonly int Width => Right - Left;
    public readonly int Height => Bottom - Top;
}

[StructLayout(LayoutKind.Sequential)]
internal struct MSG
{
    public nint Hwnd;
    public uint Message;
    public nuint WParam;
    public nint LParam;
    public uint Time;
    public POINT Pt;
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
internal struct WNDCLASSEXW
{
    public uint CbSize;
    public uint Style;
    public nint LpfnWndProc;
    public int CbClsExtra;
    public int CbWndExtra;
    public nint HInstance;
    public nint HIcon;
    public nint HCursor;
    public nint HbrBackground;
    [MarshalAs(UnmanagedType.LPWStr)] public string? LpszMenuName;
    [MarshalAs(UnmanagedType.LPWStr)] public string LpszClassName;
    public nint HIconSm;
}

[StructLayout(LayoutKind.Sequential)]
internal struct BLENDFUNCTION
{
    public byte BlendOp;
    public byte BlendFlags;
    public byte SourceConstantAlpha;
    public byte AlphaFormat;
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct UPDATELAYEREDWINDOWINFO
{
    public uint CbSize;
    public nint HdcDst;
    public POINT* PptDst;
    public SIZE* Psize;
    public nint HdcSrc;
    public POINT* PptSrc;
    public uint CrKey;
    public BLENDFUNCTION* Pblend;
    public uint DwFlags;
    public RECT* PrcDirty;
}

[StructLayout(LayoutKind.Sequential)]
internal struct BITMAPINFOHEADER
{
    public uint BiSize;
    public int BiWidth;
    public int BiHeight;
    public ushort BiPlanes;
    public ushort BiBitCount;
    public uint BiCompression;
    public uint BiSizeImage;
    public int BiXPelsPerMeter;
    public int BiYPelsPerMeter;
    public uint BiClrUsed;
    public uint BiClrImportant;
}

[StructLayout(LayoutKind.Sequential)]
internal struct BITMAPINFO
{
    public BITMAPINFOHEADER Header;
    public uint Colors;
}

[StructLayout(LayoutKind.Sequential)]
internal struct BITMAP
{
    public int BmType;
    public int BmWidth;
    public int BmHeight;
    public int BmWidthBytes;
    public ushort BmPlanes;
    public ushort BmBitsPixel;
    public nint BmBits;
}

[StructLayout(LayoutKind.Sequential)]
internal struct ICONINFO
{
    public int FIcon;
    public uint XHotspot;
    public uint YHotspot;
    public nint HbmMask;
    public nint HbmColor;
}

[StructLayout(LayoutKind.Sequential)]
internal struct WINDOWPLACEMENT
{
    public uint Length;
    public uint Flags;
    public uint ShowCmd;
    public POINT PtMinPosition;
    public POINT PtMaxPosition;
    public RECT RcNormalPosition;
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
internal struct MONITORINFOEXW
{
    public uint CbSize;
    public RECT RcMonitor;
    public RECT RcWork;
    public uint DwFlags;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string SzDevice;
}

[StructLayout(LayoutKind.Sequential)]
internal struct TRACKMOUSEEVENT
{
    public uint CbSize;
    public uint DwFlags;
    public nint HwndTrack;
    public uint DwHoverTime;
}

[StructLayout(LayoutKind.Sequential)]
internal struct HIGHCONTRASTW
{
    public uint CbSize;
    public uint DwFlags;
    public nint LpszDefaultScheme;
}

[StructLayout(LayoutKind.Sequential)]
internal struct SYSTEM_POWER_STATUS
{
    public byte AcLineStatus;
    public byte BatteryFlag;
    public byte BatteryLifePercent;
    public byte SystemStatusFlag;
    public uint BatteryLifeTime;
    public uint BatteryFullLifeTime;
}

[StructLayout(LayoutKind.Sequential)]
internal struct MEMORYSTATUSEX
{
    public uint DwLength;
    public uint DwMemoryLoad;
    public ulong UllTotalPhys;
    public ulong UllAvailPhys;
    public ulong UllTotalPageFile;
    public ulong UllAvailPageFile;
    public ulong UllTotalVirtual;
    public ulong UllAvailVirtual;
    public ulong UllAvailExtendedVirtual;
}

[StructLayout(LayoutKind.Sequential)]
internal struct FILETIME
{
    public uint Low;
    public uint High;
    public readonly ulong Value => ((ulong)High << 32) | Low;
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
internal struct NOTIFYICONDATAW
{
    public uint CbSize;
    public nint HWnd;
    public uint UId;
    public uint UFlags;
    public uint UCallbackMessage;
    public nint HIcon;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string SzTip;
    public uint DwState;
    public uint DwStateMask;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string SzInfo;
    public uint UTimeoutOrVersion;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string SzInfoTitle;
    public uint DwInfoFlags;
    public Guid GuidItem;
    public nint HBalloonIcon;
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
internal struct SHELLEXECUTEINFOW
{
    public uint CbSize;
    public uint FMask;
    public nint Hwnd;
    [MarshalAs(UnmanagedType.LPWStr)] public string? LpVerb;
    [MarshalAs(UnmanagedType.LPWStr)] public string? LpFile;
    [MarshalAs(UnmanagedType.LPWStr)] public string? LpParameters;
    [MarshalAs(UnmanagedType.LPWStr)] public string? LpDirectory;
    public int NShow;
    public nint HInstApp;
    public nint LpIDList;
    [MarshalAs(UnmanagedType.LPWStr)] public string? LpClass;
    public nint HkeyClass;
    public uint DwHotKey;
    public nint HIconOrMonitor;
    public nint HProcess;
}

[StructLayout(LayoutKind.Sequential)]
internal struct LUID
{
    public uint LowPart;
    public int HighPart;
}

[StructLayout(LayoutKind.Sequential)]
internal struct TOKEN_PRIVILEGES
{
    public uint PrivilegeCount;
    public LUID Luid;
    public uint Attributes;
}

[StructLayout(LayoutKind.Sequential)]
internal struct TOKEN_ELEVATION
{
    public uint TokenIsElevated;
}

[StructLayout(LayoutKind.Sequential)]
internal struct COMPOSITIONFORM
{
    public uint DwStyle;
    public POINT PtCurrentPos;
    public RECT RcArea;
}

[StructLayout(LayoutKind.Sequential)]
internal struct CANDIDATEFORM
{
    public uint DwIndex;
    public uint DwStyle;
    public POINT PtCurrentPos;
    public RECT RcArea;
}

[StructLayout(LayoutKind.Sequential)]
internal struct BLUETOOTH_FIND_RADIO_PARAMS
{
    public uint DwSize;
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
internal struct PHYSICAL_MONITOR
{
    public nint HPhysicalMonitor;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string SzPhysicalMonitorDescription;
}

// ==================================================================================================================== delegates

internal delegate nint WndProc(nint hwnd, uint msg, nuint wParam, nint lParam);
internal delegate bool EnumWindowsProc(nint hwnd, nint lParam);
internal delegate bool MonitorEnumProc(nint monitor, nint hdc, ref RECT rect, nint lParam);
internal delegate void WinEventProc(nint hook, uint eventType, nint hwnd, int idObject, int idChild, uint eventThread, uint eventTime);

// ==================================================================================================================== constants

internal static partial class Wm
{
    public const uint Null = 0x0000, Destroy = 0x0002, Move = 0x0003, Size = 0x0005, Activate = 0x0006, SetFocus = 0x0007, KillFocus = 0x0008, Close = 0x0010;
    public const uint QueryEndSession = 0x0011, EndSession = 0x0016, ShowWindow = 0x0018, SettingChange = 0x001A, SetCursor = 0x0020, MouseActivate = 0x0021;
    public const uint GetMinMaxInfo = 0x0024, GetObject = 0x003D, WindowPosChanging = 0x0046, InputLangChange = 0x0051;
    public const uint ContextMenu = 0x007B, DisplayChange = 0x007E, NcCreate = 0x0081, NcDestroy = 0x0082, NcHitTest = 0x0084, NcLButtonDown = 0x00A1;
    public const uint KeyDown = 0x0100, KeyUp = 0x0101, Char = 0x0102, SysKeyDown = 0x0104, SysKeyUp = 0x0105, SysChar = 0x0106, UniChar = 0x0109;
    public const uint ImeStartComposition = 0x010D, ImeEndComposition = 0x010E, ImeComposition = 0x010F, Timer = 0x0113;
    public const uint MouseMove = 0x0200, LButtonDown = 0x0201, LButtonUp = 0x0202, LButtonDblClk = 0x0203, RButtonDown = 0x0204, RButtonUp = 0x0205, RButtonDblClk = 0x0206;
    public const uint MButtonDown = 0x0207, MButtonUp = 0x0208, MButtonDblClk = 0x0209, MouseWheel = 0x020A, MouseHWheel = 0x020E;
    public const uint CaptureChanged = 0x0215, PowerBroadcast = 0x0218, ImeSetContext = 0x0281, ImeNotify = 0x0282, WtsSessionChange = 0x02B1, MouseLeave = 0x02A3;
    public const uint DpiChanged = 0x02E0, ThemeChanged = 0x031A, Hotkey = 0x0312, DwmCompositionChanged = 0x031E;
    public const uint User = 0x0400, App = 0x8000;
}

internal static class Ws
{
    public const uint Popup = 0x80000000, Visible = 0x10000000, Child = 0x40000000, Disabled = 0x08000000, Caption = 0x00C00000, Border = 0x00800000,
        DlgFrame = 0x00400000, SysMenu = 0x00080000, ThickFrame = 0x00040000, MinimizeBox = 0x00020000, MaximizeBox = 0x00010000, Minimize = 0x20000000, Maximize = 0x01000000;
    public const uint ExTopMost = 0x00000008, ExTransparent = 0x00000020, ExToolWindow = 0x00000080, ExAppWindow = 0x00040000, ExLayered = 0x00080000, ExNoActivate = 0x08000000;
}

internal static class Swp
{
    public const uint NoSize = 0x0001, NoMove = 0x0002, NoZOrder = 0x0004, NoRedraw = 0x0008, NoActivate = 0x0010, FrameChanged = 0x0020, ShowWindow = 0x0040,
        HideWindow = 0x0080, NoOwnerZOrder = 0x0200, NoSendChanging = 0x0400, AsyncWindowPos = 0x4000;
}

internal static class Sw
{
    public const int Hide = 0, ShowNormal = 1, ShowMinimized = 2, ShowMaximized = 3, ShowNoActivate = 4, Show = 5, Minimize = 6, ShowMinNoActive = 7, ShowNa = 8, Restore = 9;
}

internal static class Hwnd
{
    public static readonly nint Top = 0;
    public static readonly nint Bottom = 1;
    public static readonly nint TopMost = -1;
    public static readonly nint NoTopMost = -2;
    public static readonly nint Message = -3;
}

internal static class Gw
{
    public const uint HwndFirst = 0, HwndLast = 1, HwndNext = 2, HwndPrev = 3, Owner = 4, Child = 5;
    public const uint GaParent = 1, GaRoot = 2, GaRootOwner = 3;
}

internal static class Gwl
{
    public const int Style = -16, ExStyle = -20;
}

internal static class WinEvent
{
    public const uint SystemForeground = 0x0003, SystemMoveSizeStart = 0x000A, SystemMoveSizeEnd = 0x000B, SystemMinimizeStart = 0x0016, SystemMinimizeEnd = 0x0017;
    public const uint ObjectCreate = 0x8000, ObjectDestroy = 0x8001, ObjectShow = 0x8002, ObjectHide = 0x8003, ObjectReorder = 0x8004, ObjectFocus = 0x8005;
    public const uint ObjectLocationChange = 0x800B, ObjectNameChange = 0x800C, ObjectCloaked = 0x8017, ObjectUncloaked = 0x8018;
    public const uint OutOfContext = 0x0000, SkipOwnProcess = 0x0002;
    public const int ObjIdWindow = 0;
}

internal static class Dwm
{
    public const uint ExtendedFrameBounds = 9, Cloaked = 14;
}

internal static class Ulw
{
    public const uint ColorKey = 1, Alpha = 2, Opaque = 4, Effect = 8;
}

internal static class Tray
{
    public const uint Add = 0, Modify = 1, Delete = 2, SetVersion = 4;
    public const uint FlagMessage = 1, FlagIcon = 2, FlagTip = 4, FlagState = 8, FlagInfo = 0x10, FlagGuid = 0x20, FlagShowTip = 0x80;
    public const uint Version4 = 4;
    public const uint Select = 0x400, KeySelect = 0x401;
}

internal static class Tpm
{
    public const uint LeftAlign = 0, BottomAlign = 0x20, RightButton = 2, ReturnCmd = 0x100, NoNotify = 0x80;
}

internal static class Mf
{
    public const uint String = 0, Separator = 0x800, Grayed = 1, Checked = 8, Disabled = 2, Enabled = 0;
}

internal static class Cursors
{
    public const int Arrow = 32512, IBeam = 32513, Wait = 32514, Cross = 32515, SizeNwse = 32642, SizeNesw = 32643, SizeWe = 32644, SizeNs = 32645, SizeAll = 32646, Hand = 32649;
}

internal static class Spi
{
    public const uint GetHighContrast = 0x0042, GetClientAreaAnimation = 0x1042, GetWorkArea = 0x0030;
    public const uint HighContrastOn = 1;
}

internal static class Ime
{
    public const uint GcsCompStr = 0x0008, GcsCursorPos = 0x0080, GcsResultStr = 0x0800, CfsPoint = 2, CfsForcePosition = 0x20, CfsExclude = 0x80, CfsCandidatePos = 0x40;
}

internal static class Mb
{
    public const uint Ok = 0, OkCancel = 1, YesNo = 4, IconError = 0x10, IconQuestion = 0x20, IconWarning = 0x30, IconInformation = 0x40, DefButton2 = 0x100,
        SetForeground = 0x10000, TopMost = 0x40000;
    public const int IdOk = 1, IdYes = 6;
}

internal static class Mod
{
    public const uint Alt = 1, Control = 2, Shift = 4, Win = 8, NoRepeat = 0x4000;
}

internal static class ErrorCodes
{
    public const int Success = 0, AccessDenied = 5, InvalidWindowHandle = 1400, HotkeyAlreadyRegistered = 1409, NotAllAssigned = 1300;
}

internal static class Wts
{
    public const uint ConsoleConnect = 1, ConsoleDisconnect = 2, RemoteConnect = 3, RemoteDisconnect = 4, SessionLogon = 5, SessionLogoff = 6, SessionLock = 7, SessionUnlock = 8;
    public const uint NotifyForThisSession = 0;
}

internal static class Pbt
{
    public const uint ApmSuspend = 0x0004, ApmResumeSuspend = 0x0007, ApmResumeAutomatic = 0x0012;
}

// ==================================================================================================================== functions

internal static partial class User32
{
    private const string Dll = "user32.dll";

    [DllImport(Dll, CharSet = CharSet.Unicode, SetLastError = true)] public static extern ushort RegisterClassExW(ref WNDCLASSEXW cls);
    [DllImport(Dll, CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern nint CreateWindowExW(uint exStyle, string className, string? windowName, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);
    [DllImport(Dll, SetLastError = true)] public static extern bool DestroyWindow(nint hwnd);
    [DllImport(Dll)] public static extern nint DefWindowProcW(nint hwnd, uint msg, nuint wParam, nint lParam);
    [DllImport(Dll, SetLastError = true)] public static extern bool PostMessageW(nint hwnd, uint msg, nuint wParam, nint lParam);
    [DllImport(Dll)] public static extern bool PeekMessageW(out MSG msg, nint hwnd, uint min, uint max, uint remove);
    [DllImport(Dll)] public static extern bool TranslateMessage(ref MSG msg);
    [DllImport(Dll)] public static extern nint DispatchMessageW(ref MSG msg);
    [DllImport(Dll)] public static extern void PostQuitMessage(int exitCode);

    [DllImport(Dll, SetLastError = true)] public static extern bool SetWindowPos(nint hwnd, nint insertAfter, int x, int y, int cx, int cy, uint flags);
    [DllImport(Dll, SetLastError = true)] public static extern bool GetWindowRect(nint hwnd, out RECT rect);
    [DllImport(Dll)] public static extern bool ShowWindow(nint hwnd, int cmd);
    [DllImport(Dll)] public static extern bool ShowWindowAsync(nint hwnd, int cmd);
    [DllImport(Dll)] public static extern bool IsWindow(nint hwnd);
    [DllImport(Dll)] public static extern bool IsWindowVisible(nint hwnd);
    [DllImport(Dll)] public static extern bool IsIconic(nint hwnd);
    [DllImport(Dll)] public static extern bool IsZoomed(nint hwnd);
    [DllImport(Dll, EntryPoint = "GetWindowLongPtrW", SetLastError = true)] public static extern nint GetWindowLongPtr(nint hwnd, int index);
    [DllImport(Dll, EntryPoint = "SetWindowLongPtrW", SetLastError = true)] public static extern nint SetWindowLongPtr(nint hwnd, int index, nint value);
    [DllImport(Dll, CharSet = CharSet.Unicode, SetLastError = true)] public static extern int GetWindowTextW(nint hwnd, [Out] char[] text, int max);
    [DllImport(Dll, CharSet = CharSet.Unicode, SetLastError = true)] public static extern int GetClassNameW(nint hwnd, [Out] char[] name, int max);
    [DllImport(Dll, SetLastError = true)] public static extern uint GetWindowThreadProcessId(nint hwnd, out uint processId);
    [DllImport(Dll)] public static extern nint GetWindow(nint hwnd, uint cmd);
    [DllImport(Dll)] public static extern nint GetAncestor(nint hwnd, uint flags);
    [DllImport(Dll)] public static extern nint GetForegroundWindow();
    [DllImport(Dll)] public static extern bool SetForegroundWindow(nint hwnd);
    [DllImport(Dll)] public static extern nint SetFocus(nint hwnd);
    [DllImport(Dll, SetLastError = true)] public static extern bool GetWindowPlacement(nint hwnd, ref WINDOWPLACEMENT placement);
    [DllImport(Dll)] public static extern bool EnumWindows(EnumWindowsProc proc, nint lParam);
    [DllImport(Dll, CharSet = CharSet.Unicode)] public static extern nint FindWindowW(string? className, string? windowName);
    [DllImport(Dll)] public static extern bool EnumDisplayMonitors(nint hdc, nint clip, MonitorEnumProc proc, nint lParam);
    [DllImport(Dll, CharSet = CharSet.Unicode)] public static extern bool GetMonitorInfoW(nint monitor, ref MONITORINFOEXW info);
    [DllImport(Dll)] public static extern nint MonitorFromWindow(nint hwnd, uint flags);
    [DllImport(Dll)] public static extern nint MonitorFromPoint(POINT pt, uint flags);
    [DllImport(Dll)] public static extern uint GetDpiForWindow(nint hwnd);
    [DllImport(Dll)] public static extern int GetSystemMetrics(int index);

    [DllImport(Dll)] public static extern nint SetWinEventHook(uint eventMin, uint eventMax, nint module, WinEventProc proc, uint processId, uint threadId, uint flags);
    [DllImport(Dll)] public static extern bool UnhookWinEvent(nint hook);

    [DllImport(Dll, SetLastError = true)] public static extern bool UpdateLayeredWindow(nint hwnd, nint hdcDst, ref POINT dst, ref SIZE size, nint hdcSrc, ref POINT src, uint key, ref BLENDFUNCTION blend, uint flags);

    [DllImport(Dll)] public static extern nint GetDC(nint hwnd);
    [DllImport(Dll)] public static extern int ReleaseDC(nint hwnd, nint hdc);
    [DllImport(Dll)] public static extern bool GetCursorPos(out POINT pt);
    [DllImport(Dll)] public static extern nint SetCursor(nint cursor);
    [DllImport(Dll)] public static extern nint LoadCursorW(nint instance, nint name);
    [DllImport(Dll)] public static extern nint SetCapture(nint hwnd);
    [DllImport(Dll)] public static extern bool ReleaseCapture();
    [DllImport(Dll)] public static extern nint GetCapture();
    [DllImport(Dll, SetLastError = true)] public static extern bool TrackMouseEvent(ref TRACKMOUSEEVENT track);
    [DllImport(Dll)] public static extern short GetKeyState(int key);
    [DllImport(Dll, SetLastError = true)] public static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint vk);
    [DllImport(Dll, SetLastError = true)] public static extern bool UnregisterHotKey(nint hwnd, int id);
    [DllImport(Dll)] public static extern nuint SetTimer(nint hwnd, nuint id, uint elapse, nint proc);
    [DllImport(Dll)] public static extern bool KillTimer(nint hwnd, nuint id);
    [DllImport(Dll, CharSet = CharSet.Unicode, SetLastError = true)] public static extern uint RegisterWindowMessageW(string message);
    [DllImport(Dll, SetLastError = true)] public static extern bool SystemParametersInfoW(uint action, uint param, ref int value, uint winIni);
    [DllImport(Dll, SetLastError = true)] public static extern bool SystemParametersInfoW(uint action, uint param, ref HIGHCONTRASTW value, uint winIni);
    [DllImport(Dll, SetLastError = true)] public static extern bool SystemParametersInfoW(uint action, uint param, out RECT value, uint winIni);

    [DllImport(Dll, SetLastError = true)] public static extern bool OpenClipboard(nint owner);
    [DllImport(Dll, SetLastError = true)] public static extern bool CloseClipboard();
    [DllImport(Dll, SetLastError = true)] public static extern bool EmptyClipboard();
    [DllImport(Dll, SetLastError = true)] public static extern nint GetClipboardData(uint format);
    [DllImport(Dll, SetLastError = true)] public static extern nint SetClipboardData(uint format, nint handle);
    [DllImport(Dll)] public static extern bool IsClipboardFormatAvailable(uint format);

    [DllImport(Dll, SetLastError = true)] public static extern nint CreatePopupMenu();
    [DllImport(Dll, CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool AppendMenuW(nint menu, uint flags, nuint id, string? text);
    [DllImport(Dll, SetLastError = true)] public static extern bool DestroyMenu(nint menu);
    [DllImport(Dll, SetLastError = true)] public static extern uint TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint hwnd, nint tpm);

    [DllImport(Dll, CharSet = CharSet.Unicode, SetLastError = true)] public static extern int MessageBoxW(nint hwnd, string text, string caption, uint type);
    [DllImport(Dll, SetLastError = true)] public static extern bool ExitWindowsEx(uint flags, uint reason);
    [DllImport(Dll, SetLastError = true)] public static extern bool LockWorkStation();
    [DllImport(Dll, SetLastError = true)] public static extern nint CreateIconIndirect(ref ICONINFO info);
    [DllImport(Dll, SetLastError = true)] public static extern bool DestroyIcon(nint icon);
}

internal static class Gdi32
{
    private const string Dll = "gdi32.dll";

    [DllImport(Dll, SetLastError = true)] public static extern nint CreateCompatibleDC(nint hdc);
    [DllImport(Dll)] public static extern bool DeleteDC(nint hdc);
    [DllImport(Dll, SetLastError = true)] public static extern nint CreateDIBSection(nint hdc, ref BITMAPINFO info, uint usage, out nint bits, nint section, uint offset);
    [DllImport(Dll)] public static extern nint SelectObject(nint hdc, nint obj);
    [DllImport(Dll)] public static extern bool DeleteObject(nint obj);
    [DllImport(Dll)] public static extern int GetObjectW(nint obj, int count, out BITMAP bitmap);
    [DllImport(Dll)] public static extern int GetDIBits(nint hdc, nint bitmap, uint start, uint lines, nint bits, ref BITMAPINFO info, uint usage);
    [DllImport(Dll)] public static extern nint CreateBitmap(int width, int height, uint planes, uint bitsPerPixel, nint bits);
}

internal static class DwmApi
{
    private const string Dll = "dwmapi.dll";

    [DllImport(Dll)] public static extern int DwmGetWindowAttribute(nint hwnd, uint attribute, out RECT value, int size);
    [DllImport(Dll)] public static extern int DwmGetWindowAttribute(nint hwnd, uint attribute, out int value, int size);
}

internal static class ShCore
{
    [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(nint monitor, int type, out uint dpiX, out uint dpiY);
}

internal static partial class Kernel32
{
    private const string Dll = "kernel32.dll";

    [DllImport(Dll)] public static extern uint GetCurrentProcessId();
    [DllImport(Dll)] public static extern uint GetCurrentThreadId();
    [DllImport(Dll, CharSet = CharSet.Unicode, SetLastError = true)] public static extern nint GetModuleHandleW(string? name);
    [DllImport(Dll, SetLastError = true)] public static extern nint OpenProcess(uint access, bool inherit, uint processId);
    [DllImport(Dll)] public static extern bool CloseHandle(nint handle);
    [DllImport(Dll, CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool QueryFullProcessImageNameW(nint process, uint flags, [Out] char[] name, ref uint size);
    [DllImport(Dll, SetLastError = true)] public static extern bool GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user);
    [DllImport(Dll, SetLastError = true)] public static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX status);
    [DllImport(Dll, SetLastError = true)] public static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);
    [DllImport(Dll, SetLastError = true)] public static extern nint GlobalAlloc(uint flags, nuint bytes);
    [DllImport(Dll, SetLastError = true)] public static extern nint GlobalLock(nint mem);
    [DllImport(Dll, SetLastError = true)] public static extern bool GlobalUnlock(nint mem);
    [DllImport(Dll, SetLastError = true)] public static extern nint GlobalFree(nint mem);
    [DllImport(Dll)] public static extern nint GetCurrentProcess();

    public const uint ProcessQueryLimitedInformation = 0x1000;
    public const uint GmemMoveable = 0x0002;
}

internal static class AdvApi32
{
    private const string Dll = "advapi32.dll";

    [DllImport(Dll, SetLastError = true)] public static extern bool OpenProcessToken(nint process, uint access, out nint token);
    [DllImport(Dll, SetLastError = true)] public static extern bool GetTokenInformation(nint token, int infoClass, out TOKEN_ELEVATION info, int length, out int returned);
    [DllImport(Dll, CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool LookupPrivilegeValueW(string? system, string name, out LUID luid);
    [DllImport(Dll, SetLastError = true)] public static extern bool AdjustTokenPrivileges(nint token, bool disableAll, ref TOKEN_PRIVILEGES state, int length, nint previous, nint returnLength);

    public const uint TokenQuery = 0x0008, TokenAdjustPrivileges = 0x0020;
    public const int TokenElevationClass = 20;
    public const uint PrivilegeEnabled = 2;
}

internal static class Shell32
{
    private const string Dll = "shell32.dll";

    [DllImport(Dll, CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool Shell_NotifyIconW(uint message, ref NOTIFYICONDATAW data);
    [DllImport(Dll, CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool ShellExecuteExW(ref SHELLEXECUTEINFOW info);
    [DllImport(Dll, CharSet = CharSet.Unicode, PreserveSig = true)]
    public static extern int SHCreateItemFromParsingName(string path, nint bindContext, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object item);
    /// <summary>The question Windows asks itself before it shows a pop-up: may the person be interrupted? Returns an HRESULT (0 is success); the answer is a QUERY_USER_NOTIFICATION_STATE.</summary>
    [DllImport(Dll, PreserveSig = true)] public static extern int SHQueryUserNotificationState(out int state);
    /// <summary>The answers that mean "not now": 2 a full-screen program, 3 a Direct3D full-screen program, 4 presentation mode, 6 quiet time (the first hour after a first sign-in).</summary>
    public const int NotificationBusy = 2, NotificationD3dFullScreen = 3, NotificationPresentationMode = 4, NotificationQuietTime = 6;

    public const uint SeeMaskNoCloseProcess = 0x40, SeeMaskFlagNoUi = 0x400, SeeMaskUnicode = 0x4000, SeeMaskNoAsync = 0x100;
}

internal static class Ole32
{
    [DllImport("ole32.dll")] public static extern int CoInitializeEx(nint reserved, uint flags);
    [DllImport("ole32.dll")] public static extern void CoTaskMemFree(nint ptr);

    public const uint CoinitApartmentThreaded = 2, CoinitMultithreaded = 0;
}

internal static class WtsApi32
{
    [DllImport("wtsapi32.dll", SetLastError = true)] public static extern bool WTSRegisterSessionNotification(nint hwnd, uint flags);
    [DllImport("wtsapi32.dll", SetLastError = true)] public static extern bool WTSUnRegisterSessionNotification(nint hwnd);
}

internal static class Imm32
{
    private const string Dll = "imm32.dll";

    [DllImport(Dll)] public static extern nint ImmGetContext(nint hwnd);
    [DllImport(Dll)] public static extern bool ImmReleaseContext(nint hwnd, nint himc);
    [DllImport(Dll, CharSet = CharSet.Unicode)] public static extern int ImmGetCompositionStringW(nint himc, uint index, [Out] char[]? buffer, uint length);
    [DllImport(Dll)] public static extern bool ImmSetCompositionWindow(nint himc, ref COMPOSITIONFORM form);
    [DllImport(Dll)] public static extern bool ImmSetCandidateWindow(nint himc, ref CANDIDATEFORM form);
}

internal static class WinMm
{
    [DllImport("winmm.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool PlaySoundW(nint sound, nint module, uint flags);

    public const uint SndAsync = 0x0001, SndNoDefault = 0x0002, SndMemory = 0x0004, SndPurge = 0x0040, SndNoStop = 0x0010;
}

internal static class BthProps
{
    private const string Dll = "bthprops.cpl";

    [DllImport(Dll, SetLastError = true)] public static extern nint BluetoothFindFirstRadio(ref BLUETOOTH_FIND_RADIO_PARAMS parameters, out nint radio);
    [DllImport(Dll, SetLastError = true)] public static extern bool BluetoothFindRadioClose(nint find);
}

internal static class Dxva2
{
    private const string Dll = "dxva2.dll";

    [DllImport(Dll, SetLastError = true)] public static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(nint monitor, out uint count);
    [DllImport(Dll, SetLastError = true)] public static extern bool GetPhysicalMonitorsFromHMONITOR(nint monitor, uint count, [Out] PHYSICAL_MONITOR[] monitors);
    [DllImport(Dll, SetLastError = true)] public static extern bool GetMonitorBrightness(nint monitor, out uint min, out uint current, out uint max);
    [DllImport(Dll, SetLastError = true)] public static extern bool SetMonitorBrightness(nint monitor, uint brightness);
    [DllImport(Dll, SetLastError = true)] public static extern bool DestroyPhysicalMonitor(nint monitor);
}
