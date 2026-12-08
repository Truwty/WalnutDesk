using System.Text;
using System.Text.RegularExpressions;
using WalnutDesk.Desktop.Startup;

namespace WalnutDesk.Core.Tests;

/// <summary>
/// A small reader for C source, enough for the checks below: it takes comments out (so that a word in a comment is not taken for a call) and can empty the inside of
/// every string literal (so that a word in a message is not taken for a call either). It is a scanner, not a compiler, and it is itself under test.
/// </summary>
internal static class CSource
{
    /// <summary>Comments replaced by spaces (new lines kept, so that line numbers stay right); string and character literals kept as written.</summary>
    public static string WithoutComments(string text) => Scan(text, emptyLiterals: false, strings: null);

    /// <summary>Comments gone and the inside of every string and character literal emptied: <c>L"abc"</c> becomes <c>L""</c>.</summary>
    public static string CodeOnly(string text) => Scan(text, emptyLiterals: true, strings: null);

    /// <summary>The inside of each string literal as written between its quotes (escapes not decoded), in order. A string inside a comment is not one.</summary>
    public static IReadOnlyList<string> Strings(string text)
    {
        var found = new List<string>();
        Scan(text, emptyLiterals: true, strings: found);
        return found;
    }

    private static string Scan(string text, bool emptyLiterals, List<string>? strings)
    {
        var result = new StringBuilder(text.Length);
        var i = 0;
        var n = text.Length;
        while (i < n)
        {
            var c = text[i];
            if (c == '/' && i + 1 < n && text[i + 1] == '*')
            {
                var end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                var stop = end < 0 ? n : end + 2;
                for (var k = i; k < stop; k++) result.Append(text[k] == '\n' ? '\n' : ' ');
                i = stop;
                continue;
            }
            if (c == '/' && i + 1 < n && text[i + 1] == '/')
            {
                while (i < n && text[i] != '\n') { result.Append(' '); i++; }
                continue;
            }
            if (c == '"' || c == '\'')
            {
                var start = i + 1;
                var k = start;
                while (k < n && text[k] != c && text[k] != '\n')
                {
                    if (text[k] == '\\' && k + 1 < n) k++;
                    k++;
                }
                var inside = text.Substring(start, Math.Min(k, n) - start);
                if (c == '"') strings?.Add(inside);
                result.Append(c);
                if (!emptyLiterals) result.Append(inside);
                if (k < n && text[k] == c) { result.Append(c); k++; }
                i = k;
                continue;
            }
            result.Append(c);
            i++;
        }
        return result.ToString();
    }

    /// <summary>Every name that is followed by an opening bracket, in order, repeats included. Run on <see cref="CodeOnly"/>.</summary>
    public static IReadOnlyList<string> Calls(string code) =>
        Regex.Matches(code, @"\b([A-Za-z_]\w*)\s*\(").Select(m => m.Groups[1].Value).ToList();

    /// <summary>The functions the file defines itself: a name followed by a bracket, after a type, at the start of a line (how the file is laid out).</summary>
    public static IReadOnlySet<string> OwnFunctions(string code) =>
        Regex.Matches(code, @"^(?:static\s+)?(?:[A-Za-z_]\w*[\s\*]+)+([A-Za-z_]\w*)\s*\(", RegexOptions.Multiline).Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);

    /// <summary>The names of the variables declared with the given type name (a function pointer, for instance, is called through its variable).</summary>
    public static IReadOnlySet<string> VariablesOfType(string code, string type) =>
        Regex.Matches(code, @"\b" + Regex.Escape(type) + @"\s+(\w+)\s*;").Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);

    public static int LineOf(string text, int index) => text.Take(index).Count(ch => ch == '\n') + 1;

    /// <summary>The text with every run of white space made a single space, so that a check does not depend on how the file is wrapped.</summary>
    public static string Flat(string text) => Regex.Replace(text, @"\s+", " ");
}

/// <summary>
/// The launcher (tools/WalnutDesk.Launcher/launcher.c), the scripts that build and try it, and the text it carries, checked as text. There is no Windows here to run the launcher on,
/// so these tests cannot say that it works. They say what can be said without one: that it still makes only the calls it is documented to make (no program is started, there is no
/// network, nothing is written), that it hands the .NET host what the official launcher hands it, and that nothing the person reads about it claims more than was done.
/// </summary>
public class LauncherSourceTests
{
    private const string Folder = "tools/WalnutDesk.Launcher/";

