using System.Text;
using System.Text.RegularExpressions;

namespace WalnutDesk.Core.Tests;

/// <summary>Finds the repository's own files from where the tests run, so that the checks below can read the scripts and the installer definition as text.</summary>
internal static class RepositoryFiles
{
    public static string Root { get; } = FindRoot();

    private static string FindRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null)
        {
            if (File.Exists(Path.Combine(folder.FullName, "WalnutDesk.sln")) && File.Exists(Path.Combine(folder.FullName, "Branding.props"))) return folder.FullName;
            folder = folder.Parent;
        }
        throw new InvalidOperationException("The repository root (the folder with WalnutDesk.sln and Branding.props) was not found above " + AppContext.BaseDirectory);
    }

    public static string Path_(string relative) => Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));

    public static bool Exists(string relative) => File.Exists(Path_(relative));

    /// <summary>A file or a folder (the package script names both).</summary>
    public static bool Present(string relative) => File.Exists(Path_(relative)) || Directory.Exists(Path_(relative));

    public static string Read(string relative) => File.ReadAllText(Path_(relative));

    public static IReadOnlyList<string> Scripts() =>
        Directory.GetFiles(Path_("scripts"), "*.ps1").Concat(Directory.GetFiles(Path_("scripts"), "*.cmd")).OrderBy(p => p, StringComparer.Ordinal).ToList();

    public static IReadOnlyList<string> PowerShell() => Scripts().Where(p => p.EndsWith(".ps1", StringComparison.Ordinal)).ToList();

    /// <summary>Every file that can change the computer when it is run: the scripts and the installer definition.</summary>
    public static IReadOnlyList<string> Everything() => Scripts().Concat(new[] { Path_("installer/WalnutDesk.iss") }).ToList();

    /// <summary>The names the product goes by, from Branding.props (the one place they are kept).</summary>
    public static IReadOnlyDictionary<string, string> Branding()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match m in Regex.Matches(Read("Branding.props"), @"<(Brand\w+)>([^<]*)</\1>")) map[m.Groups[1].Value] = m.Groups[2].Value.Trim();
        return map;
    }
}

/// <summary>
/// A check that PowerShell text is put together properly (every bracket closed, every string ended) without a PowerShell to run it in. It is a lint, not a parser: it cannot
/// say that a script is right, only that it is not obviously broken, which is the likeliest fault in a script that has not been run.
/// </summary>
internal static class PowerShellShape
{
    public static IReadOnlyList<string> Problems(string text)
    {
        var problems = new List<string>();
        var stack = new Stack<(char Open, int Line)>();
        var line = 1;
        var i = 0;
        var n = text.Length;

        bool AtLineStart(int index)
        {
            for (var k = index - 1; k >= 0 && text[k] != '\n'; k--) if (text[k] != ' ' && text[k] != '\t') return false;
            return true;
        }

        while (i < n)
        {
            var c = text[i];
            if (c == '\n') { line++; i++; continue; }

            // block comment
            if (c == '<' && i + 1 < n && text[i + 1] == '#')
            {
                var end = text.IndexOf("#>", i + 2, StringComparison.Ordinal);
                if (end < 0) { problems.Add($"line {line}: a <# comment is never closed"); return problems; }
                line += text.AsSpan(i, end + 2 - i).Count('\n');
                i = end + 2;
                continue;
            }

            // line comment
            if (c == '#')
            {
                while (i < n && text[i] != '\n') i++;
                continue;
            }

            // here-strings: @" ... "@ and @' ... '@, the end marker at the start of a line
            if (c == '@' && i + 1 < n && (text[i + 1] == '"' || text[i + 1] == '\'') && i + 2 < n && (text[i + 2] == '\r' || text[i + 2] == '\n'))
            {
                var quote = text[i + 1];
                var marker = quote + "@";
                var start = i + 2;
                var found = -1;
                var search = start;
                while (search < n)
                {
                    var nl = text.IndexOf('\n', search);
                    if (nl < 0) break;
                    var lineStart = nl + 1;
                    var k = lineStart;
                    while (k < n && (text[k] == ' ' || text[k] == '\t')) k++;
                    if (string.CompareOrdinal(text, k, marker, 0, 2) == 0 && AtLineStart(k)) { found = k; break; }
                    search = lineStart;
                }
                if (found < 0) { problems.Add($"line {line}: a here-string ({marker}) is never closed"); return problems; }
                line += text.AsSpan(i, found + 2 - i).Count('\n');
                i = found + 2;
                continue;
            }

            // strings
            if (c == '\'')
            {
                var start = line;
                i++;
                while (true)
                {
                    if (i >= n) { problems.Add($"line {start}: a ' string is never closed"); return problems; }
                    if (text[i] == '\n') line++;
                    if (text[i] == '\'')
                    {
                        if (i + 1 < n && text[i + 1] == '\'') { i += 2; continue; }
                        i++;
                        break;
                    }
                    i++;
                }
                continue;
            }
            if (c == '"')
            {
                var start = line;
                i++;
                while (true)
                {
                    if (i >= n) { problems.Add($"line {start}: a \" string is never closed"); return problems; }
                    if (text[i] == '\n') line++;
                    if (text[i] == '`') { i += 2; continue; }
                    if (text[i] == '"')
                    {
                        if (i + 1 < n && text[i + 1] == '"') { i += 2; continue; }
                        i++;
                        break;
                    }
                    i++;
                }
                continue;
            }

            if (c is '{' or '(' or '[') stack.Push((c, line));
            else if (c is '}' or ')' or ']')
            {
                var wanted = c == '}' ? '{' : c == ')' ? '(' : '[';
                if (stack.Count == 0) problems.Add($"line {line}: '{c}' closes nothing");
                else
                {
                    var top = stack.Pop();
                    if (top.Open != wanted) problems.Add($"line {line}: '{c}' closes the '{top.Open}' from line {top.Line}");
                }
            }
            i++;
        }
        foreach (var (open, openLine) in stack) problems.Add($"line {openLine}: '{open}' is never closed");
        return problems;
    }

