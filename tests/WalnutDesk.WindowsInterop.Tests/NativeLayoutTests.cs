using System.Reflection;
using System.Runtime.InteropServices;
using WalnutDesk.WindowsInterop.Native;

namespace WalnutDesk.WindowsInterop.Tests;

/// <summary>
/// The structures handed to Windows must be laid out exactly as the Windows SDK headers lay them out, or a call reads and writes the wrong bytes: the sizes and
/// the places of the fields here are worked out from the headers (for 64-bit and 32-bit Windows). These tests need no Windows to run; they check the declarations,
/// not the calls.
/// </summary>
public class NativeLayoutTests
{
    private static readonly bool Is64 = IntPtr.Size == 8;

    private static void Size<T>(int on64, int on32) where T : struct =>
        Assert.True(Marshal.SizeOf<T>() == (Is64 ? on64 : on32), $"{typeof(T).Name} is {Marshal.SizeOf<T>()} bytes, the header says {(Is64 ? on64 : on32)}");

    private static void At<T>(string field, int on64, int on32) where T : struct
    {
        var expected = Is64 ? on64 : on32;
        var actual = (int)Marshal.OffsetOf<T>(field);
        Assert.True(actual == expected, $"{typeof(T).Name}.{field} is at {actual}, the header says {expected}");
    }

    [Fact]
    public void Small_plain_structures_have_the_sizes_in_the_headers()
    {
        Size<POINT>(8, 8);
        Size<SIZE>(8, 8);
        Size<RECT>(16, 16);
        Size<BLENDFUNCTION>(4, 4);
        Size<FILETIME>(8, 8);
        Size<LUID>(8, 8);
        Size<TOKEN_ELEVATION>(4, 4);
        Size<BLUETOOTH_FIND_RADIO_PARAMS>(4, 4);
        Size<DISPLAY_BRIGHTNESS>(3, 3);
        Size<SYSTEM_POWER_STATUS>(12, 12);
        Size<PROPERTYKEY>(20, 20);
    }

    [Fact]
    public void Structures_that_hold_no_pointers_have_the_same_size_on_every_Windows()
    {
        Size<BITMAPINFOHEADER>(40, 40);
        Size<BITMAPINFO>(44, 44);
        Size<WINDOWPLACEMENT>(44, 44);
        Size<MONITORINFOEXW>(104, 104);
        Size<MEMORYSTATUSEX>(64, 64);
        Size<COMPOSITIONFORM>(28, 28);
        Size<CANDIDATEFORM>(32, 32);
        Size<TOKEN_PRIVILEGES>(16, 16);
        Size<WIN32_FIND_DATAW>(592, 592);
        Size<PHYSICAL_MONITOR>(264, 260);
    }

    [Fact]
    public void Structures_that_hold_pointers_have_the_sizes_in_the_headers_for_both_pointer_widths()
    {
        Size<MSG>(48, 28);
        Size<WNDCLASSEXW>(80, 48);
        Size<BITMAP>(32, 24);
        Size<ICONINFO>(32, 20);
        Size<TRACKMOUSEEVENT>(24, 16);
        Size<HIGHCONTRASTW>(16, 12);
        Size<NOTIFYICONDATAW>(976, 956);
        Size<SHELLEXECUTEINFOW>(112, 60);
    }

    [Fact]
    public void The_layered_window_update_structure_matches_the_header()
    {
        unsafe
        {
            Assert.True(sizeof(UPDATELAYEREDWINDOWINFO) == (Is64 ? 80 : 40), $"UPDATELAYEREDWINDOWINFO is {sizeof(UPDATELAYEREDWINDOWINFO)} bytes");
        }
    }

    [Fact]
    public void Messages_have_their_fields_where_the_header_puts_them()
    {
        At<MSG>(nameof(MSG.Hwnd), 0, 0);
        At<MSG>(nameof(MSG.Message), 8, 4);
        At<MSG>(nameof(MSG.WParam), 16, 8);
        At<MSG>(nameof(MSG.LParam), 24, 12);
        At<MSG>(nameof(MSG.Time), 32, 16);
        At<MSG>(nameof(MSG.Pt), 36, 20);
    }

    [Fact]
    public void Window_classes_have_their_fields_where_the_header_puts_them()
    {
        At<WNDCLASSEXW>(nameof(WNDCLASSEXW.LpfnWndProc), 8, 8);
        At<WNDCLASSEXW>(nameof(WNDCLASSEXW.HInstance), 24, 20);
        At<WNDCLASSEXW>(nameof(WNDCLASSEXW.HbrBackground), 48, 32);
        At<WNDCLASSEXW>(nameof(WNDCLASSEXW.LpszClassName), 64, 40);
        At<WNDCLASSEXW>(nameof(WNDCLASSEXW.HIconSm), 72, 44);
    }