    private static string Source => RepositoryFiles.Read(Folder + "launcher.c");

    private static string Code => CSource.CodeOnly(Source);

    private static string Visible => CSource.WithoutComments(Source);

    /// <summary>Every Windows call the launcher makes, and nothing else. A new one has to be put here, on purpose, after reading what it does.</summary>
    private static readonly string[] AllowedCalls =
    {
        "CommandLineToArgvW", "CopyMemory", "FindClose", "FindFirstFileW", "FindNextFileW", "GetCommandLineW", "GetEnvironmentVariableW", "GetFileAttributesW", "GetLastError",
        "GetModuleFileNameW", "GetProcAddress", "LoadLibraryExW", "LocalAlloc", "MessageBoxW", "RegGetValueW", "ZeroMemory", "lstrcmpW", "lstrcpynW", "lstrlenW", "wsprintfW",
    };

    /// <summary>Words that are followed by a bracket without being calls.</summary>
    private static readonly HashSet<string> NotCalls = new(StringComparer.Ordinal) { "if", "while", "for", "switch", "return", "sizeof", "int", "void", "ARRAYSIZE" };

    private static List<string> ExternalCalls()
    {
        var code = Code;
        var own = CSource.OwnFunctions(code);
        var hostEntry = CSource.VariablesOfType(code, "HostfxrMainStartupInfo");
        return CSource.Calls(code).Where(c => !NotCalls.Contains(c) && !own.Contains(c) && !hostEntry.Contains(c)).ToList();
    }

    [Fact]
    public void The_launcher_and_everything_that_builds_and_tries_it_is_in_the_repository()
    {
        foreach (var file in new[] { "launcher.c", "launcher.rc.in", "build.sh", "selftest.sh", "make-test-build.sh", "fake_hostfxr.c", "READ-ME-FIRST.txt.in" })
            Assert.True(RepositoryFiles.Exists(Folder + file), Folder + file + " is missing");
        Assert.True(RepositoryFiles.Exists("assets/icons/WalnutDesk.ico"));
        Assert.True(RepositoryFiles.Exists("src/WalnutDesk.App/app.manifest"));
    }

    [Fact]
    public void The_launcher_and_its_scripts_say_that_they_have_never_been_run_on_Windows()
    {
        var statements = new (string File, string Pattern)[]
        {
            ("launcher.c", @"STATUS:[^\n]*never been run on Windows"),
            ("build.sh", @"STATUS:[^\n]*Never run on Windows"),
            ("make-test-build.sh", @"STATUS:[^\n]*never been run on Windows"),
            ("selftest.sh", @"STATUS:[^\n]*It is not Windows"),
            ("READ-ME-FIRST.txt.in", @"THIS BUILD HAS NEVER BEEN RUN ON WINDOWS"),
        };
        foreach (var (file, pattern) in statements)
        {
            var head = string.Join("\n", RepositoryFiles.Read(Folder + file).Split('\n').Take(6));
            Assert.True(Regex.IsMatch(head, pattern), file + " should say, in its first lines, that it has not been run on Windows (matching " + pattern + "); remove that only when it has been.");
        }
    }