    /// <summary>The lines of code: comments and blank lines removed. (A comment that follows code on the same line is cut off at its #, outside strings.)</summary>
    public static IEnumerable<string> CodeLines(string text)
    {
        var inBlock = false;
        foreach (var raw in text.Split('\n'))
        {
            var lineText = raw.TrimEnd('\r');
            if (inBlock)
            {
                if (lineText.Contains("#>", StringComparison.Ordinal)) inBlock = false;
                continue;
            }
            var trimmed = lineText.TrimStart();
            if (trimmed.StartsWith("<#", StringComparison.Ordinal)) { if (!trimmed.Contains("#>", StringComparison.Ordinal)) inBlock = true; continue; }
            if (trimmed.Length == 0 || trimmed.StartsWith('#')) continue;
            yield return lineText;
        }
    }
}

public class PowerShellShapeTests
{
    [Fact]
    public void Text_that_is_put_together_properly_has_no_problems()
    {
        const string ok = "param([string]$a)\nif ($a -eq 'x') {\n  Write-Host (\"a\" + $a)\n}\n";
        Assert.Empty(PowerShellShape.Problems(ok));
    }

    [Fact]
    public void A_missing_or_extra_bracket_is_found()
    {
        Assert.Single(PowerShellShape.Problems("if ($a) {\n  Write-Host 1\n"));
        Assert.Single(PowerShellShape.Problems("Write-Host 1 }\n"));
        Assert.Single(PowerShellShape.Problems("foo (1, 2]\n"));
        Assert.NotEmpty(PowerShellShape.Problems("function f { (1 + 2 }\n"));
    }

    [Fact]
    public void Brackets_in_strings_comments_and_here_strings_do_not_count()
    {
        const string text = "$a = '{ ( ['\n$b = \"} ) ]\"\n# } ) ]\n<# { ( [\n#>\n$c = @'\n{ ( [\n'@\n$d = @\"\n} ) ]\n\"@\nWrite-Host $a\n";
        Assert.Empty(PowerShellShape.Problems(text));
    }

    [Fact]
    public void An_unfinished_string_or_here_string_or_comment_is_found()
    {
        Assert.NotEmpty(PowerShellShape.Problems("$a = 'abc\nWrite-Host 1\n"));
        Assert.NotEmpty(PowerShellShape.Problems("$a = \"abc\nWrite-Host 1\n"));
        Assert.NotEmpty(PowerShellShape.Problems("$a = @'\nabc\n"));
        Assert.NotEmpty(PowerShellShape.Problems("<# never ends\n"));
    }

    [Fact]
    public void A_doubled_quote_and_an_escaped_quote_stay_inside_their_string()
    {
        Assert.Empty(PowerShellShape.Problems("$a = 'it''s {'\n$b = \"say `\"{`\"\"\n"));
    }

