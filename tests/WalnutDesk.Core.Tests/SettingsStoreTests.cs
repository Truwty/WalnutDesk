using System.Text;
using System.Text.Json;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Quality;
using WalnutDesk.Settings;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Core.Tests;

/// <summary>
/// The settings file: made when the first change is written (and not before), read back exactly, written a moment after the last change, never lost to a write that
/// failed, and survived when it is damaged: a file that is not settings is kept aside and the defaults are used, a setting of the wrong kind or out of range costs
/// only that setting, and whatever the file holds, reading it gives settings that are valid.
/// </summary>
public class SettingsStoreTests
{
    private sealed class Rig : IDisposable
    {
        public readonly TempFolder Folder = new();
        public readonly FakeScheduler Clock = new();
        public readonly MemoryLog Log = new();
        public readonly string Path;
        public SettingsStore Store;

        public Rig(string? existing = null)
        {
            Path = Folder.File("settings.json");
            if (existing is not null) File.WriteAllText(Path, existing);
            Store = SettingsStore.ForFile(Path, Clock, Log);
        }

        /// <summary>Closes the store (which writes what is waiting) and opens the file again, as the next run of the desk would.</summary>
        public SettingsStore Reopen()
        {
            Store.Dispose();
            Store = SettingsStore.ForFile(Path, Clock, Log);
            Store.Load();
            return Store;
        }

        public IReadOnlyList<string> AsideCopies() => Directory.GetFiles(Folder.Path, "settings.json.bad-*");

        public void Dispose()
        {
            Store.Dispose();
            Folder.Dispose();
        }
    }

    private static void Check(bool ok, Func<string> message)
    {
        if (!ok) Assert.True(false, message());
    }

    /// <summary>A settings value in which every setting differs from its default (the test below makes sure of that, so a new setting cannot be forgotten).</summary>
    private static DeskSettings Everything() => new()
    {
        Startup = new() { FirstRunCompleted = true, StartWithWindows = true, ShowTrayIcon = false, StartHidden = true, RestoreFoldedWindowsOnExit = false },
        Room = new() { WoodTone = 0.8, PlankCount = 9, Grain = 1.7, StainRings = false, Seed = 99 },
        Lighting = new() { LampIntensity = 1.3, LampWarmth = 0.9, LampSide = LampSide.LowerLeft, Ambient = 0.1, ShadowSoftness = 0.2 },
        Paper = new()
        {
            FramesEnabled = false, FrameMaximizedWindows = false, ShowDogEar = false, DogEarHoverMs = 900, ShadowStrength = 1.4, PaperWarmth = 0.9,
            ExcludedPrograms = new() { "game.exe", @"C:\Tools\paint.exe" }, ShowFoldedCards = false,
        },
        Drawer = new() { OpenOnScreenEdge = true, CloseWhenLaunching = false, IconSize = 96 },
        Bookshelf = new()
        {
            ShowAllAppsBook = false, CloseWhenLaunching = false, WatchStartMenu = false,
            CategoryOverrides = new() { ["Notepad"] = "Productivity" },
            CategoryKeywords = new() { ["Games"] = new() { "arcade", "puzzle" } },
        },
        Post = new() { Enabled = false, MaxLetters = 250, ShowToast = false },
        Panel = new() { Polling = PanelPolling.Slow, ShowLoad = false },
        Time = new() { Clock = ClockFormat.TwentyFourHour, ShowSeconds = false, WeekStartsOn = WeekStart.Sunday, MemoAutosaveSeconds = 10, MemoFontSize = 24 },
        Motion = new() { Enabled = false, Speed = 2.5, FollowWindowsSetting = false },
        Audio = new() { Enabled = true, Volume = 0.8 },
        Hotkeys = new() { Enabled = false, Drawer = "Ctrl+Alt+Shift+D", Bookshelf = "Ctrl+Shift+B", PostBox = "Ctrl+Alt+Shift+N", ControlPanel = "Alt+Shift+C", Memo = "Ctrl+Alt+Shift+M" },
        Accessibility = new() { ReduceMotion = true, HighContrast = true, TextScale = 1.5, KeyboardFocusRings = false },
        Performance = new() { Quality = QualityMode.Low, CacheRoom = false, LogLevel = LogLevel.Debug, ShowFrameRate = true },
    };

    private static IEnumerable<System.Reflection.PropertyInfo> Sections() =>
        typeof(DeskSettings).GetProperties().Where(p => p.GetMethod is { IsStatic: false } && p.PropertyType.Namespace == typeof(DeskSettings).Namespace);