    [Fact]
    public void The_launcher_starts_no_program_uses_no_network_and_writes_nothing()
    {
        var forbidden = new (string Pattern, string Why)[]
        {
            (@"\b(CreateProcess\w*|ShellExecute\w*|SHELLEXECUTEINFO\w*|WinExec|system|_wsystem|popen|_wpopen|_?w?exec[lv]\w*|_?w?spawn[lv]\w*|runas)\b", "starting another program"),
            (@"\b(socket|connect|bind|listen|accept|send|sendto|recv|recvfrom|getaddrinfo|gethostbyname|WSA\w*|WinHttp\w*|Internet\w*|URLDownload\w*|URLOpen\w*|HttpSendRequest\w*|DnsQuery\w*)\b", "the network"),
            (@"#\s*include\s*<\s*(winsock2?|ws2tcpip|wininet|winhttp|urlmon|iphlpapi|wincrypt|bcrypt|ncrypt|tlhelp32|psapi|wtsapi32|userenv|sddl|aclapi|winsvc)\.h\s*>", "headers for the network, cryptography, other processes, security descriptors or services"),
            (@"\b(WriteFile\w*|CreateFile\w*|DeleteFile\w*|MoveFile\w*|CopyFile\w*|ReplaceFile\w*|RemoveDirectory\w*|CreateDirectory\w*|SetFileAttributes\w*|SetFileTime|CreateHardLink\w*|CreateSymbolicLink\w*|SHFileOperation\w*|fopen|_wfopen|fwrite|fprintf|remove|_wremove|rename|_wrename|unlink|_unlink)\b", "writing, copying, moving or deleting files"),
            (@"\b(Reg(Set|Create|Delete|Save|Load|UnLoad|Restore|Replace|Copy|Rename|Connect|NotifyChange|Flush)\w*|NtSetValueKey|HKEY_CURRENT_USER|HKEY_CLASSES_ROOT|HKEY_USERS|HKEY_CURRENT_CONFIG)\b", "writing to the registry, or reading from a hive other than the machine's"),
            (@"\b(SetEnvironmentVariable\w*|putenv|_putenv|_wputenv|setenv|SetCurrentDirectory\w*|SetDllDirectory\w*|SetDefaultDllDirectories|AddDllDirectory)\b", "changing the environment or where libraries are looked for"),
            (@"\b(OpenProcess|OpenThread|CreateRemoteThread\w*|WriteProcessMemory|ReadProcessMemory|VirtualAlloc\w*|VirtualProtect\w*|SetThreadContext|QueueUserAPC|Nt(Create|Write)\w*|TerminateProcess|CreateToolhelp32Snapshot)\b", "reaching into other processes or into memory"),
            (@"\b(AdjustTokenPrivileges|OpenProcessToken|ImpersonateLoggedOnUser|LogonUser\w*|CredRead\w*|CredWrite\w*|CredEnumerate\w*|CryptUnprotectData|WNetAddConnection\w*)\b", "tokens, privileges or credentials"),
            (@"\b(ExitWindows\w*|InitiateSystemShutdown\w*|CreateService\w*|OpenSCManager\w*)\b", "shutting down the computer or services"),
            (@"\b(SetWindowsHook\w*|SetWinEventHook|GetAsyncKeyState|GetKeyState|GetKeyboardState|keybd_event|mouse_event|SendInput|RegisterHotKey|BitBlt|GetDC|PrintWindow|OpenClipboard|GetClipboardData)\b", "watching or driving the keyboard, the mouse, the screen or the clipboard"),
        };
        var code = Code;
        var found = new List<string>();
        foreach (var (pattern, why) in forbidden)
            foreach (Match match in Regex.Matches(code, pattern))
                found.Add($"launcher.c line {CSource.LineOf(code, match.Index)} reaches for {why}: {match.Value}");
        Assert.True(found.Count == 0, string.Join("; ", found));
    }

    [Fact]
    public void The_launcher_calls_only_the_Windows_functions_on_its_list()
    {
        var used = ExternalCalls().Distinct().OrderBy(c => c, StringComparer.Ordinal).ToList();
        var unknown = used.Except(AllowedCalls).ToList();
        Assert.True(unknown.Count == 0,
            "launcher.c calls " + string.Join(", ", unknown) + ", which is not on the list of calls it may make. Put a call on that list (AllowedCalls in this file) only after reading what it does and why it is needed.");
        var unused = AllowedCalls.Except(used).ToList();
        Assert.True(unused.Count == 0, "launcher.c no longer calls " + string.Join(", ", unused) + ": take it off the list, so that the list stays the exact list of what the launcher does.");
        Assert.Equal(AllowedCalls.OrderBy(c => c, StringComparer.Ordinal), used);
    }

