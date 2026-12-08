using WalnutDesk.Core.Apps;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Windows;
using WalnutDesk.TestSupport;
using WalnutDesk.WindowsInterop.Win32;

namespace WalnutDesk.WindowsInterop.Tests;

/// <summary>
/// How programs are found and started, as far as it can be checked without a Windows Start Menu: what is left out of the list, how two copies of one program are
/// merged, how a web-style shortcut is read, and that nothing outside the Start Menu is ever started from the bookshelf. (Reading the real Start Menu, shortcut
/// targets and icons needs Windows and is not tested here.)
/// </summary>
public class AppSourceTests
{
    private static Win32AppSource Source() => new(new FakeScheduler(), NullLog.Instance);

    [Theory]
    [InlineData("Uninstall Notepad++")]
    [InlineData("uninstall")]
    [InlineData("Remove Old Drivers")]
    [InlineData("Game Uninstaller")]
    [InlineData("Readme")]
    [InlineData("Read Me")]
    [InlineData("HELP")]
    [InlineData("License")]
    [InlineData("Release Notes")]
    [InlineData("desktop")]
    public void Links_that_are_not_programs_are_left_out_of_the_list(string name)
    {
        Assert.True(Win32AppSource.IsNoise(name), name + " is not a program");
    }

    [Theory]
    [InlineData("Notepad")]
    [InlineData("Help Desk Tool")]
    [InlineData("Removeable Drive Manager")]
    [InlineData("Licensing Assistant")]
    [InlineData("Readmore")]
    public void Names_that_only_start_like_noise_are_programs(string name)
    {
        Assert.False(Win32AppSource.IsNoise(name), name + " is a program");
    }

    [Fact]
    public void The_start_menu_folder_of_a_shortcut_is_its_path_below_the_root()
    {
        using var temp = new TempFolder();
        var root = Path.Combine(temp.Path, "Programs");
        Assert.Equal(string.Empty, Win32AppSource.FolderOf(root, Path.Combine(root, "Notepad.lnk")));
        Assert.Equal("Games", Win32AppSource.FolderOf(root, Path.Combine(root, "Games", "Solitaire.lnk")));
        Assert.Equal(Path.Combine("Windows Accessories", "More"), Win32AppSource.FolderOf(root, Path.Combine(root, "Windows Accessories", "More", "Paint.lnk")));
    }

    private static string UrlFile(TempFolder temp, string name, params string[] lines)
    {
        var path = Path.Combine(temp.Path, name + ".url");
        File.WriteAllLines(path, lines);
        return path;
    }

    [Fact]
    public void A_link_another_program_handles_is_a_way_to_start_that_program()
    {
        using var temp = new TempFolder();
        var path = UrlFile(temp, "Portal", "[InternetShortcut]", "URL=steam://rungameid/400", "IconIndex=0");

        var entry = Win32AppSource.FromInternetShortcut(temp.Path, path);

        Assert.NotNull(entry);
        Assert.Equal("Portal", entry!.Name);
        Assert.Equal("steam://rungameid/400", entry.Target);
        Assert.Equal(AppKind.Url, entry.Kind);
        Assert.Equal(path, entry.Id);
    }

    [Theory]
    [InlineData("URL=https://example.com/")]
    [InlineData("URL=http://example.com/")]
    [InlineData("url=HTTPS://EXAMPLE.COM/")]
    [InlineData("URL=")]
    [InlineData("IconIndex=0")]
    public void A_link_to_a_web_page_or_to_nothing_is_not_a_program(string line)
    {
        using var temp = new TempFolder();
        var path = UrlFile(temp, "Site", "[InternetShortcut]", line);
        Assert.Null(Win32AppSource.FromInternetShortcut(temp.Path, path));
    }

    [Fact]
    public void A_link_that_cannot_be_read_or_is_noise_is_skipped_without_a_failure()
    {
        using var temp = new TempFolder();
        Assert.Null(Win32AppSource.FromInternetShortcut(temp.Path, Path.Combine(temp.Path, "Missing.url")));
        var noise = UrlFile(temp, "Uninstall Thing", "[InternetShortcut]", "URL=thing://uninstall");
        Assert.Null(Win32AppSource.FromInternetShortcut(temp.Path, noise));
    }