    [Fact]
    public void Code_lines_leave_out_comments_and_blank_lines()
    {
        var lines = PowerShellShape.CodeLines("# one\n\n  # two\nWrite-Host 1\n<#\nblock\n#>\nWrite-Host 2\n").ToArray();
        Assert.Equal(new[] { "Write-Host 1", "Write-Host 2" }, lines);
    }
}

/// <summary>
/// The scripts and the installer definition, checked as text. There is no Windows here to run them, so these tests cannot say that they work; they check what can be
/// checked without it: that every file is there and put together properly, that none of them reaches for anything the brief rules out (the shell, security settings,
/// machine-wide changes, the network, other programs), and that the installer and uninstaller agree with each other and with the program.
/// </summary>
public class ScriptSafetyTests
{
    private static readonly string[] ExpectedScripts =
    {
        "_common.ps1", "acceptance.ps1", "build.ps1", "install.cmd", "install.ps1", "package.ps1", "publish.ps1", "run.ps1", "test.ps1", "uninstall.ps1",
    };

    private static string Name(string path) => Path.GetFileName(path);

    private static string Text(string relative) => RepositoryFiles.Read(relative);

    [Fact]
    public void Every_script_and_the_installer_definition_that_the_documents_name_is_there()
    {
        foreach (var script in ExpectedScripts) Assert.True(RepositoryFiles.Exists("scripts/" + script), "scripts/" + script + " is missing");
        Assert.True(RepositoryFiles.Exists("installer/WalnutDesk.iss"));
        Assert.True(RepositoryFiles.Exists("tools/AcceptanceApp/WalnutDesk.AcceptanceApp.csproj"));
        Assert.Equal(ExpectedScripts, RepositoryFiles.Scripts().Select(Name).ToArray());
    }

    [Fact]
    public void Every_script_and_the_installer_say_that_they_have_not_been_run_until_someone_has_run_them()
    {
        foreach (var path in RepositoryFiles.Everything().Where(p => !p.EndsWith(".cmd", StringComparison.Ordinal)))
        {
            var first = File.ReadLines(path).First();
            Assert.True(first.Contains("STATUS:", StringComparison.Ordinal) && (first.Contains("not yet run", StringComparison.Ordinal) || first.Contains("NOT been compiled", StringComparison.Ordinal)),
                Name(path) + " should start with a STATUS line that says it has not been run; remove it only when it has been, on Windows.");
        }
    }

    [Fact]
    public void Every_PowerShell_script_is_put_together_properly()
    {
        foreach (var path in RepositoryFiles.PowerShell())
        {
            var problems = PowerShellShape.Problems(File.ReadAllText(path));
            Assert.True(problems.Count == 0, Name(path) + ": " + string.Join("; ", problems));
        }
    }

    [Fact]
    public void Every_script_that_takes_options_starts_with_them_because_PowerShell_requires_it()
    {
        foreach (var path in RepositoryFiles.PowerShell().Where(p => Name(p) != "_common.ps1"))
        {
            var first = PowerShellShape.CodeLines(File.ReadAllText(path)).First().TrimStart();
            Assert.True(first.StartsWith("[CmdletBinding", StringComparison.Ordinal) || first.StartsWith("param", StringComparison.OrdinalIgnoreCase),
                Name(path) + " must start with [CmdletBinding()] or param(...), not with: " + first);
        }
    }