    [Fact]
    public void The_launcher_loads_one_library_by_its_full_path_and_reads_only_what_it_says_it_reads()
    {
        var code = Code;
        var visible = CSource.Flat(Visible);

        // one library, from the .NET folder it found, by its full path
        Assert.Single(Regex.Matches(code, @"\bLoadLibrary\w*"));
        Assert.Contains("hostfxr = LoadLibraryExW(hostfxrPath, NULL, LOAD_WITH_ALTERED_SEARCH_PATH);", visible);
        Assert.Single(Regex.Matches(code, @"\bGetProcAddress\b"));
        Assert.Contains("GetProcAddress(hostfxr, \"hostfxr_main_startupinfo\")", visible);

        // the environment: the two variables the .NET launcher reads, and %ProgramFiles%
        var variables = Regex.Match(visible, @"variables\[\] = \{([^}]*)\};");
        Assert.True(variables.Success, "the list of environment variables was not found");
        Assert.Equal(new[] { "DOTNET_ROOT_X64", "DOTNET_ROOT" }, Regex.Matches(variables.Groups[1].Value, "\"([^\"]*)\"").Select(m => m.Groups[1].Value).ToArray());
        Assert.Equal(new[] { "variables[i]", "L\"ProgramFiles\"" },
            Regex.Matches(visible, @"GetEnvironmentVariableW\(\s*([^,]+?),").Select(m => m.Groups[1].Value).ToArray());

        // the registry: one value, read, from the machine's hive
        Assert.Single(Regex.Matches(code, @"\bRegGetValueW\b"));
        Assert.Contains(@"RegGetValueW(HKEY_LOCAL_MACHINE, L""SOFTWARE\\dotnet\\Setup\\InstalledVersions\\x64"", L""InstallLocation"", RRF_RT_REG_SZ,", visible);
        Assert.All(Regex.Matches(code, @"\bHKEY_\w+").Select(m => m.Value), hive => Assert.Equal("HKEY_LOCAL_MACHINE", hive));
    }

    [Fact]
    public void The_launcher_looks_for_the_runtime_in_the_order_the_dotnet_launcher_does()
    {
        var visible = Visible;
        var start = visible.IndexOf("static BOOL FindRuntime(", StringComparison.Ordinal);
        var end = visible.IndexOf("static int NotFound(", StringComparison.Ordinal);
        Assert.True(start > 0 && end > start, "FindRuntime was not found");
        var body = visible.Substring(start, end - start);
        var variables = body.IndexOf("variables[i]", StringComparison.Ordinal);
        var registry = body.IndexOf("RegGetValueW(", StringComparison.Ordinal);
        var programFiles = body.IndexOf("L\"ProgramFiles\"", StringComparison.Ordinal);
        Assert.True(variables > 0 && registry > variables && programFiles > registry, "the order should be: the environment variables, then the registry value, then %ProgramFiles%\\dotnet");
        // a folder counts only if it really holds the host library
        Assert.Contains("host\\\\fxr", visible);
        Assert.Contains("hostfxr.dll", visible);
        Assert.Contains("IsFile(library)", visible);
    }

    [Fact]
    public void The_launcher_hands_the_host_what_the_official_launcher_hands_it()
    {
        var visible = CSource.Flat(Visible);
        Assert.Contains(
            "typedef int(__cdecl *HostfxrMainStartupInfo)(int argc, const wchar_t **argv, const wchar_t *hostPath, const wchar_t *dotnetRoot, const wchar_t *appPath);",
            visible);
        Assert.Single(Regex.Matches(visible, Regex.Escape("code = entry(argc, argv, hostPath, dotnetRoot, appPath);")));
        // the command line the person gave, with this program's own full path as the first word
        Assert.Contains("parsed = CommandLineToArgvW(GetCommandLineW(), &parsedCount);", visible);
        Assert.Contains("argv[0] = hostPath;", visible);
        Assert.Contains("argv[i] = parsed[i];", visible);
        // the program is the one beside the launcher, named by the build and never by the command line
        Assert.Contains("Join(appPath, WD_PATH, appFolder, WD_APP_DLL)", visible);
        Assert.DoesNotContain("commandLine", Code.Replace("LPWSTR commandLine", string.Empty).Replace("(void)commandLine", string.Empty));
    }

