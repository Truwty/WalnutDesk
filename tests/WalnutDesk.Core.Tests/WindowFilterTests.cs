using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Windows;

namespace WalnutDesk.Core.Tests;

/// <summary>
/// Which windows get a sheet of paper, one reason at a time. The table in docs/WINDOWS_LIMITATIONS.md ("Windows that get no paper") lists these reasons, and each
/// one of them is a case here, so the document and the program cannot drift apart without a test saying so.
/// </summary>
public class WindowFilterTests
{
    private const uint OwnProcess = 1;
    private const WindowFlags Plain = WindowFlags.Visible | WindowFlags.HasCaption | WindowFlags.Resizable;

    private static WindowInfo Window(WindowFlags flags = Plain, string title = "Notes", string className = "Notepad", uint processId = 100, nint owner = 0, RectI? bounds = null) =>
        new(0x1000, processId, 7, title, className, bounds ?? new RectI(100, 100, 800, 600), flags, owner, 96, 1);

    [Fact]
    public void An_ordinary_program_window_gets_paper()
    {
        Assert.Null(WindowFilter.Reject(Window(), OwnProcess));
        Assert.True(WindowFilter.WantsPaper(Window(), OwnProcess));
    }

    [Fact]
    public void A_maximised_or_topmost_window_still_gets_paper_here_and_the_frame_decides_what_to_draw()
    {
        Assert.Null(WindowFilter.Reject(Window(Plain | WindowFlags.Maximized), OwnProcess));
        Assert.Null(WindowFilter.Reject(Window(Plain | WindowFlags.TopMost), OwnProcess));
    }

    [Fact]
    public void Each_kind_of_window_that_gets_no_paper_is_turned_away_for_its_own_reason()
    {
        var cases = new (string Reason, WindowInfo Window)[]
        {
            ("no-handle", Window() with { Handle = 0 }),
            ("own", Window(processId: OwnProcess)),
            ("shell", Window(className: "Shell_TrayWnd")),
            ("child", Window(Plain | WindowFlags.Child)),
            ("elevated", Window(Plain | WindowFlags.Elevated)),
            ("tool", Window(Plain | WindowFlags.ToolWindow)),
            ("noactivate", Window(Plain | WindowFlags.NoActivate)),
            ("owned", Window(owner: 0x2000)),
            ("cloaked", Window(Plain | WindowFlags.Cloaked)),
            ("click-through", Window(Plain | WindowFlags.LayeredTransparent)),
            ("hidden", Window(WindowFlags.HasCaption)),
            ("no-caption", Window(WindowFlags.Visible)),
            ("tiny", Window(bounds: new RectI(0, 0, 119, 300))),
            ("tiny", Window(bounds: new RectI(0, 0, 300, 59))),
            ("untitled", Window(title: "")),
            ("untitled", Window(title: "   ")),
            ("fullscreen", Window(Plain | WindowFlags.Fullscreen)),
        };
        foreach (var (reason, window) in cases)
        {
            Assert.Equal(reason, WindowFilter.Reject(window, OwnProcess));
            Assert.False(WindowFilter.WantsPaper(window, OwnProcess), $"A window turned away as '{reason}' must not get paper.");
        }
    }

    [Fact]
    public void The_edges_of_what_is_too_small_are_where_the_document_says()
    {
        Assert.Null(WindowFilter.Reject(Window(bounds: new RectI(0, 0, 120, 60)), OwnProcess));
        Assert.Equal("tiny", WindowFilter.Reject(Window(bounds: new RectI(0, 0, 119, 60)), OwnProcess));
        Assert.Equal("tiny", WindowFilter.Reject(Window(bounds: new RectI(0, 0, 120, 59)), OwnProcess));
    }

    [Fact]
    public void A_folded_window_is_small_and_off_screen_and_still_gets_paper_so_it_can_be_unfolded()
    {
        // Windows reports a minimised window as a small rectangle far off the screen
        var folded = Window(Plain | WindowFlags.Minimized, bounds: new RectI(-32000, -32000, 160, 28));
        Assert.Null(WindowFilter.Reject(folded, OwnProcess));
        Assert.Null(WindowFilter.Reject(Window(WindowFlags.HasCaption | WindowFlags.Minimized), OwnProcess));
    }

    [Fact]
    public void Windows_of_the_shell_are_found_by_their_class_names_and_a_program_with_another_class_is_not_one_of_them()
    {
        foreach (var shellClass in new[] { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "#32768", "tooltips_class32", "Windows.UI.Core.CoreWindow", "XamlExplorerHostIslandWindow", "SearchApp", "StartMenuExperienceHost", "MultitaskingViewFrame" })
            Assert.Equal("shell", WindowFilter.Reject(Window(className: shellClass), OwnProcess));
        foreach (var programClass in new[] { "Notepad", "Chrome_WidgetWin_1", "CabinetWClass", "ApplicationFrameWindow", "SunAwtFrame" })
            Assert.Null(WindowFilter.Reject(Window(className: programClass), OwnProcess));
        Assert.Equal("shell", WindowFilter.Reject(Window(className: "progman"), OwnProcess));    // class names are compared without regard to case
    }

    [Fact]
    public void The_desks_own_windows_are_known_by_their_handles_as_well_as_by_their_process()
    {
        var elsewhere = Window(processId: 999);
        Assert.Equal("own", WindowFilter.Reject(elsewhere, OwnProcess, isOwnWindow: h => h == 0x1000));
        Assert.Null(WindowFilter.Reject(elsewhere, OwnProcess, isOwnWindow: h => h == 0x9999));
        Assert.True(WindowFilter.Reject(elsewhere, ownProcessId: 0) is null, "With no process id to compare, only the handle test can tell.");
    }

    [Fact]
    public void When_a_window_has_several_faults_the_most_basic_one_is_given()
    {
        // an elevated full-screen window with no title bar is "elevated": the first thing the person could be told is that Windows would not let the desk touch it
        Assert.Equal("elevated", WindowFilter.Reject(Window(WindowFlags.Visible | WindowFlags.Elevated | WindowFlags.Fullscreen), OwnProcess));
        Assert.Equal("own", WindowFilter.Reject(Window(WindowFlags.Elevated, processId: OwnProcess), OwnProcess));
    }
}
