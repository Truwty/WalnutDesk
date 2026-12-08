using System.Runtime.InteropServices;
using Microsoft.Win32;
using WalnutDesk.Core;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Windows;
using WalnutDesk.WindowsInterop.Native;

namespace WalnutDesk.WindowsInterop.Win32;

/// <summary>Text on the clipboard, as Windows keeps it (UTF-16). Another program may have the clipboard open for a moment, so opening it is tried a few times.</summary>
internal sealed class Win32Clipboard(MessageHost host, ILog log) : IClipboard
{
    private const uint UnicodeText = 13;   // CF_UNICODETEXT

    private bool Open()
    {
        for (var attempt = 0; attempt < 6; attempt++)
        {
            if (User32.OpenClipboard(host.Handle)) return true;
            Thread.Sleep(8);
        }
        log.Warn("clipboard", "busy", ("error", Marshal.GetLastWin32Error()));
        return false;
    }

    public string? GetText()
    {
        if (!User32.IsClipboardFormatAvailable(UnicodeText) || !Open()) return null;
        try
        {
            var handle = User32.GetClipboardData(UnicodeText);
            if (handle == 0) return null;
            var memory = Kernel32.GlobalLock(handle);
            if (memory == 0) return null;
            try { return Marshal.PtrToStringUni(memory); }
            finally { Kernel32.GlobalUnlock(handle); }
        }
        finally { User32.CloseClipboard(); }
    }

    public bool SetText(string text)
    {
        if (!Open()) return false;
        try
        {
            User32.EmptyClipboard();
            var bytes = (nuint)((text.Length + 1) * 2);
            var handle = Kernel32.GlobalAlloc(Kernel32.GmemMoveable, bytes);
            if (handle == 0) return false;
            var memory = Kernel32.GlobalLock(handle);
            if (memory == 0) { Kernel32.GlobalFree(handle); return false; }
            Marshal.Copy(text.ToCharArray(), 0, memory, text.Length);
            Marshal.WriteInt16(memory, text.Length * 2, 0);    // the terminating zero
            Kernel32.GlobalUnlock(handle);
            if (User32.SetClipboardData(UnicodeText, handle) != 0) return true;   // Windows owns the memory from here on
            Kernel32.GlobalFree(handle);
            return false;
        }
        finally { User32.CloseClipboard(); }
    }
}

/// <summary>Plain Windows message boxes. They are the program's own questions and notices; they are never made to look like a message from Windows.</summary>
internal sealed class Win32Dialogs : IDialogs
{
    public void Show(string title, string message, DialogKind kind = DialogKind.Information)
    {
        var icon = kind switch { DialogKind.Error => Mb.IconError, DialogKind.Warning => Mb.IconWarning, _ => Mb.IconInformation };
        User32.MessageBoxW(0, message, title, Mb.Ok | icon | Mb.SetForeground | Mb.TopMost);
    }

    /// <summary>The answer is No unless the person says Yes (the No button is the one Enter presses).</summary>
    public bool Confirm(string title, string message) =>
        User32.MessageBoxW(0, message, title, Mb.YesNo | Mb.IconQuestion | Mb.DefButton2 | Mb.SetForeground | Mb.TopMost) == Mb.IdYes;
}

/// <summary>
/// Starting with Windows. This writes one value under the current user's Run key, and only when the person has chosen it. The value must start the program
/// that is running now: nothing else can be put in the Run key through here, so a settings file cannot be used to make Windows start something else.
/// </summary>
internal sealed class Win32Startup(ILog log) : IStartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: false);
            return key?.GetValue(Branding.StartupValueName) is string value && value.Length > 0;
        }
        catch (Exception ex)
        {
            log.Warn("startup", "read-failed", ("error", ex.Message));
            return false;
        }
    }

    public bool SetEnabled(bool enabled, string command)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true) ?? Registry.CurrentUser.CreateSubKey(RunKey);
            if (key is null) return false;
            if (!enabled)
            {
                key.DeleteValue(Branding.StartupValueName, throwOnMissingValue: false);
                log.Info("startup", "removed");
                return true;
            }
            if (!StartsThisProgram(command))
            {
                log.Warn("startup", "refused-foreign-command");
                return false;
            }
            key.SetValue(Branding.StartupValueName, command, RegistryValueKind.String);
            log.Info("startup", "added");
            return true;
        }
        catch (Exception ex)
        {
            log.Warn("startup", "write-failed", ("error", ex.Message));
            return false;
        }
    }

    /// <summary>True when the command starts with the quoted path of this very program.</summary>
    internal static bool StartsThisProgram(string command, string? ownPath = null)
    {
        ownPath ??= Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(command) || string.IsNullOrWhiteSpace(ownPath) || command.Length < 3 || command[0] != '"') return false;
        var end = command.IndexOf('"', 1);
        if (end < 2) return false;
        var program = command.Substring(1, end - 1);
        try { return string.Equals(Path.GetFullPath(program), Path.GetFullPath(ownPath), StringComparison.OrdinalIgnoreCase); }
        catch (Exception) { return false; }
    }
}

/// <summary>The desk's own sounds, played from memory through the system's sound player. Nothing is recorded and nothing is read from a file.</summary>
internal sealed class Win32Sound(ILog log) : ISoundPlayer
{
    private readonly Queue<nint> _buffers = new();

    public void Play(byte[] wavFile)
    {
        if (wavFile.Length < 44) return;
        // the player reads the memory while the sound plays, so it is kept until two sounds later
        var memory = Marshal.AllocHGlobal(wavFile.Length);
        Marshal.Copy(wavFile, 0, memory, wavFile.Length);
        if (!WinMm.PlaySoundW(memory, 0, WinMm.SndMemory | WinMm.SndAsync | WinMm.SndNoDefault))
        {
            log.Debug("sound", "play-failed", ("error", Marshal.GetLastWin32Error()));
            Marshal.FreeHGlobal(memory);
            return;
        }
        _buffers.Enqueue(memory);
        while (_buffers.Count > 2) Marshal.FreeHGlobal(_buffers.Dequeue());
    }

    public void Stop()
    {
        WinMm.PlaySoundW(0, 0, WinMm.SndPurge);
        while (_buffers.Count > 0) Marshal.FreeHGlobal(_buffers.Dequeue());
    }
}