    [Fact]
    public void The_launcher_speaks_only_when_it_cannot_reach_the_host_and_then_ends_with_the_exit_code_of_the_program()
    {
        var code = Code;
        // the one message box is in Say
        var say = code.IndexOf("static void Say(", StringComparison.Ordinal);
        var sayEnd = code.IndexOf("\n}", say, StringComparison.Ordinal);
        Assert.True(say > 0 && sayEnd > say);
        var messageBox = Regex.Matches(code, @"\bMessageBoxW\b");
        Assert.Single(messageBox);
        Assert.InRange(messageBox[0].Index, say, sayEnd);

        // every way out of wWinMain before the host is called is NotFound(...), and the last one is the host's own code
        var main = code.IndexOf("wWinMain(", StringComparison.Ordinal);
        Assert.True(main > 0);
        var body = code.Substring(main);
        var returns = Regex.Matches(body, @"\breturn\s+([^;]*);", RegexOptions.Singleline).Select(m => CSource.Flat(m.Groups[1].Value).Trim()).ToList();
        Assert.True(returns.Count >= 8, "wWinMain has fewer ways out than expected");
        Assert.All(returns.Take(returns.Count - 1), r => Assert.StartsWith("NotFound(", r));
        Assert.Equal("code", returns[^1]);

        // after the host has been called the launcher says nothing: the host and the program have said what went wrong
        var call = body.IndexOf("entry(argc", StringComparison.Ordinal);
        Assert.True(call > 0);
        var after = body.Substring(call);
        Assert.DoesNotContain("NotFound(", after);
        Assert.DoesNotContain("Say(", after);
        Assert.DoesNotContain("MessageBoxW", after);

        // "could not start" is the program's own exit code for that
        var number = Regex.Match(code, @"#\s*define\s+WD_COULD_NOT_START\s+(\d+)");
        Assert.True(number.Success, "WD_COULD_NOT_START is not defined");
        Assert.Equal(ExitCodes.CouldNotStart, int.Parse(number.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
        var notFound = code.IndexOf("static int NotFound(", StringComparison.Ordinal);
        Assert.Contains("return WD_COULD_NOT_START;", code.Substring(notFound, code.IndexOf("\n}", notFound, StringComparison.Ordinal) - notFound));
    }

    [Fact]
    public void The_launcher_carries_the_programs_own_manifest_which_never_asks_for_more_rights()
    {
        var manifest = RepositoryFiles.Read("src/WalnutDesk.App/app.manifest");
        Assert.Contains("level=\"asInvoker\"", manifest);
        Assert.Contains("uiAccess=\"false\"", manifest);
        Assert.DoesNotContain("requireAdministrator", manifest);
        Assert.DoesNotContain("highestAvailable", manifest);
        Assert.Contains("1 24 \"app.manifest\"", RepositoryFiles.Read(Folder + "launcher.rc.in"));
        Assert.Contains("src/WalnutDesk.App/app.manifest", RepositoryFiles.Read(Folder + "build.sh"));
    }

    [Fact]
    public void The_build_script_takes_every_name_from_the_one_place_they_are_kept_and_checks_what_it_made()
    {
        var script = RepositoryFiles.Read(Folder + "build.sh");
        var lines = script.Split('\n').Where(l => !l.TrimStart().StartsWith('#')).ToList();
        var code = string.Join("\n", lines);

        Assert.Contains("Branding.props", code);
        foreach (var key in new[] { "BrandProductName", "BrandExeName", "BrandVersion", "BrandCompany" }) Assert.Contains(key, code);
        // the names are not written out a second time: only the repository's own file names (the icon and the program's folder) remain
        var rest = Regex.Replace(code, @"WalnutDesk(?=\.(App|ico)\b)", string.Empty);
        Assert.False(Regex.IsMatch(rest, @"WalnutDesk|Walnut Desk", RegexOptions.IgnoreCase), "build.sh has its own copy of the product's name");

        // the file is built strictly, as a windowed 64-bit program that asks for address-space randomisation and for no code in data
        foreach (var flag in new[] { "-std=c11", "-Wall", "-Wextra", "-Werror", "-pedantic", "-municode", "-mwindows", "-static", "--dynamicbase", "--nxcompat", "--high-entropy-va" })
            Assert.Contains(flag, code);

        // and read back: the checks that refuse to finish
        foreach (var library in new[] { "ws2_32.dll", "wininet.dll", "winhttp.dll", "urlmon.dll", "crypt32.dll" }) Assert.Contains(library, code);
        foreach (var pattern in new[] { "'^CreateProcess'", "'^ShellExecute'", "'^WinExec$'", "^Reg(Set|Create|Delete|Save|Load|Restore)", "^(WinHttp|Internet|URLDownload|socket|connect|send|recv|WSA)", "^(SetEnvironmentVariable|SetCurrentDirectory)" })
            Assert.Contains(pattern, code);
        Assert.Contains("pei-x86-64", code);
        Assert.Contains("0x160", code);
        Assert.True(Regex.Matches(code, @"exit 3").Count >= 5, "build.sh should end with exit code 3 for each of its read-back checks");

        // everything the resource file asks to be filled in is filled in
        var resource = string.Join("\n", RepositoryFiles.Read(Folder + "launcher.rc.in").Split('\n').Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)));
        Assert.NotEmpty(Regex.Matches(resource, @"@[A-Z_]+@"));
        foreach (var placeholder in Regex.Matches(resource, @"@[A-Z_]+@").Select(m => m.Value).Distinct())
            Assert.True(code.Contains(placeholder + "|", StringComparison.Ordinal), "build.sh does not fill in " + placeholder);
    }