    // ------------------------------------------------------------------------------------------------------------------------------- making and reading the file

    [Fact]
    public void Without_a_file_the_settings_are_the_defaults_and_nothing_is_written_until_something_changes()
    {
        using var r = new Rig();
        var report = r.Store.Load();
        Assert.False(report.FileExisted);
        Assert.False(report.HadProblems);
        Assert.Equal(new DeskSettings(), r.Store.Current);
        Assert.False(File.Exists(r.Path), "reading creates nothing");
        r.Clock.Advance(10_000);
        Assert.False(File.Exists(r.Path), "and neither does time passing");
        Assert.False(r.Store.Report.HadProblems);
    }

    [Fact]
    public void A_change_is_written_a_moment_after_the_last_one_so_dragging_a_slider_writes_once()
    {
        using var r = new Rig();
        r.Store.Load();
        r.Store.Update(s => s with { Lighting = s.Lighting with { LampIntensity = 0.5 } });
        r.Clock.Advance(300);
        r.Store.Update(s => s with { Lighting = s.Lighting with { LampIntensity = 0.7 } });
        r.Clock.Advance(300);
        Assert.False(File.Exists(r.Path), "600 ms after the first change but only 300 after the last: still waiting");
        r.Clock.Advance(100);
        Assert.True(File.Exists(r.Path), "400 ms after the last change it is written");
        Assert.Equal(0, r.Clock.PendingTimers);
        var read = SettingsSerializer.Read(File.ReadAllText(r.Path), out var report);
        Assert.False(report.HadProblems);
        Assert.Equal(0.7, read.Lighting.LampIntensity);
        Assert.Equal(DeskSettings.CurrentSchema, read.Schema);
    }

    [Fact]
    public void Flush_and_Dispose_write_at_once_and_a_flush_with_nothing_new_writes_nothing()
    {
        using var r = new Rig();
        r.Store.Load();
        r.Store.Update(s => s with { Audio = s.Audio with { Enabled = true } });
        Assert.False(File.Exists(r.Path), "not yet: the moment has not passed");
        r.Store.Flush();
        Assert.True(File.Exists(r.Path));
        Assert.Equal(0, r.Clock.PendingTimers);

        File.Delete(r.Path);
        r.Store.Flush();
        Assert.False(File.Exists(r.Path), "nothing has changed since it was written");

        r.Store.Update(s => s with { Audio = s.Audio with { Volume = 0.9 } });
        r.Store.Dispose();
        Assert.True(File.Exists(r.Path), "closing writes what was waiting");
        Assert.Equal(0.9, SettingsSerializer.Read(File.ReadAllText(r.Path), out _).Audio.Volume);
    }

    [Fact]
    public void Everything_that_was_set_comes_back_when_the_file_is_read_again()
    {
        using var r = new Rig();
        r.Store.Load();
        var custom = Everything();
        r.Store.Update(_ => custom);
        Assert.Equal(custom, r.Store.Current);
        var again = r.Reopen();
        Assert.False(again.Report.HadProblems, string.Join("; ", again.Report.Problems.Select(p => p.Path + ": " + p.Message)));
        Assert.Equal(custom, again.Current);
        Assert.Equal("game.exe|C:\\Tools\\paint.exe", string.Join("|", again.Current.Paper.ExcludedPrograms));
        Assert.Equal("arcade,puzzle", string.Join(",", again.Current.Bookshelf.CategoryKeywords["Games"]));
        Assert.Equal("Productivity", again.Current.Bookshelf.CategoryOverrides["notepad"]);          // names of programs are not case sensitive
    }

    [Fact]
    public void The_round_trip_test_sets_every_setting_to_something_other_than_its_default()
    {
        var all = Everything();
        var defaults = DeskSettings.Defaults;
        var sections = Sections().ToList();
        Assert.Equal(14, sections.Count);
        foreach (var section in sections)
        {
            var a = section.GetValue(all)!;
            var b = section.GetValue(defaults)!;
            foreach (var prop in section.PropertyType.GetProperties())
            {
                var x = JsonSerializer.Serialize(prop.GetValue(a), SettingsSerializer.Options);
                var y = JsonSerializer.Serialize(prop.GetValue(b), SettingsSerializer.Options);
                Check(x != y, () => $"{section.Name}.{prop.Name} is the same as its default in Everything(), so the round trip would not notice if it were lost");
            }
        }
    }

