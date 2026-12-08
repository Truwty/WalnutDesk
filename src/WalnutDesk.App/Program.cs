using WalnutDesk.Desktop.Startup;

namespace WalnutDesk.App;

internal static class Program
{
    /// <summary>
    /// The program starts here and does nothing else: everything it decides is in <see cref="ProgramMain"/>, which can be run (and is tested) without Windows. The thread
    /// is a single-threaded apartment, which the shell's own objects (shortcuts, icons) expect.
    /// </summary>
    [STAThread]
    private static int Main(string[] args) => ProgramMain.Run(args, new WindowsHost());
}