    [Fact]
    public void The_test_build_script_tries_the_launcher_first_and_labels_the_zip_for_what_it_is()
    {
        var script = RepositoryFiles.Read(Folder + "make-test-build.sh");
        var code = string.Join("\n", script.Split('\n').Where(l => !l.TrimStart().StartsWith('#')));

        // the self-test runs on the very file that is packed, and a failure stops the packing
        Assert.Contains("selftest.sh\" \"$work/launcher/$exe.exe\"", code);
        Assert.Contains("exit 4", code);
        Assert.DoesNotContain("fake_hostfxr", code);

        // framework-dependent, and plainly a test build
        Assert.Contains("UseAppHost=false", code);
        Assert.DoesNotContain("--self-contained", code);
        Assert.Contains("-win-x64-test-build", code);
        Assert.Contains("portable.flag", code);
        Assert.Contains("Never run on Windows", code);
        Assert.Contains("SHA256SUMS.txt", code);
        Assert.Contains("READ-ME-FIRST.txt", code);

        // the product's name is not written out a second time here either
        var rest = Regex.Replace(code, @"WalnutDesk(?=\.(App)\b)", string.Empty);
        Assert.False(Regex.IsMatch(rest, @"WalnutDesk|Walnut Desk", RegexOptions.IgnoreCase), "make-test-build.sh has its own copy of the product's name");

        // the note the person reads: what is needed, how to start, and every way back to the normal desktop
        var note = RepositoryFiles.Read(Folder + "READ-ME-FIRST.txt.in");
        foreach (var placeholder in Regex.Matches(note, @"@[A-Z_]+@").Select(m => m.Value).Distinct())
            Assert.Contains(placeholder, new[] { "@PRODUCT@", "@VERSION@", "@EXE@" });
        foreach (var phrase in new[] { ".NET 10 Runtime", "winget install Microsoft.DotNet.Runtime.10", "Windows protected your PC", "--restore-windows", "Escape", "Put the desk away", "Task Manager", "portable.flag", "makes no network", "never replaces", "antivirus off" })
            Assert.True(note.Contains(phrase, StringComparison.OrdinalIgnoreCase), "READ-ME-FIRST.txt.in no longer says: " + phrase);
        // each placeholder is replaced by the script that builds the note
        foreach (var key in new[] { "@PRODUCT@", "@VERSION@", "@EXE@" }) Assert.Contains("'" + key + "'", code);
    }

    [Fact]
    public void The_reader_of_C_source_takes_out_comments_and_empties_strings()
    {
        var text = "int a; /* CreateProcessW( */ // system(\nconst wchar_t *p = L\"http://x \\\" system(\"; char q = '\"'; int b; /* two\nlines */ int c;\n";
        var visible = CSource.WithoutComments(text);
        Assert.DoesNotContain("CreateProcessW", visible);
        Assert.Equal(text.Count(c => c == '\n'), visible.Count(c => c == '\n'));
        Assert.Contains("L\"http://x \\\" system(\"", visible);       // a // inside a string is not a comment, and an escaped quote does not end it
        Assert.Contains("'\"'", visible);                              // a quote inside a character literal does not open a string

        var code = CSource.CodeOnly(text);
        Assert.DoesNotContain("system", code);
        Assert.Contains("L\"\"", code);
        Assert.Contains("int b;", code);
        Assert.Contains("int c;", code);
        Assert.Equal(new[] { "http://x \\\" system(" }, CSource.Strings(text).ToArray());
    }