    [Fact]
    public void Nothing_in_the_scripts_or_the_installer_replaces_the_shell_changes_security_or_touches_the_whole_machine()
    {
        var forbidden = new (string Pattern, string Why)[]
        {
            (@"\bHKLM\b|HKEY_LOCAL_MACHINE|HKEY_CLASSES_ROOT|\bHKCR\b", "machine-wide registry"),
            (@"Winlogon|AlternateShell|\\Shell\s*=|Userinit", "the logon shell"),
            (@"Set-MpPreference|Add-MpPreference|DisableAntiSpyware|DisableRealtimeMonitoring|Defender", "Windows Defender"),
            (@"EnableLUA|ConsentPromptBehavior|PromptOnSecureDesktop", "User Account Control"),
            (@"Set-ExecutionPolicy", "the machine's script policy (-ExecutionPolicy Bypass for one run is a command-line flag, not this)"),
            (@"-Verb\s+RunAs|runas\.exe|Start-Process[^\n]*-Verb\s+Runas", "elevation"),
            (@"Register-ScheduledTask|New-ScheduledTask|schtasks", "scheduled tasks"),
            (@"New-Service|sc\.exe\s+create|Set-Service\b", "services"),
            (@"Invoke-Expression|\biex\b", "running text as code"),
            (@"\bnetsh\b|\bbcdedit\b|\btakeown\b|\bicacls\b|\bcipher\b|\bfsutil\b|\bwevtutil\b", "system administration tools"),
            (@"HKCU:\\[^'""\r\n]*\\(Policies|Winlogon)\b", "policy keys"),
            (@"Set-ItemProperty[^\n]*CurrentVersion\\Run|New-ItemProperty[^\n]*CurrentVersion\\Run", "writing the start-with-Windows entry"),
            (@"\{commonpf|\{commonappdata|\{commondesktop|\{commonprograms|\{sys\}|\{win\}|PrivilegesRequired\s*=\s*admin", "machine-wide install locations or elevation (installer)"),
        };
        foreach (var path in RepositoryFiles.Everything())
            foreach (var line in File.ReadAllLines(path))
            {
                var t = line.TrimStart();
                if (t.StartsWith('#') || t.StartsWith(';') || t.StartsWith("rem ", StringComparison.OrdinalIgnoreCase) || t.StartsWith("//", StringComparison.Ordinal)) continue;
                foreach (var (pattern, why) in forbidden)
                    Assert.False(Regex.IsMatch(line, pattern, RegexOptions.IgnoreCase), $"{Name(path)} reaches for {why}: {line.Trim()}");
            }
    }

    [Fact]
    public void Nothing_in_the_scripts_uses_the_network_or_runs_what_it_downloaded()
    {
        // dotnet restore (in build.ps1) fetches the build's own packages; that is the build tool's doing and is the only network use there is
        var pattern = @"Invoke-WebRequest|Invoke-RestMethod|\bwget\b|\bcurl\b|Start-BitsTransfer|DownloadString|DownloadFile|DownloadData|WebClient|HttpClient|System\.Net\.|\bIWR\b|\bIRM\b";
        foreach (var path in RepositoryFiles.Everything())
            foreach (var line in PowerShellShape.CodeLines(File.ReadAllText(path)))
                Assert.False(Regex.IsMatch(line, pattern, RegexOptions.IgnoreCase), $"{Name(path)} uses the network: {line.Trim()}");
    }

    [Fact]
    public void Only_the_acceptance_script_ends_a_process_and_only_a_test_program_that_it_started()
    {
        foreach (var path in RepositoryFiles.Everything())
            foreach (var line in PowerShellShape.CodeLines(File.ReadAllText(path)))
            {
                Assert.False(Regex.IsMatch(line, @"Stop-Process|taskkill|\bkill\b\s+-|Terminate\(|TerminateProcess|\.Kill\(\s*\$true", RegexOptions.IgnoreCase), $"{Name(path)} ends a process: {line.Trim()}");
                if (Regex.IsMatch(line, @"\.Kill\("))
                {
                    Assert.Equal("acceptance.ps1", Name(path));
                    Assert.Contains("$testProgram.Kill()", line);
                }
            }
    }

    [Fact]
    public void The_install_is_for_the_current_user_only_with_no_elevation()
    {
        var install = Text("scripts/install.ps1");
        var uninstall = Text("scripts/uninstall.ps1");
        foreach (var script in new[] { install, uninstall })
        {
            Assert.Contains("HKCU:", script);
            Assert.DoesNotContain("HKLM", script);
        }
        Assert.Contains("LOCALAPPDATA", install);
        Assert.Contains("GetFolderPath('Programs')", install);

        var iss = Text("installer/WalnutDesk.iss");
        Assert.Contains("PrivilegesRequired=lowest", iss);
        Assert.Contains("{autopf}", iss);
        Assert.Contains("{autoprograms}", iss);
        Assert.Contains("HKCU", iss);
    }

    [Fact]
    public void Nothing_but_the_program_itself_writes_the_start_with_Windows_entry_and_the_uninstall_removes_only_its_own()
    {
        foreach (var path in RepositoryFiles.Everything())
        {
            var text = File.ReadAllText(path);
            if (!text.Contains(@"CurrentVersion\Run", StringComparison.OrdinalIgnoreCase)) continue;
            // only the two places that take the entry away may mention the key at all
            Assert.True(Name(path) is "uninstall.ps1" or "WalnutDesk.iss", Name(path) + " mentions the Run key");
        }
        var uninstall = Text("scripts/uninstall.ps1");
        Assert.Contains("StartsWith('\"' + $installedExe + '\"'", uninstall);
        Assert.Contains("Remove-ItemProperty", uninstall);
        var iss = Text("installer/WalnutDesk.iss");
        Assert.Contains("ValueType: none", iss);
        Assert.Contains("uninsdeletevalue", iss);
        Assert.Contains("dontcreatekey", iss);
    }

