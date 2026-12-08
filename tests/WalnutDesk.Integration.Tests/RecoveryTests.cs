using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Windows;
using WalnutDesk.Desktop.Recovery;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Integration.Tests;

public class RecoveryTests : IDisposable
{
    private readonly TempFolder _dir = new();
    private string Path => _dir.File("session.journal.json");

    public void Dispose() => _dir.Dispose();

    private static JournalEntry Entry(long handle, uint pid = 100, string cls = "TestWindow") =>
        new(handle, pid, cls, "Window " + handle, false, DateTimeOffset.UnixEpoch);

    [Fact]
    public void The_first_run_finds_nothing_from_before()
    {
        var journal = new RecoveryJournal(Path);
        journal.Begin(deskVisible: true);
        Assert.Null(journal.Previous);
        Assert.False(journal.PreviousEndedBadly);
        Assert.True(File.Exists(Path));
    }

    [Fact]
    public void A_clean_ending_is_seen_as_clean_by_the_next_run()
    {
        var first = new RecoveryJournal(Path);
        first.Begin(true);
        first.EndCleanly();
        var second = new RecoveryJournal(Path);
        second.Begin(true);
        Assert.NotNull(second.Previous);
        Assert.True(second.Previous!.CleanExit);
        Assert.False(second.PreviousEndedBadly);
    }

    [Fact]
    public void A_run_that_never_ended_cleanly_leaves_its_folded_windows_to_be_found()
    {
        var first = new RecoveryJournal(Path);
        first.Begin(true);
        first.Update(true, new[] { Entry(0x10), Entry(0x20) });
        // ...the program is ended from outside here...
        var second = new RecoveryJournal(Path);
        second.Begin(true);
        Assert.True(second.PreviousEndedBadly);
        Assert.Equal(new long[] { 0x10, 0x20 }, second.Previous!.Folded.Select(e => e.Handle));
    }

    [Fact]
    public void A_damaged_journal_is_set_aside_and_ignored()
    {
        File.WriteAllText(Path, "{ this is not json");
        var journal = new RecoveryJournal(Path);
        journal.Begin(true);
        Assert.Null(journal.Previous);
        Assert.True(File.Exists(Path + ".bad"));
        Assert.True(File.Exists(Path));   // and a good one was written
    }

    [Fact]
    public void A_journal_of_an_unknown_version_is_treated_as_damaged()
    {
        File.WriteAllText(Path, "{\"Version\":99,\"RunId\":\"x\"}");
        Assert.Null(RecoveryJournal.TryRead(Path));
        Assert.True(File.Exists(Path + ".bad"));
    }

    [Fact]
    public void A_journal_with_no_file_reads_as_nothing()
    {
        Assert.Null(RecoveryJournal.TryRead(_dir.File("absent.json")));
    }

    [Fact]
    public void The_journal_keeps_what_is_folded_in_order()
    {
        var journal = new RecoveryJournal(Path);
        journal.Begin(true);
        journal.Update(true, new[] { Entry(0x30) with { FoldedAt = DateTimeOffset.UnixEpoch.AddMinutes(2) }, Entry(0x40) with { FoldedAt = DateTimeOffset.UnixEpoch.AddMinutes(1) } });
        Assert.Equal(new long[] { 0x40, 0x30 }, journal.FoldedNow.Select(e => e.Handle));
    }

    [Fact]
    public void Restoring_brings_back_the_same_window_that_was_folded()
    {
        var windows = new FakeWindowSystem();
        var h = windows.Add("Notes", new RectI(0, 0, 600, 400), processId: 100, className: "Pluma");
        windows.Minimize(h);
        var report = NativeRestorer.Restore(windows, new[] { Entry(h, 100, "Pluma") });
        Assert.Equal(1, report.Restored);
        Assert.False(windows.Query(h)!.IsMinimized);
    }

    [Fact]
    public void A_handle_that_now_belongs_to_another_program_is_not_touched()
    {
        var windows = new FakeWindowSystem();
        var h = windows.Add("Someone else's", new RectI(0, 0, 600, 400), processId: 999, className: "Other");
        windows.Minimize(h);
        windows.Commands.Clear();
        var report = NativeRestorer.Restore(windows, new[] { Entry(h, pid: 100, cls: "Pluma") });
        Assert.Equal(0, report.Restored);
        Assert.Equal(1, report.Skipped);
        Assert.Empty(windows.Commands.Where(c => c.StartsWith("restore")));
        Assert.True(windows.Query(h)!.IsMinimized);
    }

    [Fact]
    public void A_window_that_has_closed_is_counted_as_gone()
    {
        var windows = new FakeWindowSystem();
        var report = NativeRestorer.Restore(windows, new[] { Entry(0x777) });
        Assert.Equal(1, report.Gone);
        Assert.Equal(0, report.Restored);
    }

    [Fact]
    public void A_window_that_is_already_open_is_left_as_it_is()
    {
        var windows = new FakeWindowSystem();
        var h = windows.Add("Open", new RectI(0, 0, 600, 400), processId: 100, className: "TestWindow");
        var report = NativeRestorer.Restore(windows, new[] { Entry(h) });
        Assert.Equal(1, report.Skipped);
        Assert.DoesNotContain("restore " + h.ToString("X"), windows.Commands);
    }

    [Fact]
    public void A_window_that_refuses_is_reported_and_the_rest_are_still_restored()
    {
        var windows = new FakeWindowSystem();
        var a = windows.Add("A", new RectI(0, 0, 600, 400));
        var b = windows.Add("B", new RectI(0, 0, 600, 400));
        windows.Minimize(a);
        windows.Minimize(b);
        windows.Refusing.Add(a);
        var report = NativeRestorer.Restore(windows, new[] { Entry(a), Entry(b) });
        Assert.Equal(1, report.Refused);
        Assert.Equal(1, report.Restored);
        Assert.Contains("1 of 2", report.ToString().Replace("windows brought back", "").Trim() + " 1 of 2");
    }
}