    [Fact]
    public void The_reader_of_C_source_finds_calls_and_tells_the_files_own_functions_apart()
    {
        var text = "typedef int(__cdecl *Entry)(int a);\nstatic BOOL Mine(const wchar_t *x)\n{\n    return Other(x) && sizeof(int) > 0;\n}\n\nint WINAPI wWinMain(HINSTANCE h)\n{\n    Entry entry;\n    if (Mine(L\"a\")) return entry(1);\n    while (CreateFileW(0)) { }\n    return 0;\n}\n";
        var code = CSource.CodeOnly(text);
        var own = CSource.OwnFunctions(code);
        Assert.Contains("Mine", own);
        Assert.Contains("wWinMain", own);
        Assert.DoesNotContain("Other", own);
        Assert.Equal(new[] { "entry" }, CSource.VariablesOfType(code, "Entry").ToArray());
        var calls = CSource.Calls(code);
        Assert.Contains("Other", calls);
        Assert.Contains("CreateFileW", calls);
        Assert.Equal(2, calls.Count(c => c == "Mine"));
        Assert.Contains("entry", calls);
    }
}

/// <summary>
/// The GitHub Actions file (.github/workflows/windows-build.yml) that builds the official packages on a GitHub-hosted Windows machine, checked as text. It has never been run: these tests
/// keep it to what it says it is, which is a read-only build that runs the repository's own scripts and leaves its files on the run's page.
/// </summary>
public class GitHubWorkflowTests
{
    private const string Path_ = ".github/workflows/windows-build.yml";

    private static string Text => RepositoryFiles.Read(Path_);

    private static List<string> Lines() => Text.Replace("\r", string.Empty).Split('\n').Where(l => l.Trim().Length > 0 && !l.TrimStart().StartsWith('#')).ToList();

    private static List<string> Values(string key) =>
        Lines().Select(l => Regex.Match(l, @"^\s*(?:-\s+)?" + Regex.Escape(key) + @":\s*(.+?)\s*$")).Where(m => m.Success).Select(m => m.Groups[1].Value).ToList();

    [Fact]
    public void The_workflow_is_there_and_says_that_it_has_never_been_run()
    {
        Assert.True(RepositoryFiles.Exists(Path_));
        var first = Text.Split('\n')[0];
        Assert.True(first.Contains("STATUS:", StringComparison.Ordinal) && first.Contains("never been run", StringComparison.Ordinal),
            "the workflow should start with a STATUS line saying that it has never been run; remove it only when it has been, on GitHub.");
    }

    [Fact]
    public void The_workflow_can_only_read_the_repository_and_only_starts_when_someone_asks_for_it()
    {
        var lines = Lines();
        Assert.Equal(1, lines.Count(l => l.TrimStart().StartsWith("permissions:", StringComparison.Ordinal)));
        var at = lines.FindIndex(l => l == "permissions:");
        Assert.True(at >= 0, "permissions: should be set once, at the top");
        Assert.Equal("  contents: read", lines[at + 1]);
        Assert.False(lines.Skip(at + 2).Take(1).Any(l => l.StartsWith("  ", StringComparison.Ordinal)), "contents: read should be the only permission");
        Assert.DoesNotContain(lines, l => Regex.IsMatch(l, @":\s*(write|write-all)\b|id-token|pull-requests:|security-events", RegexOptions.IgnoreCase));

        // the triggers: a button, and a pushed version tag. Nothing that a stranger can start (pull requests, comments, forks), and nothing on a timer.
        var on = lines.FindIndex(l => l == "on:");
        var after = lines.FindIndex(on + 1, l => !l.StartsWith(' '));
        var triggers = lines.Skip(on + 1).Take(after - on - 1).Select(l => l.Trim()).ToList();
        Assert.Equal(new[] { "workflow_dispatch:", "push:", "tags:", "- 'v*'" }, triggers);
    }

