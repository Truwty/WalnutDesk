using System.Runtime.InteropServices;

namespace WalnutDesk.AcceptanceApp;

/// <summary>
/// A disposable test program with one ordinary top-level window, for the acceptance walk (scripts/acceptance.ps1). What it does is chosen so that the walk can
/// tell, from outside, what the desk did to a real program:
///   * its title carries a counter that goes up twice a second, so a folded (minimised) program is seen to be still running and its content still live;
///   * it ends when it is asked to close (WM_CLOSE), the way an ordinary program does, so "Discard" can be seen to work;
///   * with --refuse-close-once it refuses the first close request and says so in its title, the way a program with unsaved work does, so the walk can check that the
///     desk accepts a refusal and never ends the program from outside;
///   * with --lifetime-seconds it ends itself after that time (default 20 minutes), so a forgotten test program does not stay on the computer.
/// Options:  --label &lt;text&gt;   --refuse-close-once   --lifetime-seconds &lt;n&gt;
/// </summary>
internal static class Program
{
    private const string ClassName = "WalnutDeskAcceptanceWindow";

    private const uint WmDestroy = 0x0002;
    private const uint WmPaint = 0x000F;
    private const uint WmClose = 0x0010;
    private const uint WmTimer = 0x0113;
    private const uint WsOverlappedWindow = 0x00CF0000;
    private const uint WsVisible = 0x10000000;
    private const int CwUseDefault = unchecked((int)0x80000000);
    private const int SwShow = 5;
    private const int ColorWindow = 5;
    private const int IdcArrow = 32512;

    // the window procedure is called from native code for as long as the window lives, so the delegate must be kept
    private static WndProc? s_procedure;

    private static string s_label = "acceptance";
    private static bool s_refuseOnce;
    private static bool s_refused;
    private static int s_ticks;
    private static DateTime s_end;

    [STAThread]
    private static int Main(string[] args)
    {
        if (!OperatingSystem.IsWindows())
        {
            Console.Error.WriteLine("This test program needs Windows.");
            return 2;
        }

        var lifetime = TimeSpan.FromMinutes(20);
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--label" when i + 1 < args.Length:
                    s_label = args[++i];
                    break;
                case "--refuse-close-once":
                    s_refuseOnce = true;
                    break;
                case "--lifetime-seconds" when i + 1 < args.Length && int.TryParse(args[i + 1], out var seconds) && seconds > 0:
                    lifetime = TimeSpan.FromSeconds(seconds);
                    i++;
                    break;
            }
        }
        s_end = DateTime.UtcNow + lifetime;

        s_procedure = Handle;
        var module = GetModuleHandleW(null);
        var wc = new WndClassEx
        {
            Size = (uint)Marshal.SizeOf<WndClassEx>(),
            Procedure = Marshal.GetFunctionPointerForDelegate(s_procedure),
            Instance = module,
            Cursor = LoadCursorW(IntPtr.Zero, new IntPtr(IdcArrow)),
            Background = new IntPtr(ColorWindow + 1),
            ClassName = ClassName,
        };
        if (RegisterClassExW(ref wc) == 0) return 3;

        var window = CreateWindowExW(0, ClassName, Title(), WsOverlappedWindow | WsVisible, 200, 150, 640, 420, IntPtr.Zero, IntPtr.Zero, module, IntPtr.Zero);
        if (window == IntPtr.Zero) return 4;
        ShowWindow(window, SwShow);
        UpdateWindow(window);
        SetTimer(window, new IntPtr(1), 500, IntPtr.Zero);

        while (GetMessageW(out var message, IntPtr.Zero, 0, 0) > 0)
        {
            TranslateMessage(ref message);
            DispatchMessageW(ref message);
        }
        return 0;
    }

    private static string Title() =>
        $"WalnutDesk acceptance window [{s_label}] pid={Environment.ProcessId} tick={s_ticks}" + (s_refused ? " (refused to close once)" : string.Empty);

    private static IntPtr Handle(IntPtr window, uint message, IntPtr wParam, IntPtr lParam)
    {
        switch (message)
        {
            case WmTimer:
                s_ticks++;
                SetWindowTextW(window, Title());
                InvalidateRect(window, IntPtr.Zero, true);
                if (DateTime.UtcNow > s_end) DestroyWindow(window);
                return IntPtr.Zero;

            case WmPaint:
                {
                    var hdc = BeginPaint(window, out var paint);
                    var text = $"Test program '{s_label}' - running: tick {s_ticks}";
                    TextOutW(hdc, 16, 16, text, text.Length);
                    EndPaint(window, ref paint);
                    return IntPtr.Zero;
                }

            case WmClose:
                if (s_refuseOnce && !s_refused)
                {
                    // like a program with unsaved work: it does not close, and the person is told so
                    s_refused = true;
                    SetWindowTextW(window, Title());
                    return IntPtr.Zero;
                }
                DestroyWindow(window);
                return IntPtr.Zero;

            case WmDestroy:
                PostQuitMessage(0);
                return IntPtr.Zero;
        }
        return DefWindowProcW(window, message, wParam, lParam);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- Windows

    private delegate IntPtr WndProc(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WndClassEx
    {
        public uint Size;
        public uint Style;
        public IntPtr Procedure;
        public int ClassExtra;
        public int WindowExtra;
        public IntPtr Instance;
        public IntPtr Icon;
        public IntPtr Cursor;
        public IntPtr Background;
        [MarshalAs(UnmanagedType.LPWStr)] public string? MenuName;
        [MarshalAs(UnmanagedType.LPWStr)] public string ClassName;
        public IntPtr SmallIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Msg
    {
        public IntPtr Window;
        public uint Message;
        public UIntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public Point Position;
        public uint Private;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PaintStruct
    {
        public IntPtr Hdc;
        public int Erase;
        public Rect Paint;
        public int Restore;
        public int IncUpdate;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] Reserved;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern IntPtr GetModuleHandleW(string? name);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern ushort RegisterClassExW(ref WndClassEx wc);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern IntPtr CreateWindowExW(uint exStyle, string className, string title, uint style, int x, int y, int width, int height,
                                                 IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr LoadCursorW(IntPtr instance, IntPtr name);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool ShowWindow(IntPtr window, int command);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool UpdateWindow(IntPtr window);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool DestroyWindow(IntPtr window);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern UIntPtr SetTimer(IntPtr window, IntPtr id, uint milliseconds, IntPtr callback);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern bool SetWindowTextW(IntPtr window, string text);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool InvalidateRect(IntPtr window, IntPtr rect, bool erase);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern int GetMessageW(out Msg message, IntPtr window, uint min, uint max);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool TranslateMessage(ref Msg message);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr DispatchMessageW(ref Msg message);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr DefWindowProcW(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern void PostQuitMessage(int exitCode);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr BeginPaint(IntPtr window, out PaintStruct paint);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern bool EndPaint(IntPtr window, ref PaintStruct paint);

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern bool TextOutW(IntPtr hdc, int x, int y, string text, int length);
}
