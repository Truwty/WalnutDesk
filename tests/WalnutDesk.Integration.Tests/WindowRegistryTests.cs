using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Windows;
using WalnutDesk.Desktop.Tracking;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Integration.Tests;

public class WindowRegistryTests
{
    private static readonly RectI Box = new(100, 100, 600, 400);

    private static (FakeWindowSystem Windows, WindowRegistry Registry) Make(uint ownPid = 1, Func<WindowInfo, bool>? excluded = null)
    {
        var windows = new FakeWindowSystem();
        var registry = new WindowRegistry(windows, ownPid, excluded);
        windows.Changed += registry.Apply;
        return (windows, registry);
    }

    [Fact]
    public void A_new_window_is_added_and_is_on_top()
    {
        var (windows, registry) = Make();
        var a = windows.Add("A", Box);
        var b = windows.Add("B", Box);
        Assert.Equal(2, registry.Count);
        Assert.Equal(new[] { b, a }, registry.Order);
    }

    [Fact]
    public void Windows_already_open_are_found_by_a_refresh()
    {
        var windows = new FakeWindowSystem();
        windows.Add("A", Box);
        windows.Add("B", Box);
        var registry = new WindowRegistry(windows, 1);
        registry.Refresh();
        Assert.Equal(2, registry.Count);
    }

    [Fact]
    public void A_closed_window_is_removed()
    {
        var (windows, registry) = Make();
        var removed = new List<nint>();
        registry.Removed += w => removed.Add(w.Handle);
        var a = windows.Add("A", Box);
        windows.Remove(a);
        Assert.Equal(0, registry.Count);
        Assert.Equal(new[] { a }, removed);
    }

    [Fact]
    public void Focus_moves_a_window_to_the_top()
    {
        var (windows, registry) = Make();
        var a = windows.Add("A", Box);
        var b = windows.Add("B", Box);
        windows.Activate(a);
        Assert.Equal(new[] { a, b }, registry.Order);
    }

    [Fact]
    public void Movement_is_reported_with_the_old_and_new_state()
    {
        var (windows, registry) = Make();
        var a = windows.Add("A", Box);
        WindowInfo? before = null, after = null;
        registry.Changed += (o, n) => { before = o; after = n; };
        windows.MoveTo(a, new RectI(300, 300, 600, 400));
        Assert.Equal(Box, before!.Bounds);
        Assert.Equal(new RectI(300, 300, 600, 400), after!.Bounds);
    }

    [Fact]
    public void A_handle_reused_by_another_program_is_a_new_window()
    {
        var (windows, registry) = Make();
        var added = new List<WindowInfo>();
        var removed = new List<WindowInfo>();
        registry.Added += added.Add;
        registry.Removed += removed.Add;
        windows.AddWithHandle(0x5000, "Old", Box, processId: 200);
        // the old window goes away without the registry hearing of it, and Windows gives its number to a window of a different program
        windows.AddWithHandle(0x5000, "New", Box, processId: 300);
        Assert.Equal(2, added.Count);
        Assert.Single(removed);
        Assert.Equal(200u, removed[0].ProcessId);
        Assert.Equal(300u, registry.Get(0x5000)!.ProcessId);
    }

    [Fact]
    public void The_programs_own_windows_are_not_tracked()
    {
        var (windows, registry) = Make(ownPid: 777);
        windows.Add("Mine", Box, processId: 777);
        windows.Add("Theirs", Box, processId: 5);
        Assert.Equal(1, registry.Count);
    }

    [Fact]
    public void Windows_that_get_no_paper_are_not_tracked()
    {
        var (windows, registry) = Make();
        windows.Add("tool", Box, flags: FakeWindowSystem.Normal | WindowFlags.ToolWindow);
        windows.Add("elevated", Box, flags: FakeWindowSystem.Normal | WindowFlags.Elevated);
        windows.Add("taskbar", Box, className: "Shell_TrayWnd");
        windows.Add("untitled", Box, flags: FakeWindowSystem.Normal);
        windows.Modify(windows.Enumerate()[0].Handle, w => w with { Title = "" }, WindowEventKind.TitleChanged);
        windows.Add("tiny", new RectI(0, 0, 40, 20));
        Assert.Equal(0, registry.Count);
    }

    [Fact]
    public void A_minimised_window_stays_tracked()
    {
        var (windows, registry) = Make();
        var a = windows.Add("A", Box);
        windows.Minimize(a);
        Assert.True(registry.Get(a)!.IsMinimized);
    }

    [Fact]
    public void The_exclusion_list_keeps_programs_out()
    {
        var (windows, registry) = Make(excluded: w => w.ProcessId == 42);
        windows.Add("Game", Box, processId: 42);
        windows.Add("Notes", Box, processId: 43);
        Assert.Equal(new[] { "Notes" }, registry.Windows.Select(w => w.Title));
    }

    [Fact]
    public void A_title_change_is_seen()
    {
        var (windows, registry) = Make();
        var a = windows.Add("A", Box);
        windows.Retitle(a, "Renamed");
        Assert.Equal("Renamed", registry.Get(a)!.Title);
    }
}