    [Fact]
    public void The_workflow_runs_only_the_repositorys_own_scripts_and_three_actions_from_GitHub()
    {
        var allowedActions = new[] { "actions/checkout@v4", "actions/setup-dotnet@v4", "actions/upload-artifact@v4" };
        var uses = Values("uses");
        Assert.NotEmpty(uses);
        Assert.All(uses, u => Assert.Contains(u, allowedActions));

        var allowedCommands = new[] { "./scripts/package.ps1 -SkipSetupExe", "./scripts/package.ps1", "./scripts/test.ps1", "choco install innosetup --no-progress -y" };
        var runs = Values("run");
        Assert.NotEmpty(runs);
        Assert.All(runs, r => Assert.Contains(r, allowedCommands));
        foreach (var script in runs.Where(r => r.StartsWith("./scripts/", StringComparison.Ordinal)).Select(r => r.Split(' ')[0].Substring(2)).Distinct())
            Assert.True(RepositoryFiles.Exists(script), script + " is run by the workflow but is not in the repository");
        Assert.Contains("SkipSetupExe", RepositoryFiles.Read("scripts/package.ps1"));

        // nothing from outside is spliced into a command, and there are no secrets, no downloads, no running of text
        var text = string.Join("\n", Lines());
        Assert.DoesNotContain("${{", text);
        Assert.False(text.Contains("secrets", StringComparison.OrdinalIgnoreCase), "the workflow uses secrets");
        Assert.False(Regex.IsMatch(text, @"\b(curl|wget|iwr|irm|Invoke-WebRequest|Invoke-RestMethod|Invoke-Expression|iex|DownloadString|DownloadFile)\b", RegexOptions.IgnoreCase), "the workflow downloads or runs text");
        Assert.DoesNotContain("pull_request", text);
        Assert.DoesNotContain("self-hosted", text);
        Assert.DoesNotContain("workflow_run", text);

        // every machine is one of GitHub's own, and every checkout leaves no credentials behind in the folder
        Assert.All(Values("runs-on"), r => Assert.Equal("windows-latest", r));
        Assert.Equal(uses.Count(u => u == "actions/checkout@v4"), Lines().Count(l => l.Trim() == "persist-credentials: false"));
        Assert.Equal(Values("runs-on").Count, Values("timeout-minutes").Count);
    }

    [Fact]
    public void The_optional_installer_job_cannot_fail_the_run_and_is_the_only_one_that_installs_anything()
    {
        var lines = Lines();
        var installerStart = lines.FindIndex(l => l == "  installer:");
        Assert.True(installerStart > 0, "the installer job was not found");
        var inInstaller = lines.Skip(installerStart).ToList();
        Assert.Contains("    continue-on-error: true", inInstaller);
        var beforeInstaller = lines.Take(installerStart);
        Assert.DoesNotContain(beforeInstaller, l => l.Contains("choco", StringComparison.Ordinal));
        Assert.Equal(1, lines.Count(l => l.Contains("choco", StringComparison.Ordinal)));
        // the other two jobs do not depend on it, or on each other, so one failing does not stop the others from leaving their files
        Assert.DoesNotContain(lines, l => l.TrimStart().StartsWith("needs:", StringComparison.Ordinal));
    }

    [Fact]
    public void The_workflow_collects_the_files_that_the_scripts_write()
    {
        var package = RepositoryFiles.Read("scripts/package.ps1");
        var test = RepositoryFiles.Read("scripts/test.ps1");
        var text = Text;
        Assert.Contains("artifacts\\package", package);
        Assert.Contains("artifacts\\test-results", test);
        Assert.Contains("SHA256SUMS.txt", package);
        Assert.Contains("trx;LogFileName=", test);
        Assert.Contains("-setup.exe", package);
        Assert.Contains("artifacts/package/*.zip", text);
        Assert.Contains("artifacts/package/SHA256SUMS.txt", text);
        Assert.Contains("artifacts/test-results/*.trx", text);
        Assert.Contains("artifacts/package/*-setup.exe", text);
        // the results are kept even when a test fails, which is when they are wanted
        var upload = text.IndexOf("artifacts/test-results", StringComparison.Ordinal);
        Assert.Contains("if: always()", text.Substring(Math.Max(0, upload - 200), 200));
    }
}