    [Fact]
    public void A_program_found_twice_is_listed_once_and_a_packaged_app_with_the_name_of_a_shortcut_is_the_same_program()
    {
        var entries = new List<AppEntry>
        {
            new(@"C:\Users\me\Start\Notepad.lnk", "Notepad", @"C:\Windows\notepad.exe", AppKind.Shortcut, string.Empty),
            new(@"C:\ProgramData\Start\Notepad.lnk", "Notepad", @"C:\Windows\notepad.exe", AppKind.Shortcut, string.Empty),
            new(@"C:\ProgramData\Start\Paint.lnk", "Paint", @"C:\Windows\mspaint.exe", AppKind.Shortcut, string.Empty),
            new(@"shell:AppsFolder\Microsoft.Edge!App", "paint", "Microsoft.Paint!App", AppKind.Packaged, string.Empty),
            new(@"shell:AppsFolder\Microsoft.Calc!App", "Calculator", "Microsoft.Calc!App", AppKind.Packaged, string.Empty),
        };

        var listed = Win32AppSource.Deduplicate(entries);

        Assert.Equal(new[] { "Calculator", "Notepad", "Paint" }, listed.Select(e => e.Name).ToArray());
        Assert.Equal(AppKind.Shortcut, listed.Single(e => e.Name == "Paint").Kind);
        Assert.Equal(AppKind.Packaged, listed.Single(e => e.Name == "Calculator").Kind);
    }

    [Theory]
    [InlineData(@"C:\Windows\System32\cmd.exe")]
    [InlineData(@"C:\Users\me\Downloads\setup.exe")]
    [InlineData("notepad")]
    [InlineData("")]
    [InlineData("   ")]
    public void A_shortcut_that_is_not_in_the_start_menu_is_never_started_from_the_bookshelf(string id)
    {
        var result = Source().Launch(new AppEntry(id, "Anything", id, AppKind.Shortcut));
        Assert.Equal(LaunchOutcome.Refused, result.Outcome);
    }

    [Theory]
    [InlineData("Microsoft.Edge!App")]
    [InlineData(@"shell:AppsFolder")]
    [InlineData("shell:AppsFolder\\Evil\r\n!App")]
    public void A_packaged_app_is_only_started_in_the_form_that_discovery_makes(string id)
    {
        var result = Source().Launch(new AppEntry(id, "Anything", "Anything!App", AppKind.Packaged));
        Assert.Equal(LaunchOutcome.Refused, result.Outcome);
    }

    [Theory]
    [InlineData("")]
    [InlineData("tool.exe")]
    [InlineData(@"C:\docs\readme.txt")]
    [InlineData("/abs/readme.txt")]
    [InlineData("/abs/payload.dll")]
    [InlineData("/abs/script.ps1")]
    public void A_path_that_is_not_a_complete_path_to_a_program_or_shortcut_is_refused(string path)
    {
        Assert.Equal(LaunchOutcome.Refused, Source().LaunchPath(path).Outcome);
    }

    [Fact]
    public void A_program_path_that_does_not_exist_is_reported_as_not_found_and_nothing_is_run()
    {
        using var temp = new TempFolder();
        Assert.Equal(LaunchOutcome.NotFound, Source().LaunchPath(Path.Combine(temp.Path, "gone.exe")).Outcome);
    }

    [Fact]
    public void Opening_a_folder_refuses_a_file_and_reports_a_folder_that_is_not_there()
    {
        using var temp = new TempFolder();
        File.WriteAllText(temp.File("a.txt"), "x");
        Assert.Equal(LaunchOutcome.Refused, Source().OpenFolder(temp.File("a.txt")).Outcome);
        Assert.Equal(LaunchOutcome.NotFound, Source().OpenFolder(Path.Combine(temp.Path, "nowhere")).Outcome);
        Assert.Equal(LaunchOutcome.Refused, Source().OpenFolder("relative/folder").Outcome);
        Assert.Equal(LaunchOutcome.Refused, Source().OpenFolder("").Outcome);
    }
}