    [Fact]
    public void The_scripts_take_the_product_names_from_Branding_props_and_keep_no_copy_of_their_own()
    {
        // project and file names such as WalnutDesk.sln or WalnutDesk.App are the repository's own; the product's name and exe name are not to be written out
        var ownFileNames = new Regex(@"WalnutDesk(?=\.(App|Core|Integration|WindowsInterop|AcceptanceApp|sln|iss)\b)");
        foreach (var path in RepositoryFiles.PowerShell())
            foreach (var line in PowerShellShape.CodeLines(File.ReadAllText(path)))
            {
                var rest = ownFileNames.Replace(line, string.Empty);
                Assert.False(Regex.IsMatch(rest, @"WalnutDesk|Walnut Desk", RegexOptions.IgnoreCase), $"{Name(path)} has its own copy of the product's name: {line.Trim()}");
            }
        foreach (var name in new[] { "install.ps1", "uninstall.ps1", "publish.ps1", "package.ps1", "run.ps1", "build.ps1", "acceptance.ps1" })
            Assert.Contains("Get-Branding", Text("scripts/" + name));
    }

    [Fact]
    public void The_installer_definitions_own_names_are_the_ones_in_Branding_props()
    {
        var brand = RepositoryFiles.Branding();
        var iss = Text("installer/WalnutDesk.iss");
        string Define(string name)
        {
            var m = Regex.Match(iss, @"#define\s+" + name + @"\s+""([^""]*)""");
            Assert.True(m.Success, "installer/WalnutDesk.iss has no default for " + name);
            return m.Groups[1].Value;
        }
        Assert.Equal(brand["BrandProductName"], Define("ProductName"));
        Assert.Equal(brand["BrandShortName"], Define("ShortName"));
        Assert.Equal(brand["BrandExeName"], Define("ExeName"));
        Assert.Equal(brand["BrandVersion"], Define("AppVersion"));
        Assert.Equal(brand["BrandAppId"], Define("AppId"));
        Assert.Equal(brand["BrandCompany"], Define("Company"));
        Assert.Equal(brand["BrandShortName"].Replace(" ", string.Empty), Define("StartupValueName"));
        // and the program's own rule for the name of the start-up value is the one the scripts and installer use
        Assert.Equal(brand["BrandShortName"].Replace(" ", string.Empty), WalnutDesk.Core.Branding.StartupValueName);
    }

    [Fact]
    public void The_package_script_hands_the_installer_every_name_it_uses()
    {
        var package = Text("scripts/package.ps1");
        foreach (var define in new[] { "ProductName", "ShortName", "ExeName", "AppVersion", "AppId", "Company", "StartupValueName", "SourceDir", "RepositoryRoot" })
            Assert.Contains("/D" + define + "=", package);
    }

    [Fact]
    public void The_installer_and_the_uninstaller_make_and_remove_the_same_things()
    {
        var install = Text("scripts/install.ps1");
        var uninstall = Text("scripts/uninstall.ps1");

        // the entry under Installed apps: same key name in both
        Assert.Contains(@"'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\' + $brand.ExeName", install);
        Assert.Contains(@"'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\' + $brand.ExeName", uninstall);
        // the shortcut: same place and name
        Assert.Contains("($brand.ShortName + '.lnk')", install);
        Assert.Contains("($brand.ShortName + '.lnk')", uninstall);
        // the folder for the person's own files: named the same, and only the uninstaller can remove it
        Assert.Contains("$brand.DataFolder", install);
        Assert.Contains("$brand.DataFolder", uninstall);
        // what the uninstaller needs when the setup folder has gone is copied in by the install
        foreach (var file in new[] { "uninstall.ps1", "_common.ps1", "Branding.props" }) Assert.Contains(file, install);
        // and the uninstaller can delete the folder it was started from
        Assert.Contains("[switch]$FromCopy", uninstall);
        Assert.Contains("'-FromCopy'", uninstall);
        // the install writes what the program's own startup rule would call its value, nowhere
        Assert.DoesNotContain("StartupValueName", install);
    }

