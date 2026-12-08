using WalnutDesk.Core.Windows;
using WalnutDesk.Desktop.Startup;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Integration.Tests;

public class StartupArgumentsTests
{
    [Fact]
    public void No_arguments_just_runs_the_desk()
    {
        var plan = StartupArguments.Parse(Array.Empty<string>());
        Assert.Equal(StartMode.Run, plan.Mode);
        Assert.Equal(DeskCommand.None, plan.Command);
        Assert.False(plan.StartHidden);
        Assert.Null(plan.DataFolder);
        Assert.True(plan.IsValid);
    }

    [Theory]
    [InlineData("--show", DeskCommand.ShowDesk)]
    [InlineData("--hide", DeskCommand.HideDesk)]
    [InlineData("--toggle", DeskCommand.ToggleDesk)]
    [InlineData("--drawer", DeskCommand.ToggleDrawer)]
    [InlineData("--bookshelf", DeskCommand.ToggleBookshelf)]
    [InlineData("--post", DeskCommand.TogglePostBox)]
    [InlineData("--panel", DeskCommand.ToggleControlPanel)]
    [InlineData("--memo", DeskCommand.ToggleMemo)]
    [InlineData("--calendar", DeskCommand.ToggleCalendar)]
    [InlineData("--settings", DeskCommand.OpenSettings)]
    [InlineData("--quit", DeskCommand.Quit)]
    public void Each_command_word_names_one_of_the_desks_own_commands(string arg, DeskCommand expected)
    {
        var plan = StartupArguments.Parse(new[] { arg });
        Assert.Equal(expected, plan.Command);
        Assert.True(plan.IsValid);
    }

    [Fact]
    public void Restore_windows_is_its_own_mode_so_it_works_when_the_desk_will_not_start()
    {
        var plan = StartupArguments.Parse(new[] { "--restore-windows" });
        Assert.Equal(StartMode.RestoreWindows, plan.Mode);
    }

    [Fact]
    public void A_data_folder_can_be_given_in_both_forms()
    {
        Assert.Equal(@"D:\Portable\Data", StartupArguments.Parse(new[] { "--data", @"D:\Portable\Data" }).DataFolder);
        Assert.Equal(@"D:\Portable\Data", StartupArguments.Parse(new[] { @"--data=D:\Portable\Data" }).DataFolder);
    }

    [Fact]
    public void A_data_option_with_no_folder_is_a_problem()
    {
        Assert.False(StartupArguments.Parse(new[] { "--data" }).IsValid);
        Assert.False(StartupArguments.Parse(new[] { "--data=" }).IsValid);
    }

    [Fact]
    public void The_desk_can_start_put_away()
    {
        Assert.True(StartupArguments.Parse(new[] { "--hidden" }).StartHidden);
        Assert.False(StartupArguments.Parse(new[] { "--hidden" }).AtSignIn);
    }

    [Fact]
    public void Windows_starting_the_desk_at_sign_in_is_known_by_its_flag()
    {
        var plan = StartupArguments.Parse(new[] { "--startup" });
        Assert.True(plan.IsValid);
        Assert.True(plan.AtSignIn);
        Assert.False(plan.StartHidden);
        Assert.Equal(DeskCommand.None, plan.Command);
        Assert.False(StartupArguments.Parse(Array.Empty<string>()).AtSignIn);
    }

    [Theory]
    [InlineData("--help")]
    [InlineData("-h")]
    [InlineData("/?")]
    public void Help_is_asked_for_in_the_usual_ways(string arg)
    {
        Assert.Equal(StartMode.Help, StartupArguments.Parse(new[] { arg }).Mode);
    }

    [Fact]
    public void Version_is_asked_for_with_a_switch()
    {
        Assert.Equal(StartMode.Version, StartupArguments.Parse(new[] { "--version" }).Mode);
    }

    [Theory]
    [InlineData("--format-c")]
    [InlineData("--run")]
    [InlineData("notepad.exe")]
    [InlineData(@"C:\Windows\System32\cmd.exe")]
    [InlineData("--exec=calc")]
    public void Nothing_else_is_accepted_and_nothing_is_ever_run_from_the_command_line(string arg)
    {
        var plan = StartupArguments.Parse(new[] { arg });
        Assert.False(plan.IsValid);
        Assert.Equal(DeskCommand.None, plan.Command);
    }

    [Fact]
    public void The_usage_text_names_every_option()
    {
        foreach (var word in new[] { "--show", "--hide", "--toggle", "--drawer", "--bookshelf", "--post", "--panel", "--memo", "--calendar", "--settings", "--restore-windows", "--quit", "--hidden", "--startup", "--data" })
            Assert.Contains(word, StartupArguments.Usage);
    }
}