    [Fact]
    public void The_tray_icon_structure_has_its_fields_where_the_header_puts_them()
    {
        At<NOTIFYICONDATAW>(nameof(NOTIFYICONDATAW.HWnd), 8, 4);
        At<NOTIFYICONDATAW>(nameof(NOTIFYICONDATAW.UId), 16, 8);
        At<NOTIFYICONDATAW>(nameof(NOTIFYICONDATAW.UFlags), 20, 12);
        At<NOTIFYICONDATAW>(nameof(NOTIFYICONDATAW.UCallbackMessage), 24, 16);
        At<NOTIFYICONDATAW>(nameof(NOTIFYICONDATAW.HIcon), 32, 20);
        At<NOTIFYICONDATAW>(nameof(NOTIFYICONDATAW.SzTip), 40, 24);
        At<NOTIFYICONDATAW>(nameof(NOTIFYICONDATAW.DwState), 296, 280);
        At<NOTIFYICONDATAW>(nameof(NOTIFYICONDATAW.SzInfo), 304, 288);
        At<NOTIFYICONDATAW>(nameof(NOTIFYICONDATAW.UTimeoutOrVersion), 816, 800);
        At<NOTIFYICONDATAW>(nameof(NOTIFYICONDATAW.SzInfoTitle), 820, 804);
        At<NOTIFYICONDATAW>(nameof(NOTIFYICONDATAW.DwInfoFlags), 948, 932);
        At<NOTIFYICONDATAW>(nameof(NOTIFYICONDATAW.GuidItem), 952, 936);
        At<NOTIFYICONDATAW>(nameof(NOTIFYICONDATAW.HBalloonIcon), 968, 952);
    }

    [Fact]
    public void The_shell_execute_structure_has_its_fields_where_the_header_puts_them()
    {
        At<SHELLEXECUTEINFOW>(nameof(SHELLEXECUTEINFOW.Hwnd), 8, 8);
        At<SHELLEXECUTEINFOW>(nameof(SHELLEXECUTEINFOW.LpVerb), 16, 12);
        At<SHELLEXECUTEINFOW>(nameof(SHELLEXECUTEINFOW.LpFile), 24, 16);
        At<SHELLEXECUTEINFOW>(nameof(SHELLEXECUTEINFOW.NShow), 48, 28);
        At<SHELLEXECUTEINFOW>(nameof(SHELLEXECUTEINFOW.HInstApp), 56, 32);
        At<SHELLEXECUTEINFOW>(nameof(SHELLEXECUTEINFOW.HkeyClass), 80, 48);
        At<SHELLEXECUTEINFOW>(nameof(SHELLEXECUTEINFOW.DwHotKey), 88, 52);
        At<SHELLEXECUTEINFOW>(nameof(SHELLEXECUTEINFOW.HProcess), 104, 56);
    }

    [Fact]
    public void Monitor_information_puts_the_device_name_after_the_flags()
    {
        At<MONITORINFOEXW>(nameof(MONITORINFOEXW.RcMonitor), 4, 4);
        At<MONITORINFOEXW>(nameof(MONITORINFOEXW.RcWork), 20, 20);
        At<MONITORINFOEXW>(nameof(MONITORINFOEXW.DwFlags), 36, 36);
        At<MONITORINFOEXW>(nameof(MONITORINFOEXW.SzDevice), 40, 40);
    }

    [Fact]
    public void Window_messages_have_the_numbers_in_the_headers()
    {
        Assert.Equal(0x0002u, Wm.Destroy);
        Assert.Equal(0x0010u, Wm.Close);
        Assert.Equal(0x0011u, Wm.QueryEndSession);
        Assert.Equal(0x0016u, Wm.EndSession);
        Assert.Equal(0x0100u, Wm.KeyDown);
        Assert.Equal(0x0109u, Wm.UniChar);
        Assert.Equal(0x010Fu, Wm.ImeComposition);
        Assert.Equal(0x0113u, Wm.Timer);
        Assert.Equal(0x0200u, Wm.MouseMove);
        Assert.Equal(0x020Au, Wm.MouseWheel);
        Assert.Equal(0x0215u, Wm.CaptureChanged);
        Assert.Equal(0x0218u, Wm.PowerBroadcast);
        Assert.Equal(0x02B1u, Wm.WtsSessionChange);
        Assert.Equal(0x02E0u, Wm.DpiChanged);
        Assert.Equal(0x0312u, Wm.Hotkey);
        Assert.Equal(0x031Eu, Wm.DwmCompositionChanged);
        Assert.Equal(0x0400u, Wm.User);
    }

    [Fact]
    public void Ending_the_session_is_never_forced_so_programs_can_ask_about_unsaved_work()
    {
        const uint forceBits = 0x00000004 /* EWX_FORCE */ | 0x00000010 /* EWX_FORCEIFHUNG */;
        var flags = typeof(Ewx).GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.Name != nameof(Ewx.ReasonPlannedOther)).ToList();
        Assert.True(flags.Count >= 4, "log off, shut down, restart and power off are the ways out");
        foreach (var f in flags)
        {
            var value = (uint)f.GetRawConstantValue()!;
            Assert.True((value & forceBits) == 0, $"{f.Name} must not force programs to close");
            Assert.False(f.Name.Contains("Force", StringComparison.OrdinalIgnoreCase), $"{f.Name} must not be a way to force");
        }
    }
}
