using System.Reflection;
using System.Runtime.InteropServices;
using WalnutDesk.WindowsInterop.Native;

namespace WalnutDesk.WindowsInterop.Tests;

/// <summary>
/// The program's whole reach into Windows is the list of functions the Windows layer declares. These tests keep that list honest: nothing that could watch
/// other programs' keys, read their memory, take pictures of their windows, end them or type for the person is declared, and no function can be added without
/// this file (and the documentation that counts them) being changed on purpose. They read the compiled declarations, so they need no Windows to run.
/// </summary>
public class NativeSurfaceTests
{
    /// <summary>Every function the Windows layer imports, as "library!Function", each once. (A function that takes different kinds of value, such as SystemParametersInfoW, is declared once for each kind.)</summary>
    private static List<string> Imports()
    {
        var found = new List<string>();
        var assembly = typeof(Ewx).Assembly;
        const BindingFlags all = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        foreach (var type in assembly.GetTypes())
        {
            foreach (var method in type.GetMethods(all))
            {
                if ((method.Attributes & MethodAttributes.PinvokeImpl) == 0) continue;
                var import = method.GetCustomAttribute<DllImportAttribute>();
                var library = (import?.Value ?? "?").ToLowerInvariant();
                if (library.EndsWith(".dll", StringComparison.Ordinal)) library = library[..^4];
                found.Add(library + "!" + (string.IsNullOrEmpty(import?.EntryPoint) ? method.Name : import!.EntryPoint));
            }
        }
        return found.Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
    }