    [Fact]
    public void The_install_only_replaces_a_folder_that_is_empty_or_an_earlier_install_of_the_program()
    {
        var install = Text("scripts/install.ps1");
        foreach (var place in new[] { "$env:USERPROFILE", "$env:LOCALAPPDATA", "$env:APPDATA", "$env:SystemRoot", "$env:ProgramFiles", "GetPathRoot" })
            Assert.Contains(place, install);
        Assert.Contains("Refusing to install into", install);
        Assert.Contains("$isEarlierInstall", install);
        Assert.Contains("not an earlier install of this program", install);
        // the new files are put beside the old and swapped in, with a way back
        Assert.Contains("$staging", install);
        Assert.Contains("$previous", install);
        Assert.Contains("Move-Item -LiteralPath $previous -Destination $InstallDirectory", install);
    }

    [Fact]
    public void The_uninstaller_keeps_the_persons_files_unless_told_otherwise()
    {
        var uninstall = Text("scripts/uninstall.ps1");
        Assert.Contains("[switch]$RemoveUserData", uninstall);
        Assert.Contains("$delete = [bool]$RemoveUserData", uninstall);
        Assert.Contains("(y/N)", uninstall);
        Assert.Contains("'^(y|yes)$'", uninstall);

        // the only Remove-Item that names the person's folder is inside the branch that was chosen
        var userRemoval = uninstall.IndexOf("Remove-Item -LiteralPath $userData", StringComparison.Ordinal);
        Assert.True(userRemoval > 0, "the uninstaller can remove the person's files when asked");
        var guard = uninstall.LastIndexOf("if ($delete) {", userRemoval, StringComparison.Ordinal);
        Assert.True(guard > 0, "and only inside if ($delete)");
        Assert.Equal(userRemoval, uninstall.IndexOf("Remove-Item -LiteralPath $userData", StringComparison.Ordinal));
        Assert.Equal(-1, uninstall.IndexOf("Remove-Item -LiteralPath $userData", userRemoval + 1, StringComparison.Ordinal));
        Assert.Contains("were kept in", uninstall);
    }

    [Fact]
    public void The_uninstaller_asks_the_desk_to_quit_and_bring_windows_back_before_it_removes_anything()
    {
        var uninstall = Text("scripts/uninstall.ps1");
        var quit = uninstall.IndexOf("Request-DeskQuit -ExePath $installedExe", StringComparison.Ordinal);
        var restore = uninstall.IndexOf("'--restore-windows'", StringComparison.Ordinal);
        var firstRemoval = uninstall.IndexOf("Remove-Item", StringComparison.Ordinal);
        Assert.True(quit > 0 && restore > quit && firstRemoval > restore, $"order: quit {quit}, restore {restore}, first removal {firstRemoval}");
        Assert.Contains("(Nothing was removed.)", uninstall);

        var iss = Text("installer/WalnutDesk.iss");
        var issQuit = iss.IndexOf("Parameters: \"--quit\"", StringComparison.Ordinal);
        var issRestore = iss.IndexOf("Parameters: \"--restore-windows\"", StringComparison.Ordinal);
        Assert.True(issQuit > 0 && issRestore > issQuit, "the installer's uninstall also asks first, then brings windows back");
        Assert.Contains("CloseApplications=no", iss);
    }

    [Fact]
    public void The_scripts_never_use_a_switch_the_program_does_not_have()
    {
        var known = new[] { "--show", "--hide", "--toggle", "--drawer", "--bookshelf", "--post", "--panel", "--memo", "--calendar", "--settings", "--restore-windows", "--quit", "--hidden", "--startup", "--data", "--version", "--help" };
        foreach (var path in RepositoryFiles.Everything())
            foreach (Match m in Regex.Matches(File.ReadAllText(path), @"['""\s]--([a-z][a-z-]*)"))
            {
                var option = "--" + m.Groups[1].Value;
                // the options of other tools in these files: dotnet's, the test program's, the Inno compiler's
                if (new[] { "--configuration", "--no-restore", "--no-build", "--nologo", "--verbosity", "--runtime", "--self-contained", "--output", "--logger", "--results-directory", "--filter", "--label", "--refuse-close-once", "--lifetime-seconds", "--solution-folder" }.Contains(option)) continue;
                Assert.True(known.Contains(option), $"{Name(path)} passes {option} to the program, which has no such switch");
            }
    }
}