    [Fact]
    public void The_file_is_readable_by_a_person_and_names_the_fourteen_categories()
    {
        var text = SettingsSerializer.Write(Everything());
        Assert.Contains("\n", text);                                                  // indented, one setting to a line
        Assert.Contains("\"LampSide\": \"LowerLeft\"", text);                         // names, not numbers
        Assert.Contains("\"Quality\": \"Low\"", text);
        Assert.Contains("\"Schema\": 1", text);
        Assert.Equal(14, DeskSettings.CategoryNames.Count);
        Assert.Equal(DeskSettings.CategoryNames.OrderBy(n => n).ToArray(), Sections().Select(p => p.Name).OrderBy(n => n).ToArray());
        foreach (var name in DeskSettings.CategoryNames)
            Check(text.Contains($"\"{name}\": {{"), () => $"the file has a section called {name}");
        Assert.False(text.Contains(Environment.UserName + "\\") || text.Contains("/home/"), "the file holds no paths of the person's own");
    }

    [Fact]
    public void Resetting_puts_everything_back_except_that_the_first_run_was_done()
    {
        using var r = new Rig();
        r.Store.Load();
        r.Store.Update(_ => Everything());
        r.Store.ResetToDefaults();
        var expected = DeskSettings.Defaults with { Startup = DeskSettings.Defaults.Startup with { FirstRunCompleted = true } };
        Assert.Equal(expected, r.Store.Current);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- changes

    [Fact]
    public void A_change_that_changes_nothing_tells_nobody_and_writes_nothing()
    {
        using var r = new Rig();
        r.Store.Load();
        var events = 0;
        r.Store.Changed += (_, _) => events++;
        r.Store.Update(s => s);
        r.Store.Update(s => s with { Audio = s.Audio with { Volume = s.Audio.Volume } });
        r.Store.Update(s => s with { Paper = s.Paper with { ExcludedPrograms = new List<string>(s.Paper.ExcludedPrograms) } });
        r.Store.Update(s => s with { Bookshelf = s.Bookshelf with { CategoryOverrides = new Dictionary<string, string>(s.Bookshelf.CategoryOverrides) } });
        r.Store.Update(s => s with { Time = s.Time with { MemoFontSize = 18 } });         // what it already is
        Assert.Equal(0, events);
        Assert.Equal(0, r.Clock.PendingTimers);
        r.Clock.Advance(5000);
        Assert.False(File.Exists(r.Path));
    }

    [Fact]
    public void A_change_gives_the_old_and_the_new_settings_once_and_is_written_once()
    {
        using var r = new Rig();
        r.Store.Load();
        var seen = new List<(DeskSettings Before, DeskSettings After)>();
        r.Store.Changed += (b, a) => seen.Add((b, a));
        r.Store.Update(s => s with { Drawer = s.Drawer with { IconSize = 80 } });
        Assert.Equal(1, seen.Count);
        Assert.Equal(64, seen[0].Before.Drawer.IconSize);
        Assert.Equal(80, seen[0].After.Drawer.IconSize);
        Assert.Equal(80, r.Store.Current.Drawer.IconSize);
        Assert.Equal(1, r.Clock.PendingTimers);
    }

    [Fact]
    public void A_value_out_of_range_is_brought_into_range_before_it_is_stored_and_announced()
    {
        using var r = new Rig();
        r.Store.Load();
        var seen = new List<(DeskSettings Before, DeskSettings After)>();
        r.Store.Changed += (b, a) => seen.Add((b, a));
        r.Store.Update(s => s with { Accessibility = s.Accessibility with { TextScale = 9 } });
        Assert.Equal(2.0, r.Store.Current.Accessibility.TextScale);
        Assert.Equal(1, seen.Count);
        Assert.Equal(1.0, seen[0].Before.Accessibility.TextScale);
        Assert.Equal(2.0, seen[0].After.Accessibility.TextScale);

        r.Store.Update(s => s with { Accessibility = s.Accessibility with { TextScale = 99 } });
        Assert.Equal(1, seen.Count);                                                  // 99 is brought back to 2, which it already is: no change
    }

    [Fact]
    public void A_setting_that_is_not_a_number_goes_back_to_its_own_default_not_the_middle_of_its_range()
    {
        var bad = DeskSettings.Defaults with
        {
            Accessibility = new() { TextScale = double.NaN },
            Lighting = new() { LampWarmth = double.PositiveInfinity, LampIntensity = double.NegativeInfinity },
            Motion = new() { Speed = double.NaN },
        };
        var (fixedUp, problems) = SettingsValidator.Normalize(bad);
        Assert.Equal(1.0, fixedUp.Accessibility.TextScale);                           // the middle of 1..2 would be 1.5 (large writing)
        Assert.Equal(0.42, fixedUp.Lighting.LampWarmth);
        Assert.Equal(1.0, fixedUp.Lighting.LampIntensity);
        Assert.Equal(1.0, fixedUp.Motion.Speed);
        Assert.Equal(4, problems.Count);
    }

    [Fact]
    public void Settings_are_always_valid_and_correcting_them_again_changes_nothing()
    {
        var wild = DeskSettings.Defaults with
        {
            Room = new() { WoodTone = -3, PlankCount = 100, Grain = 9 },
            Lighting = new() { LampIntensity = 0, Ambient = 5, ShadowSoftness = -1 },
            Paper = new() { DogEarHoverMs = 99999, ShadowStrength = 7 },
            Drawer = new() { IconSize = 1 },
            Post = new() { MaxLetters = 5 },
            Time = new() { MemoAutosaveSeconds = 0, MemoFontSize = 500 },
            Motion = new() { Speed = 40 },
            Audio = new() { Volume = 3 },
            Accessibility = new() { TextScale = 0.2 },
        };
        var (once, problems) = SettingsValidator.Normalize(wild);
        Assert.True(problems.Count >= 10, "each setting out of range is listed: " + problems.Count);
        var (twice, more) = SettingsValidator.Normalize(once);
        Assert.Equal(once, twice);
        Assert.Equal(0, more.Count);
        Assert.Equal(0.0, once.Room.WoodTone);
        Assert.Equal(14, once.Room.PlankCount);
        Assert.Equal(2.0, once.Room.Grain);
        Assert.Equal(0.3, once.Lighting.LampIntensity);
        Assert.Equal(32, once.Drawer.IconSize);
        Assert.Equal(10, once.Post.MaxLetters);
        Assert.Equal(1, once.Time.MemoAutosaveSeconds);
        Assert.Equal(48, once.Time.MemoFontSize);
        Assert.Equal(3.0, once.Motion.Speed);
        Assert.Equal(1.0, once.Audio.Volume);
        Assert.Equal(1.0, once.Accessibility.TextScale);
    }

    [Fact]
    public void Updates_from_several_threads_are_not_lost()
    {
        using var r = new Rig();
        r.Store.Load();
        var events = 0;
        r.Store.Changed += (_, _) => Interlocked.Increment(ref events);
        var start = r.Store.Current.Room.Seed;
        Parallel.For(0, 8, _ =>
        {
            for (var i = 0; i < 200; i++) r.Store.Update(s => s with { Room = s.Room with { Seed = s.Room.Seed + 1 } });
        });
        Assert.Equal(start + 1600, r.Store.Current.Room.Seed);
        Assert.Equal(1600, events);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- a damaged file

    [Fact]
    public void A_file_that_is_not_settings_gives_the_defaults_and_is_kept_aside_before_it_is_written_over()
    {
        foreach (var bad in new[] { "{ not json", "[1, 2, 3]", "\"hello\"", "", "   ", "{\"Room\": ", "42" })
        {
            using var r = new Rig(bad);
            var report = r.Store.Load();
            Check(report.FileExisted && report.FileUnreadable && report.HadProblems, () => $"'{bad}' is reported as a file that could not be used");
            Check(report.Problems.Count == 1 && report.Problems[0].Message.Length > 0, () => $"'{bad}' is explained");
            Check(r.Store.Current == new DeskSettings(), () => $"'{bad}' gives the defaults");
            var aside = r.AsideCopies();
            Check(aside.Count == 1, () => $"'{bad}' is kept aside once, not {aside.Count} times");
            Check(File.ReadAllText(aside[0]) == bad, () => $"the copy of '{bad}' is the file as it was");
            Check(r.Log.Has("Settings", "kept.aside"), () => $"'{bad}' is logged");

            r.Store.Update(s => s with { Audio = s.Audio with { Enabled = true } });
            r.Store.Flush();
            var written = SettingsSerializer.Read(File.ReadAllText(r.Path), out var after);
            Check(!after.HadProblems && written.Audio.Enabled, () => $"after '{bad}' the next change writes a good file");
            Check(File.ReadAllText(aside[0]) == bad, () => $"and the copy of '{bad}' is left alone");
        }
    }

    [Fact]
    public void A_value_of_the_wrong_kind_costs_only_that_setting_and_is_listed()
    {
        using var r = new Rig("""{ "Room": { "PlankCount": "many", "WoodTone": 0.9 }, "Audio": { "Enabled": true, "Volume": "loud" }, "Drawer": 5, "Time": { "MemoFontSize": 1.5 } }""");
        var report = r.Store.Load();
        Assert.False(report.FileUnreadable);
        Assert.True(report.HadProblems);
        Assert.Equal(7, r.Store.Current.Room.PlankCount);
        Assert.Equal(0.9, r.Store.Current.Room.WoodTone);
        Assert.True(r.Store.Current.Audio.Enabled);
        Assert.Equal(0.5, r.Store.Current.Audio.Volume);
        Assert.Equal(64, r.Store.Current.Drawer.IconSize);
        Assert.Equal(18, r.Store.Current.Time.MemoFontSize);
        foreach (var path in new[] { "$.Room.PlankCount", "$.Audio.Volume", "$.Drawer", "$.Time.MemoFontSize" })
            Check(report.Problems.Any(p => p.Path == path), () => $"{path} is listed; what is listed: " + string.Join(", ", report.Problems.Select(p => p.Path)));
        Assert.True(r.Log.Has("Settings", "read.adjusted"));
        Assert.Equal(0, r.AsideCopies().Count);                                       // the file could be read, so it is not set aside
    }

    [Fact]
    public void Values_out_of_range_in_the_file_are_brought_in_and_listed()
    {
        using var r = new Rig("""{ "Room": { "PlankCount": 99 }, "Accessibility": { "TextScale": 5 }, "Post": { "MaxLetters": -3 } }""");
        var report = r.Store.Load();
        Assert.False(report.FileUnreadable);
        Assert.Equal(14, r.Store.Current.Room.PlankCount);
        Assert.Equal(2.0, r.Store.Current.Accessibility.TextScale);
        Assert.Equal(10, r.Store.Current.Post.MaxLetters);
        foreach (var path in new[] { "Room.PlankCount", "Accessibility.TextScale", "Post.MaxLetters" })
            Check(report.Problems.Any(p => p.Path.EndsWith(path, StringComparison.Ordinal)), () => $"{path} is listed; what is listed: " + string.Join(", ", report.Problems.Select(p => p.Path)));
    }

    [Fact]
    public void Comments_trailing_commas_unknown_names_and_any_case_are_all_tolerated()
    {
        using var r = new Rig("""
            {
              // written by hand
              "room": { "plankcount": 9, },
              "FutureThing": { "x": 1 },
              "Audio": { "ENABLED": true, "Unknown": [1, 2, 3] },
            }
            """);
        var report = r.Store.Load();
        Assert.False(report.HadProblems, string.Join("; ", report.Problems.Select(p => p.Path + ": " + p.Message)));
        Assert.Equal(9, r.Store.Current.Room.PlankCount);
        Assert.True(r.Store.Current.Audio.Enabled);
    }

    [Fact]
    public void A_file_saved_with_a_byte_order_mark_is_read()
    {
        using var folder = new TempFolder();
        var path = folder.File("settings.json");
        File.WriteAllText(path, "{ \"Room\": { \"PlankCount\": 5 } }", new UTF8Encoding(true));
        var store = SettingsStore.ForFile(path, new FakeScheduler());
        var report = store.Load();
        Assert.False(report.HadProblems);
        Assert.Equal(5, store.Current.Room.PlankCount);
        store.Dispose();
    }

    [Fact]
    public void Enumerations_are_written_as_names_and_a_number_or_a_wrong_name_is_refused()
    {
        var good = SettingsSerializer.Read("""{ "Performance": { "Quality": "low" }, "Lighting": { "LampSide": "LowerLeft" } }""", out var report);
        Assert.False(report.HadProblems);
        Assert.Equal(QualityMode.Low, good.Performance.Quality);                      // the case of a name does not matter
        Assert.Equal(LampSide.LowerLeft, good.Lighting.LampSide);

        foreach (var bad in new[] { """{ "Performance": { "Quality": 2 } }""", """{ "Performance": { "Quality": "banana" } }""", """{ "Performance": { "Quality": null } }""" })
        {
            var read = SettingsSerializer.Read(bad, out var r);
            Check(r.HadProblems && !r.FileUnreadable, () => bad + " is listed as a problem with one setting");
            Check(read.Performance.Quality == QualityMode.Auto, () => bad + " gives the default");
        }
    }

    [Fact]
    public void A_file_from_another_version_is_read_as_the_current_one()
    {
        var read = SettingsSerializer.Read("""{ "Schema": 7, "Room": { "PlankCount": 8 } }""", out var report);
        Assert.False(report.FileUnreadable);
        Assert.Equal(DeskSettings.CurrentSchema, read.Schema);
        Assert.Equal(8, read.Room.PlankCount);
    }

    [Fact]
    public void Reading_never_throws_whatever_the_file_holds_and_always_gives_valid_settings()
    {
        var texts = new List<string>
        {
            "", " ", "null", "true", "42", "\"x\"", "[]", "[1,2]", "{}", "{", "}", "{\"Room\":null}", "{\"Room\":5}", "{\"Room\":[]}", "{\"Room\":{\"PlankCount\":null}}",
            "{\"Room\":{\"PlankCount\":99999999999}}", "{\"Room\":{\"PlankCount\":1.5}}", "{\"Audio\":{\"Volume\":1e999}}", "{\"Audio\":{\"Volume\":\"NaN\"}}",
            "{\"Hotkeys\":{\"Drawer\":5}}", "{\"Hotkeys\":null}", "{\"Hotkeys\":{\"Drawer\":null,\"Memo\":\"\"}}", "{\"Paper\":{\"ExcludedPrograms\":\"x\"}}",
            "{\"Paper\":{\"ExcludedPrograms\":[1,2]}}", "{\"Paper\":{\"ExcludedPrograms\":null}}", "{\"Paper\":{\"ExcludedPrograms\":[null,\"a.exe\",\"A.EXE\"]}}",
            "{\"Bookshelf\":{\"CategoryOverrides\":{\"a\":null}}}", "{\"Bookshelf\":{\"CategoryKeywords\":{\"a\":\"x\"}}}", "{\"Bookshelf\":{\"CategoryKeywords\":{\"a\":[null,\"x\"]}}}",
            "\u0000\u0001", new string('[', 200) + new string(']', 200), "{\"Performance\":{\"Quality\":\"nope\",\"LogLevel\":7}}", "{\"Lighting\":{\"LampSide\":\"Top\"}}",
            "{\"Room\":{\"WoodTone\":1e-400}}", "{\"Room\":{\"Seed\":-2147483648}}", "{\"Schema\":\"one\"}", "{\"Startup\":{\"ShowTrayIcon\":\"yes\"}}", "// only a comment",
            "{\"Room\":{\"PlankCount\":5},\"room\":{\"PlankCount\":6}}",
        };
        foreach (var text in texts)
        {
            DeskSettings read;
            try { read = SettingsSerializer.Read(text, out _); }
            catch (Exception ex) { Assert.True(false, $"reading {text.Replace("\u0000", "\\0")} threw {ex.GetType().Name}: {ex.Message}"); return; }
            Check(read is not null, () => $"{text} gives settings");
            var (again, problems) = SettingsValidator.Normalize(read!);
            Check(again == read && problems.Count == 0, () => $"{text} gives settings that are already valid (correcting them again found: {string.Join("; ", problems.Select(p => p.Message))})");
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- shortcuts in the file

    private static (HotkeySettings Keys, SettingsReport Report) ReadChords(string chords)
    {
        var settings = SettingsSerializer.Read("{ \"Hotkeys\": { " + chords + " } }", out var report);
        return (settings.Hotkeys, report);
    }

    [Fact]
    public void A_chord_that_is_not_one_or_that_is_refused_goes_back_to_its_own_default()
    {
        var (a, ra) = ReadChords("\"Drawer\": \"banana\"");
        Assert.Equal("Ctrl+Alt+D", a.Drawer);
        Assert.True(ra.Problems.Any(p => p.Path == "Hotkeys.Drawer"));

        var (b, rb) = ReadChords("\"Drawer\": \"Ctrl+Alt+Delete\", \"Bookshelf\": \"Ctrl+Shift+Esc\"");
        Assert.Equal("Ctrl+Alt+D", b.Drawer);
        Assert.Equal("Ctrl+Alt+A", b.Bookshelf);
        Assert.Equal(2, rb.Problems.Count);
        Assert.True(rb.Problems.All(p => p.Message.Contains("Windows")), "the reason is given: Windows keeps these");

        var (c, rc) = ReadChords("\"Memo\": \"Win+L\", \"PostBox\": \"Ctrl+C\", \"ControlPanel\": \"\"");
        Assert.Equal("Ctrl+Alt+M", c.Memo);
        Assert.Equal("Ctrl+Alt+N", c.PostBox);
        Assert.Equal("Ctrl+Alt+C", c.ControlPanel);
        Assert.Equal(3, rc.Problems.Count);
    }

    [Fact]
    public void A_chord_is_stored_in_its_standard_spelling()
    {
        var (a, report) = ReadChords("\"Drawer\": \" ctrl + alt + x \", \"Memo\": \"SHIFT+control+ALT+f5\"");
        Assert.Equal("Ctrl+Alt+X", a.Drawer);
        Assert.Equal("Ctrl+Alt+Shift+F5", a.Memo);
        Assert.False(report.HadProblems);
    }

    [Fact]
    public void A_chord_used_twice_keeps_the_first_and_sends_the_second_back_to_its_default()
    {
        var (a, report) = ReadChords("\"Drawer\": \"Ctrl+Alt+Q\", \"PostBox\": \"Ctrl+Alt+Q\"");
        Assert.Equal("Ctrl+Alt+Q", a.Drawer);
        Assert.Equal("Ctrl+Alt+N", a.PostBox);
        Assert.True(report.Problems.Any(p => p.Path == "Hotkeys.PostBox" && p.Message.Contains("already used")));
    }

    [Fact]
    public void When_putting_a_chord_back_lands_on_another_one_the_standard_set_is_used_as_a_whole()
    {
        // the bookshelf's standard chord is Ctrl+Alt+A: a drawer set to it leaves the bookshelf nowhere to go back to
        var (a, report) = ReadChords("\"Drawer\": \"Ctrl+Alt+A\"");
        Assert.Equal("Ctrl+Alt+D", a.Drawer);
        Assert.Equal("Ctrl+Alt+A", a.Bookshelf);
        Assert.Equal("Ctrl+Alt+N", a.PostBox);
        Assert.Equal("Ctrl+Alt+C", a.ControlPanel);
        Assert.Equal("Ctrl+Alt+M", a.Memo);
        Assert.True(report.Problems.Any(p => p.Path == "Hotkeys"));
    }

    // ------------------------------------------------------------------------------------------------------------------------------- lists and maps

    [Fact]
    public void The_lists_and_maps_are_cleaned_and_kept_within_their_limits()
    {
        var programs = new List<string> { " game.exe ", "GAME.EXE", "", "  ", "other.exe" };
        programs.AddRange(Enumerable.Range(0, 300).Select(i => $"p{i}.exe"));
        var keywords = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        for (var i = 0; i < 30; i++) keywords["Binder" + i] = new List<string> { "a", " A ", "", "b" };
        keywords["Games"] = Enumerable.Range(0, 150).Select(i => "word" + i).ToList();
        var messy = DeskSettings.Defaults with
        {
            Paper = new() { ExcludedPrograms = programs },
            Bookshelf = new()
            {
                CategoryOverrides = new Dictionary<string, string>(StringComparer.Ordinal) { ["  Notepad  "] = " Productivity ", [" "] = "x", ["Calc"] = null!, ["notepad"] = "Other" },
                CategoryKeywords = keywords,
            },
        };
        var (n, _) = SettingsValidator.Normalize(messy);
        Assert.Equal(200, n.Paper.ExcludedPrograms.Count);
        Assert.Equal("game.exe", n.Paper.ExcludedPrograms[0]);                       // trimmed, and the first spelling is the one kept
        Assert.Equal("other.exe", n.Paper.ExcludedPrograms[1]);
        Assert.Equal(1, n.Bookshelf.CategoryOverrides.Count);
        Assert.Equal("Productivity", n.Bookshelf.CategoryOverrides["Notepad"]);
        Assert.Equal(20, n.Bookshelf.CategoryKeywords.Count);
        Assert.Equal("a,b", string.Join(",", n.Bookshelf.CategoryKeywords["Binder0"]));
        Assert.True(n.Bookshelf.CategoryKeywords.Values.All(w => w.Count <= 100));
    }

    [Fact]
    public void A_missing_list_or_map_is_an_empty_one()
    {
        var odd = DeskSettings.Defaults with
        {
            Paper = new() { ExcludedPrograms = null! },
            Bookshelf = new() { CategoryOverrides = null!, CategoryKeywords = null! },
        };
        var (n, _) = SettingsValidator.Normalize(odd);
        Assert.Equal(0, n.Paper.ExcludedPrograms.Count);
        Assert.Equal(0, n.Bookshelf.CategoryOverrides.Count);
        Assert.Equal(0, n.Bookshelf.CategoryKeywords.Count);
    }

    [Fact]
    public void Settings_that_hold_the_same_programs_are_equal_and_ones_that_hold_different_ones_are_not()
    {
        var a = DeskSettings.Defaults with { Paper = DeskSettings.Defaults.Paper with { ExcludedPrograms = new() { "a.exe", "b.exe" } } };
        var b = DeskSettings.Defaults with { Paper = DeskSettings.Defaults.Paper with { ExcludedPrograms = new() { "a.exe", "b.exe" } } };
        var c = DeskSettings.Defaults with { Paper = DeskSettings.Defaults.Paper with { ExcludedPrograms = new() { "b.exe", "a.exe" } } };
        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, c);                                                        // the order of the list is the person's own

        var m = DeskSettings.Defaults with { Bookshelf = DeskSettings.Defaults.Bookshelf with { CategoryOverrides = new() { ["Notepad"] = "Productivity", ["Calc"] = "Utilities" } } };
        var n = DeskSettings.Defaults with { Bookshelf = DeskSettings.Defaults.Bookshelf with { CategoryOverrides = new() { ["calc"] = "utilities", ["NOTEPAD"] = "productivity" } } };
        var o = DeskSettings.Defaults with { Bookshelf = DeskSettings.Defaults.Bookshelf with { CategoryOverrides = new() { ["Notepad"] = "Games", ["Calc"] = "Utilities" } } };
        Assert.Equal(m, n);                                                           // names of programs and binders are not case sensitive, and a map has no order
        Assert.Equal(m.GetHashCode(), n.GetHashCode());
        Assert.NotEqual(m, o);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- a file that cannot be written

    [Fact]
    public void When_the_file_cannot_be_written_the_change_stays_in_memory_and_is_written_when_it_can_be()
    {
        using var folder = new TempFolder();
        var blocker = folder.File("blocker");
        File.WriteAllText(blocker, "a file where the folder should be");
        var path = Path.Combine(blocker, "settings.json");
        var log = new MemoryLog();
        var store = SettingsStore.ForFile(path, new FakeScheduler(), log);
        store.Load();
        store.Update(s => s with { Audio = s.Audio with { Enabled = true } });
        store.Flush();                                                                // does not throw
        Assert.True(store.Current.Audio.Enabled, "the change is in effect all the same");
        Assert.True(log.Has("Settings", "write.failed"));

        File.Delete(blocker);
        store.Flush();
        Assert.True(File.Exists(path), "written as soon as it can be");
        Assert.True(SettingsSerializer.Read(File.ReadAllText(path), out _).Audio.Enabled);
        store.Dispose();
    }

    [Fact]
    public void A_write_leaves_no_temporary_files_behind()
    {
        using var r = new Rig();
        r.Store.Load();
        for (var i = 0; i < 5; i++)
        {
            r.Store.Update(s => s with { Room = s.Room with { Seed = s.Room.Seed + 1 } });
            r.Store.Flush();
        }
        var files = Directory.GetFileSystemEntries(r.Folder.Path).Select(Path.GetFileName).ToList();
        Assert.Equal("settings.json", string.Join(",", files));
    }
}

public class SettingsStoreFirstFileTests
{
    [Fact]
    public void The_first_start_leaves_a_settings_file_with_the_defaults()
    {
        using var temp = new TempFolder();
        var path = temp.File("settings.json");
        using var store = SettingsStore.ForFile(path, new FakeScheduler(), NullLog.Instance);
        store.Load();
        Assert.False(File.Exists(path), "loading alone writes nothing");

        store.EnsureFile();

        Assert.True(File.Exists(path), "the file is there for the person to find");
        using var again = SettingsStore.ForFile(path, new FakeScheduler(), NullLog.Instance);
        Assert.True(again.Load().Problems.Count == 0, "and it reads back without a problem");
        Assert.Equal(store.Current, again.Current);
    }

    [Fact]
    public void A_file_that_is_there_is_left_exactly_as_it_is_even_when_it_is_damaged()
    {
        using var temp = new TempFolder();
        var path = temp.File("settings.json");
        File.WriteAllText(path, "{ not settings at all");
        using var store = SettingsStore.ForFile(path, new FakeScheduler(), NullLog.Instance);
        store.Load();

        store.EnsureFile();

        Assert.Equal("{ not settings at all", File.ReadAllText(path));
    }

    [Fact]
    public void A_folder_that_cannot_be_written_to_is_not_a_failure_here()
    {
        using var temp = new TempFolder();
        File.WriteAllText(temp.File("blocker"), "a file where a folder is needed");
        using var store = SettingsStore.ForFile(Path.Combine(temp.File("blocker"), "settings.json"), new FakeScheduler(), NullLog.Instance);
        store.Load();
        store.EnsureFile();     // must not throw: the settings are still used from memory
        Assert.Equal(DeskSettings.Defaults, store.Current);
    }
}