    [Fact]
    public void The_list_of_imported_functions_is_exactly_the_one_that_was_reviewed()
    {
        var actual = Imports();
        Assert.True(actual.Count > 0, "The declarations were not found.");
        var expected = Reviewed.Split(new[] { ' ', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).OrderBy(x => x, StringComparer.Ordinal).ToList();
        var added = actual.Except(expected).ToList();
        var removed = expected.Except(actual).ToList();
        Assert.True(added.Count == 0 && removed.Count == 0,
            "The Windows functions the program calls changed. Added: [" + string.Join(", ", added) + "]. Removed: [" + string.Join(", ", removed) + "]. "
            + "If this is on purpose, review the new function against section 11 and 12 of docs/ARCHITECTURE.md, then change this list and those counts.");
        Assert.Equal(expected.Count, actual.Count);
    }

    [Fact]
    public void Nothing_that_watches_injects_captures_ends_or_types_is_declared()
    {
        // what each pattern would let the program do, which the brief (section 21) and the documentation say it never does
        var never = new (string Pattern, string Why)[]
        {
            ("SetWindowsHookEx", "a hook sees every key or click the person makes"),
            ("CallNextHookEx", "part of a hook"),
            ("SendInput", "types or clicks for the person"),
            ("keybd_event", "types for the person"),
            ("mouse_event", "clicks for the person"),
            ("GetAsyncKeyState", "polls what is being typed"),
            ("GetKeyboardState", "polls what is being typed"),
            ("RawInput", "reads every keyboard and mouse"),
            ("ReadProcessMemory", "reads another program's memory"),
            ("WriteProcessMemory", "changes another program's memory"),
            ("VirtualAllocEx", "puts something in another program"),
            ("VirtualProtectEx", "changes another program's memory"),
            ("CreateRemoteThread", "runs code inside another program"),
            ("NtCreateThreadEx", "runs code inside another program"),
            ("QueueUserAPC", "runs code inside another program"),
            ("SetThreadContext", "takes over another program's thread"),
            ("SuspendThread", "freezes another program"),
            ("DebugActiveProcess", "attaches to another program as a debugger"),
            ("TerminateProcess", "ends a program"),
            ("TerminateThread", "ends part of a program"),
            ("PrintWindow", "takes a picture of another program's window"),
            ("BitBlt", "copies the screen"),
            ("StretchBlt", "copies the screen"),
            ("GetWindowDC", "reaches the picture of another program's window"),
            ("SetWindowText", "renames another program's window"),
            ("SendMessage", "waits on, and can hang with, another program"),
            ("SetParent", "moves another program's window under this one"),
            ("SetWindowPlacement", "moves another program's window about"),
            ("DwmSetWindowAttribute", "restyles another program's window"),
            ("ChangeDisplaySettings", "changes the screens"),
            ("InitiateSystemShutdown", "ends the session without the programs being asked politely"),
            ("SetSuspendState", "sleeps the machine"),
            ("LogonUser", "handles someone's password"),
            ("CredRead", "reads saved credentials"),
            ("CryptUnprotectData", "reads protected secrets"),
            ("WinHttp", "reaches the network"),
            ("Internet", "reaches the network"),
            ("socket", "reaches the network"),
            ("URLDownload", "reaches the network"),
        };
        foreach (var import in Imports())
        {
            var name = import[(import.IndexOf('!') + 1)..];
            foreach (var (pattern, why) in never)
                Assert.False(name.Contains(pattern, StringComparison.OrdinalIgnoreCase), $"{import} is declared, and it must not be: it {why}.");
        }
    }

    [Fact]
    public void Every_declared_function_belongs_to_a_library_that_ships_with_Windows()
    {
        var shipped = new HashSet<string>(StringComparer.Ordinal)
        {
            "user32", "kernel32", "gdi32", "dwmapi", "shell32", "shcore", "imm32", "ole32", "advapi32", "dxva2", "bthprops.cpl", "winmm", "wtsapi32",
        };
        foreach (var import in Imports())
        {
            var library = import[..import.IndexOf('!')];
            Assert.True(shipped.Contains(library), $"{import}: {library} is not one of the Windows libraries the program is meant to use.");
        }
    }

    [Fact]
    public void The_notification_state_answers_that_mean_not_now_have_the_numbers_in_the_header()
    {
        // QUERY_USER_NOTIFICATION_STATE in shellapi.h: 1 not present, 2 busy, 3 running D3D full screen, 4 presentation mode, 5 accepts notifications, 6 quiet time, 7 app
        Assert.Equal(2, Shell32.NotificationBusy);
        Assert.Equal(3, Shell32.NotificationD3dFullScreen);
        Assert.Equal(4, Shell32.NotificationPresentationMode);
        Assert.Equal(6, Shell32.NotificationQuietTime);
    }

    /// <summary>The functions the program may call, grouped by library: 134 in all (docs/ARCHITECTURE.md, section 12, counts them the same way). Each was read when it was added.</summary>
    private const string Reviewed =
        "advapi32!AdjustTokenPrivileges advapi32!GetTokenInformation advapi32!LookupPrivilegeValueW advapi32!OpenProcessToken " +
        "bthprops.cpl!BluetoothFindFirstRadio bthprops.cpl!BluetoothFindRadioClose " +
        "dwmapi!DwmGetWindowAttribute " +
        "dxva2!DestroyPhysicalMonitor dxva2!GetMonitorBrightness dxva2!GetNumberOfPhysicalMonitorsFromHMONITOR dxva2!GetPhysicalMonitorsFromHMONITOR " +
        "dxva2!SetMonitorBrightness " +
        "gdi32!CreateBitmap gdi32!CreateCompatibleDC gdi32!CreateDIBSection gdi32!DeleteDC gdi32!DeleteObject gdi32!GetDIBits gdi32!GetObjectW " +
        "gdi32!SelectObject " +
        "imm32!ImmGetCompositionStringW imm32!ImmGetContext imm32!ImmReleaseContext imm32!ImmSetCandidateWindow imm32!ImmSetCompositionWindow " +
        "kernel32!AttachConsole kernel32!CancelWaitableTimer kernel32!CloseHandle kernel32!CreateFileW kernel32!CreateWaitableTimerExW kernel32!DeviceIoControl " +
        "kernel32!GetConsoleMode kernel32!GetCurrentProcess kernel32!GetCurrentProcessId kernel32!GetCurrentThreadId kernel32!GetModuleHandleW " +
        "kernel32!GetStdHandle kernel32!GetSystemPowerStatus kernel32!GetSystemTimes kernel32!GlobalAlloc kernel32!GlobalFree kernel32!GlobalLock " +
        "kernel32!GlobalMemoryStatusEx kernel32!GlobalUnlock kernel32!OpenProcess kernel32!QueryFullProcessImageNameW kernel32!SetWaitableTimer " +
        "kernel32!WriteConsoleW kernel32!WriteFile " +
        "ole32!CoInitializeEx ole32!CoTaskMemFree " +
        "shcore!GetDpiForMonitor " +
        "shell32!SHCreateItemFromParsingName shell32!SHQueryUserNotificationState shell32!ShellExecuteExW shell32!Shell_NotifyIconW " +
        "user32!AppendMenuW user32!BringWindowToTop user32!CloseClipboard user32!CreateIconIndirect user32!CreatePopupMenu user32!CreateWindowExW " +
        "user32!DefWindowProcW user32!DestroyIcon user32!DestroyMenu user32!DestroyWindow user32!DispatchMessageW user32!EmptyClipboard " +
        "user32!EnumDisplayMonitors user32!EnumWindows user32!ExitWindowsEx user32!FindWindowW user32!GetAncestor user32!GetCapture user32!GetClassNameW " +
        "user32!GetClipboardData user32!GetCursorPos user32!GetDC user32!GetDesktopWindow user32!GetDpiForWindow user32!GetForegroundWindow user32!GetKeyState " +
        "user32!GetMonitorInfoW user32!GetSystemMetrics user32!GetWindow user32!GetWindowLongPtrW user32!GetWindowPlacement user32!GetWindowRect " +
        "user32!GetWindowTextW user32!GetWindowThreadProcessId user32!IsClipboardFormatAvailable user32!IsIconic user32!IsWindow user32!IsWindowVisible " +
        "user32!IsZoomed user32!KillTimer user32!LoadCursorW user32!LockWorkStation user32!MessageBoxW user32!MonitorFromPoint user32!MonitorFromWindow " +
        "user32!MsgWaitForMultipleObjectsEx user32!OpenClipboard user32!PeekMessageW user32!PostMessageW user32!PostQuitMessage user32!RegisterClassExW " +
        "user32!RegisterHotKey user32!RegisterWindowMessageW user32!ReleaseCapture user32!ReleaseDC user32!ScreenToClient user32!SetCapture " +
        "user32!SetClipboardData user32!SetCursor user32!SetFocus user32!SetForegroundWindow user32!SetProcessDpiAwarenessContext user32!SetTimer " +
        "user32!SetWinEventHook user32!SetWindowLongPtrW user32!SetWindowPos user32!ShowWindow user32!ShowWindowAsync user32!SystemParametersInfoW " +
        "user32!TrackMouseEvent user32!TrackPopupMenuEx user32!TranslateMessage user32!UnhookWinEvent user32!UnregisterHotKey user32!UpdateLayeredWindow " +
        "winmm!PlaySoundW " +
        "wtsapi32!WTSRegisterSessionNotification wtsapi32!WTSUnRegisterSessionNotification ";
}
