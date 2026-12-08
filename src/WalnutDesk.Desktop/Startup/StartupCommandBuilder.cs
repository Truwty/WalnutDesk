using WalnutDesk.Core;

namespace WalnutDesk.Desktop.Startup;

/// <summary>
/// The command Windows runs at sign-in when the person has chosen "Start with Windows": the quoted path of this program and <c>--startup</c>, and the data folder when
/// the person started the program with one. Nothing else can be in it, so a settings file or a command line cannot make Windows start anything but this program.
/// </summary>
public static class StartupCommandBuilder
{
    /// <summary>
    /// The command, or an empty string when there is no honest command to give: the program's own path is not known, it is not a program of its own (it was started
    /// through <c>dotnet</c>), or a path has a character that cannot be put safely in a command line.
    /// </summary>
    /// <param name="processPath">The full path of the running program.</param>
    /// <param name="dataFolder">The folder given with <c>--data</c>, if any.</param>
    public static string Build(string? processPath, string? dataFolder)
    {
        if (string.IsNullOrWhiteSpace(processPath) || !Path.IsPathRooted(processPath)) return string.Empty;
        if (!processPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return string.Empty;
        var name = Path.GetFileName(processPath);
        if (string.Equals(name, "dotnet.exe", StringComparison.OrdinalIgnoreCase)) return string.Empty;
        if (!Safe(processPath)) return string.Empty;

        var command = $"\"{processPath}\" --startup";
        if (!string.IsNullOrWhiteSpace(dataFolder))
        {
            // a folder ends without a separator, or the separator would escape the closing quote
            var folder = dataFolder.Length > 3 ? dataFolder.TrimEnd('\\', '/') : dataFolder;
            if (!Safe(folder) || folder.EndsWith('\\')) return string.Empty;
            command += $" --data \"{folder}\"";
        }
        return command;
    }

    /// <summary>A path that can sit inside quotes in a command line and that Windows will not rewrite: no quote, no control character, no environment variable.</summary>
    private static bool Safe(string path) => path.All(c => c != '"' && c != '%' && !char.IsControl(c));
}