public class CommandPipeTests
{
    private static readonly DeskCommand[] All =
    {
        DeskCommand.ShowDesk, DeskCommand.HideDesk, DeskCommand.ToggleDesk, DeskCommand.ToggleDrawer, DeskCommand.ToggleBookshelf, DeskCommand.TogglePostBox,
        DeskCommand.ToggleControlPanel, DeskCommand.ToggleMemo, DeskCommand.ToggleCalendar, DeskCommand.OpenSettings, DeskCommand.RestoreWindows, DeskCommand.Quit,
    };

    [Fact]
    public void Every_command_survives_being_sent_as_a_line()
    {
        foreach (var command in All) Assert.Equal(command, CommandPipe.Decode(CommandPipe.Encode(command)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("show")]
    [InlineData("WALNUTDESK 2 show")]
    [InlineData("WALNUTDESK 1 ")]
    [InlineData("WALNUTDESK 1 SHOW")]
    [InlineData("WALNUTDESK 1 explode")]
    [InlineData("WALNUTDESK 1 show now")]
    [InlineData("WALNUTDESK 1 ..\\..\\evil")]
    [InlineData("WALNUTDESK 1 show\nWALNUTDESK 1 quit")]
    [InlineData("WALNUTDESK 1 cmd.exe")]
    public void Anything_that_is_not_exactly_a_command_is_ignored(string? line)
    {
        Assert.Equal(DeskCommand.None, CommandPipe.Decode(line));
    }

    [Fact]
    public void A_very_long_line_is_ignored()
    {
        Assert.Equal(DeskCommand.None, CommandPipe.Decode("WALNUTDESK 1 " + new string('a', 500)));
    }

    [Fact]
    public void A_command_sent_to_a_running_desk_arrives()
    {
        var name = CommandPipe.NameFor("Test" + Guid.NewGuid().ToString("N"));
        var received = new List<DeskCommand>();
        using var arrived = new ManualResetEventSlim();
        using var server = new CommandPipe.Server(name, c => { lock (received) received.Add(c); arrived.Set(); });
        server.Start();
        Assert.True(Send(name, DeskCommand.ToggleDrawer));
        Assert.True(arrived.Wait(5000));
        lock (received) Assert.Equal(new[] { DeskCommand.ToggleDrawer }, received);
    }

    private static bool Send(string name, DeskCommand command)
    {
        // the server may not be listening yet for a moment
        for (var i = 0; i < 20; i++)
        {
            if (CommandPipe.TrySend(name, command, TimeSpan.FromMilliseconds(500))) return true;
            Thread.Sleep(50);
        }
        return false;
    }

    [Fact]
    public void Sending_when_no_desk_is_running_says_so()
    {
        var name = CommandPipe.NameFor("Nobody" + Guid.NewGuid().ToString("N"));
        Assert.False(CommandPipe.TrySend(name, DeskCommand.ShowDesk, TimeSpan.FromMilliseconds(150)));
        Assert.False(CommandPipe.TrySend(name, DeskCommand.None, TimeSpan.FromMilliseconds(150)));
    }

    [Fact]
    public void Garbage_sent_to_the_pipe_is_ignored_and_the_pipe_keeps_working()
    {
        var name = CommandPipe.NameFor("Garbage" + Guid.NewGuid().ToString("N"));
        var received = new List<DeskCommand>();
        using var arrived = new ManualResetEventSlim();
        var log = new WalnutDesk.Core.IO.MemoryLog();
        using var server = new CommandPipe.Server(name, c => { lock (received) received.Add(c); arrived.Set(); }, log);
        server.Start();
        for (var i = 0; i < 20; i++)
        {
            try
            {
                using var client = new System.IO.Pipes.NamedPipeClientStream(".", name, System.IO.Pipes.PipeDirection.Out, System.IO.Pipes.PipeOptions.CurrentUserOnly);
                client.Connect(500);
                var bytes = System.Text.Encoding.UTF8.GetBytes("cmd /c calc.exe\n");
                client.Write(bytes, 0, bytes.Length);
                break;
            }
            catch (Exception) { Thread.Sleep(50); }
        }
        var sent = Send(name, DeskCommand.ShowDesk);
        var got = arrived.Wait(5000);
        Assert.True(sent && got, "sent=" + sent + " got=" + got + " log=" + string.Join(" | ", log.Snapshot().Select(e => e.Event + ":" + string.Join(",", e.Fields.Select(f => f.Key + "=" + f.Value)))));
        lock (received) Assert.Equal(new[] { DeskCommand.ShowDesk }, received);
    }
}
