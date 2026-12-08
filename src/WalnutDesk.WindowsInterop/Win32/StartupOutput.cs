using System.Text;
using WalnutDesk.WindowsInterop.Native;

namespace WalnutDesk.WindowsInterop.Win32;

/// <summary>
/// How the program speaks before there is a desk: to answer <c>--help</c> and <c>--version</c>, to say what is wrong with a command line, or to say that it could not
/// start. The program is a windowed one and has no console of its own, so it uses the console it was started from when there is one (and the file or pipe its output
/// was sent to), and otherwise a dialog. Nothing here reads anything; it only writes.
/// </summary>
public static class StartupOutput
{
    /// <summary>
    /// Writes text to the console the program was started from, or to the file or pipe its standard output (or error) was redirected to. False when there is none.
    /// A windowed program is started without waiting for it, so a shell may show its prompt before the text; scripts that need the text wait for the program to end.
    /// </summary>
    public static bool TryWrite(string text, bool toErrorStream)
    {
        try
        {
            var content = text.Replace("\r\n", "\n").Replace("\n", "\r\n") + "\r\n";
            var handle = Kernel32.GetStdHandle(toErrorStream ? Kernel32.StdErrorHandle : Kernel32.StdOutputHandle);
            if (handle != 0 && handle != Kernel32.InvalidHandleValue) return WriteTo(handle, content);

            // no standard handle: a windowed program has no console of its own, but the one it was started from can be borrowed
            if (!Kernel32.AttachConsole(Kernel32.AttachParentProcess)) return false;
            var console = Kernel32.CreateFileW("CONOUT$", Kernel32.GenericRead | Kernel32.GenericWrite, Kernel32.FileShareRead | Kernel32.FileShareWrite, 0, Kernel32.OpenExisting, 0, 0);
            if (console == 0 || console == Kernel32.InvalidHandleValue) return false;
            try { return WriteToConsole(console, content); }
            finally { Kernel32.CloseHandle(console); }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
    }

    /// <summary>A dialog with an OK button. It waits until the person has read it.</summary>
    public static void ShowDialog(string title, string text, bool isError) =>
        User32.MessageBoxW(0, text, title, Mb.Ok | (isError ? Mb.IconError : Mb.IconInformation) | Mb.SetForeground);

    private static bool WriteTo(nint handle, string content)
    {
        if (Kernel32.GetConsoleMode(handle, out _)) return WriteToConsole(handle, content);
        var bytes = new UTF8Encoding(false).GetBytes(content);
        return Kernel32.WriteFile(handle, bytes, (uint)bytes.Length, out _, 0);
    }

    private static bool WriteToConsole(nint handle, string content) => Kernel32.WriteConsoleW(handle, content, (uint)content.Length, out _, 0);
}
