using WalnutDesk.Components.Ui;
using WalnutDesk.Core;
using WalnutDesk.Core.Apps;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Quality;
using WalnutDesk.Core.Windows;
using WalnutDesk.Settings;

namespace WalnutDesk.Components.Panels;

// What each of the fourteen pages says and which setting each control changes. Writing here is declarative: a page is a list of rows, and a row names the
// setting it reads and the way it changes it. Texts say plainly what a setting does and, where it matters, what it does not.
public sealed partial class SettingsPanel
{
    private static readonly string[] ChordNames = { "Drawer", "Bookshelf", "Post box", "Control Panel", "Memo pad" };

    private static string ChordOf(HotkeySettings h, int slot) => slot switch { 0 => h.Drawer, 1 => h.Bookshelf, 2 => h.PostBox, 3 => h.ControlPanel, _ => h.Memo };

    private static HotkeySettings WithChord(HotkeySettings h, int slot, string chord) => slot switch
    {
        0 => h with { Drawer = chord },
        1 => h with { Bookshelf = chord },
        2 => h with { PostBox = chord },
        3 => h with { ControlPanel = chord },
        _ => h with { Memo = chord },
    };

    private static (string Label, T Value, string? Detail) Opt<T>(string label, T value, string? detail = null) where T : notnull => (label, value, detail);

    private string Pct(double v) => $"{Math.Round(v * 100):0}%";
    private string Num(double v, string format) => v.ToString(format, Services.Culture);

    private Row HeadingOf(string text) => new HeadingRow(this, text);
    private Row NoteOf(string text, Tone tone = Tone.Soft) => new NoteRow(this, text, tone);

    private Row ToggleOf(string title, string help, Func<DeskSettings, bool> get, Func<DeskSettings, bool, DeskSettings> set, Func<DeskSettings, bool>? enabled = null) =>
        new ToggleRow(this, title, help, get, set, enabled);

    private Row SliderOf(string title, string help, double min, double max, double step, Func<double, string> format, Func<DeskSettings, double> get,
        Func<DeskSettings, double, DeskSettings> set, Func<DeskSettings, bool>? enabled = null) =>
        new SliderRow(this, title, help, min, max, step, format, get, set, enabled);

    private Row ChoiceOf<T>(string title, string help, (string Label, T Value, string? Detail)[] options, Func<DeskSettings, T> get, Func<DeskSettings, T, DeskSettings> set,
        Func<DeskSettings, bool>? enabled = null) where T : notnull =>
        new ChoiceRow<T>(this, title, help, options, get, set, enabled);

    private Row ActionOf(string text, string help, Action click, Glyph glyph = Glyph.None, ButtonStyle style = ButtonStyle.Plain, Func<DeskSettings, bool>? enabled = null) =>
        new ActionRow(this, text, help, click, glyph, style, enabled);

    private void RefreshRows()
    {
        foreach (var row in _rows) row.Refresh();
        RelayoutPage();
    }

    // ------------------------------------------------------------------------------------------------------------------------------- 1. Appearance

    private List<Row> AppearanceRows() => new()
    {
        HeadingOf("The desk"),
        SliderOf("Wood tone", "From a light walnut to a very dark one.", 0, 1, 0.05, Pct, s => s.Room.WoodTone, (s, v) => s with { Room = s.Room with { WoodTone = v } }),
        SliderOf("Planks", "How many boards the top of the desk is made of.", 3, 14, 1, v => $"{v:0} planks", s => s.Room.PlankCount,
            (s, v) => s with { Room = s.Room with { PlankCount = (int)Math.Round(v) } }),
        SliderOf("Grain", "How strongly the grain of the wood shows. 1.0 is natural.", 0, 2, 0.1, v => Num(v, "0.0"), s => s.Room.Grain, (s, v) => s with { Room = s.Room with { Grain = v } }),
        ToggleOf("Stain rings", "Pale rings left on the wood by cups.", s => s.Room.StainRings, (s, v) => s with { Room = s.Room with { StainRings = v } }),
        ActionOf("Shuffle the wood", "Draws a different piece of wood. The same pattern always gives the same desk.", ShuffleWood),
        HeadingOf("The lamp"),
        SliderOf("Lamp brightness", "This is a picture of a lamp: it does not change the brightness of your screen.", 0.3, 1.5, 0.05, Pct, s => s.Lighting.LampIntensity,
            (s, v) => s with { Lighting = s.Lighting with { LampIntensity = v } }),
        SliderOf("Lamp warmth", "From a cool white to a deep amber.", 0, 1, 0.05, Pct, s => s.Lighting.LampWarmth, (s, v) => s with { Lighting = s.Lighting with { LampWarmth = v } }),
        ChoiceOf("Lamp stands at the", "Shadows fall away from the lamp.", new[] { Opt("Lower right", LampSide.LowerRight), Opt("Lower left", LampSide.LowerLeft) },
            s => s.Lighting.LampSide, (s, v) => s with { Lighting = s.Lighting with { LampSide = v } }),
        SliderOf("Ambient light", "Light that comes from the room itself, so that shadows are never black.", 0, 1, 0.05, Pct, s => s.Lighting.Ambient,
            (s, v) => s with { Lighting = s.Lighting with { Ambient = v } }),
        SliderOf("Shadow softness", "Sharp shadows at 0%, very soft ones at 100%.", 0, 1, 0.05, Pct, s => s.Lighting.ShadowSoftness,
            (s, v) => s with { Lighting = s.Lighting with { ShadowSoftness = v } }),
    };

    private void ShuffleWood()
    {
        Edit(s => s with { Room = s.Room with { Seed = NextSeed(s.Room.Seed) } });
        Say("The desk is drawn from a different piece of wood.");
    }

    /// <summary>A new pattern number from the old one: always the same next number, never the same as the one before.</summary>
    private static int NextSeed(int seed)
    {
        var next = (int)((seed * 1103515245L + 12345L) & 0x7FFFFFFF);
        return next == seed ? next + 1 : next;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- 2. Graphics

    private List<Row> GraphicsRows() => new()
    {
        ChoiceOf("Quality", "Auto is right for most computers.", new[]
            {
                Opt("Auto", QualityMode.Auto, "It chooses a level from this computer's processors, memory and screens, and Compatibility in a remote desktop session."),
                Opt("Ultra", QualityMode.Ultra, "The room is drawn at full size, with the softest shadows, the finest grain and paper fibres. It needs a fast processor and plenty of memory."),
                Opt("High", QualityMode.High, "The room is drawn at three quarters of full size, with soft shadows, fine grain and paper fibres."),
                Opt("Medium", QualityMode.Medium, "The room is drawn at half size, with soft shadows and fine grain, and at most 45 pictures a second."),
                Opt("Low", QualityMode.Low, "A small, simple room: coarser shadows and no fine grain, and at most 30 pictures a second."),
                Opt("Compatibility", QualityMode.Compatibility, "Flat painting with no soft shadows and no animation, for slow computers and remote desktop sessions."),
            },
            s => s.Performance.Quality, (s, v) => s with { Performance = s.Performance with { Quality = v } }),
        ToggleOf("Keep the room picture", "The drawn room is saved on disk so that the desk opens quickly next time. It is only a picture of wood and a lamp.",
            s => s.Performance.CacheRoom, (s, v) => s with { Performance = s.Performance with { CacheRoom = v } }),
        ToggleOf("Show the frame rate", "Writes how fast the desk is being drawn in a corner of the screen, for finding a slow spot.",
            s => s.Performance.ShowFrameRate, (s, v) => s with { Performance = s.Performance with { ShowFrameRate = v } }),
        NoteOf("The room is drawn again when the quality changes. If the desk feels slow, try Low or Compatibility."),
    };

    // ------------------------------------------------------------------------------------------------------------------------------- 3. Audio

    private List<Row> AudioRows() => new()
    {
        ToggleOf("Sounds", "Off until you turn them on.", s => s.Audio.Enabled, (s, v) => s with { Audio = s.Audio with { Enabled = v } }),
        SliderOf("Volume", "How loud the desk's own sounds are. This does not change the volume of Windows.", 0, 1, 0.05, Pct, s => s.Audio.Volume,
            (s, v) => s with { Audio = s.Audio with { Volume = v } }, s => s.Audio.Enabled),
        ActionOf("Ring the bell", "Plays the bell so that you can judge the volume.", () =>
        {
            Services.Actions.Sound(DeskSound.Bell);
            Say("Rang the bell.");
        }, Glyph.Speaker, enabled: s => s.Audio.Enabled),
    };

    // ------------------------------------------------------------------------------------------------------------------------------- 4. Behaviour

    private List<Row> BehaviourRows() => new()
    {
        HeadingOf("Movement"),
        ToggleOf("Animations", "Sheets fold, the drawer slides and the camera glides. Turn off to make everything change at once.", s => s.Motion.Enabled,
            (s, v) => s with { Motion = s.Motion with { Enabled = v } }),
        SliderOf("Animation speed", "1× is the usual speed.", 0.25, 3, 0.25, v => Num(v, "0.##") + "×", s => s.Motion.Speed, (s, v) => s with { Motion = s.Motion with { Speed = v } },
            s => s.Motion.Enabled),
        ToggleOf("Follow the Windows animation setting", "When Windows is set to show no animations, so does the desk.", s => s.Motion.FollowWindowsSetting,
            (s, v) => s with { Motion = s.Motion with { FollowWindowsSetting = v } }),
        HeadingOf("Control Panel"),
        ChoiceOf("Check the computer", "How often the Control Panel reads the processor and memory use.", new[]
            {
                Opt("Fast", PanelPolling.Fast, "Every second."),
                Opt("Normal", PanelPolling.Normal, "Every 2 seconds."),
                Opt("Slow", PanelPolling.Slow, "Every 5 seconds."),
            },
            s => s.Panel.Polling, (s, v) => s with { Panel = s.Panel with { Polling = v } }),
        ToggleOf("Show processor and memory use", "A small trace on the Control Panel. Turn it off to stop the desk reading these every few seconds.", s => s.Panel.ShowLoad,
            (s, v) => s with { Panel = s.Panel with { ShowLoad = v } }),
    };

    // ------------------------------------------------------------------------------------------------------------------------------- 5. Window integration

    private List<Row> WindowRows() => new()
    {
        ToggleOf("Paper round windows", "Draws a sheet of paper round each program's window. Turn off to leave every window as Windows draws it.", s => s.Paper.FramesEnabled,
            (s, v) => s with { Paper = s.Paper with { FramesEnabled = v } }),
        ToggleOf("Paper on maximised windows", "A window opened out to fill the screen has no paper round it. This keeps a small corner tab at its lower right so that it can be refolded.",
            s => s.Paper.FrameMaximizedWindows, (s, v) => s with { Paper = s.Paper with { FrameMaximizedWindows = v } }, s => s.Paper.FramesEnabled),
        ToggleOf("Lifting corner", "A corner of each sheet lifts when the pointer rests on it, showing the printed controls to fold, unfold and discard.", s => s.Paper.ShowDogEar,
            (s, v) => s with { Paper = s.Paper with { ShowDogEar = v } }, s => s.Paper.FramesEnabled),
        SliderOf("Corner delay", "How long the pointer rests on a corner before it lifts.", 0, 2000, 20, v => $"{v:0} ms", s => s.Paper.DogEarHoverMs,
            (s, v) => s with { Paper = s.Paper with { DogEarHoverMs = (int)Math.Round(v) } }, s => s.Paper.FramesEnabled && s.Paper.ShowDogEar),
        SliderOf("Paper shadow", "How strongly the sheets shade the desk beneath them.", 0, 1.5, 0.05, Pct, s => s.Paper.ShadowStrength,
            (s, v) => s with { Paper = s.Paper with { ShadowStrength = v } }),
        SliderOf("Paper warmth", "From white paper to cream.", 0, 1, 0.05, Pct, s => s.Paper.PaperWarmth, (s, v) => s with { Paper = s.Paper with { PaperWarmth = v } }),
        ToggleOf("Folded windows on the desk", "Windows you fold lie on the desk as small folded sheets. Turn off to keep them only in the drawer.", s => s.Paper.ShowFoldedCards,
            (s, v) => s with { Paper = s.Paper with { ShowFoldedCards = v } }),
        HeadingOf("Programs left alone"),
        NoteOf("A program on this list never gets paper. Write its file name, such as game.exe, or paste its whole path."),
        new EditableListRow(this, "Program to leave alone", "Program to leave alone", "game.exe", null, string.Empty, "Add", "Remove", "Programs left alone",
            "No program is left alone yet.", () => Services.Settings.Current.Paper.ExcludedPrograms.ToList(), AddExcluded, RemoveExcluded),
    };

    private static readonly char[] InvalidNameCharacters = "<>:\"|?*".Concat(Enumerable.Range(0, 32).Select(i => (char)i)).ToArray();

    /// <summary>The file name a person meant by what they typed: a path is cut down to its last part, and a name without an extension is taken to be a program (.exe).</summary>
    private static string? CleanProgramName(string typed, out string problem)
    {
        problem = string.Empty;
        var t = LastPart(typed.Trim().Trim('"').Trim());
        if (t.Length == 0) { problem = "Write the program's file name, such as game.exe."; return null; }
        if (t.Length > 120 || t.IndexOfAny(InvalidNameCharacters) >= 0)
        {
            problem = $"\"{(t.Length > 30 ? t[..30] + "…" : t)}\" is not a file name.";
            return null;
        }
        return t.Contains('.') ? t : t + ".exe";
    }

    private static string LastPart(string path)
    {
        var cut = Math.Max(path.LastIndexOf('\\'), path.LastIndexOf('/'));
        return cut >= 0 ? path[(cut + 1)..].Trim() : path;
    }

    private string? AddExcluded(string typed, int unused)
    {
        var name = CleanProgramName(typed, out var problem);
        if (name is null) return problem;
        var list = Services.Settings.Current.Paper.ExcludedPrograms;
        if (list.Any(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase))) return $"{name} is already on the list.";
        if (list.Count >= 200) return "The list is full: it holds up to 200 programs.";
        Edit(s => s with { Paper = s.Paper with { ExcludedPrograms = s.Paper.ExcludedPrograms.Append(name).ToList() } });
        Say($"{name} will not get paper.");
        return null;
    }

    private string RemoveExcluded(int index)
    {
        var name = Services.Settings.Current.Paper.ExcludedPrograms[index];
        Edit(s => s with { Paper = s.Paper with { ExcludedPrograms = s.Paper.ExcludedPrograms.Where((_, i) => i != index).ToList() } });
        return $"{name} is no longer left alone.";
    }

    // ------------------------------------------------------------------------------------------------------------------------------- 6. Keyboard shortcuts

    private List<Row> ShortcutRows()
    {
        var rows = new List<Row>
        {
            ToggleOf("Use shortcuts", "Turn off to have no shortcuts at all. The desk can still be opened from its icon in the notification area, or by starting the program again.",
                s => s.Hotkeys.Enabled, (s, v) => s with { Hotkeys = s.Hotkeys with { Enabled = v } }),
        };
        for (var slot = 0; slot < ChordNames.Length; slot++) rows.Add(new ChordRow(this, slot));
        rows.Add(NoteOf("Write the keys joined with plus signs, such as Ctrl+Alt+D, then press Enter. Use at least two of Ctrl, Alt and Shift (or the Windows key with a function key). " +
                        "Windows keeps its own shortcuts, such as Win+L and Ctrl+Alt+Delete."));
        rows.Add(ActionOf("Standard shortcuts", "Puts all five shortcuts back as the desk came.", RestoreShortcuts, enabled: s => s.Hotkeys.Enabled));
        rows.Add(HeadingOf("Right now"));
        var status = Services.Actions.Diagnostics().Where(l => l.Name.StartsWith("Shortcut", StringComparison.Ordinal)).Select(l => (l.Name, l.Value)).ToList();
        rows.Add(status.Count > 0
            ? new LinesRow(this, status)
            : NoteOf("Here the desk says whether Windows accepted each shortcut. Nothing is registered now."));
        return rows;
    }

    private void RestoreShortcuts()
    {
        var d = new HotkeySettings();
        Edit(s => s with { Hotkeys = s.Hotkeys with { Drawer = d.Drawer, Bookshelf = d.Bookshelf, PostBox = d.PostBox, ControlPanel = d.ControlPanel, Memo = d.Memo } });
        Say("The standard shortcuts are back.");
    }

    // ------------------------------------------------------------------------------------------------------------------------------- 7. Applications

    private List<Row> ApplicationRows() => new()
    {
        ToggleOf("ALL APPS book", "An A to Z index of every program, with thumb tabs and a search.", s => s.Bookshelf.ShowAllAppsBook,
            (s, v) => s with { Bookshelf = s.Bookshelf with { ShowAllAppsBook = v } }),
        ToggleOf("Put the shelf away when a program starts", "The bookshelf closes after you start a program from it.", s => s.Bookshelf.CloseWhenLaunching,
            (s, v) => s with { Bookshelf = s.Bookshelf with { CloseWhenLaunching = v } }),
        ToggleOf("Notice new programs by themselves", "Watches the two Start Menu folders so that programs you install or remove appear on the shelf without being asked.", s => s.Bookshelf.WatchStartMenu,
            (s, v) => s with { Bookshelf = s.Bookshelf with { WatchStartMenu = v } }),
        HeadingOf("Filing programs in binders"),
        NoteOf("A program goes in the binder named for its Start Menu folder, or else by the words in its name. Anything that matches nothing goes in Other. You can file a program yourself, or add words for a binder."),
        new EditableListRow(this, "Program to file", "Program to file", "Name or file name", AppCategories.InShelfOrder.Select(AppCategories.Title).ToArray(), "Binder",
            "File it", "Stop filing it my way", "Programs you filed", "No program is filed your way yet.", OverrideLines, AddOverride, RemoveOverride),
        new KeywordsRow(this),
    };

    private List<KeyValuePair<string, string>> OverrideEntries() =>
        Services.Settings.Current.Bookshelf.CategoryOverrides.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase).ToList();

    private IReadOnlyList<string> OverrideLines() => OverrideEntries().Select(kv => $"{kv.Key} → {AppCategories.Title(AppCategories.FromName(kv.Value))}").ToList();

    private string? AddOverride(string typed, int binderIndex)
    {
        var name = LastPart(typed.Trim().Trim('"').Trim());
        if (name.Length == 0) return "Write the program's name as the Start Menu shows it, or the file name of the program, such as chrome.exe.";
        if (name.Length > 120) return "That name is too long.";
        var binder = AppCategories.InShelfOrder[Math.Clamp(binderIndex, 0, AppCategories.InShelfOrder.Count - 1)];
        var map = Services.Settings.Current.Bookshelf.CategoryOverrides;
        if (map.Count >= 500 && !map.Keys.Any(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase))) return "You can file up to 500 programs by hand.";
        Edit(s => s with { Bookshelf = s.Bookshelf with { CategoryOverrides = WithOverride(s.Bookshelf.CategoryOverrides, name, AppCategories.Title(binder)) } });
        Services.Apps.Refile();
        Say($"{name} is filed in {AppCategories.Title(binder)}.");
        return null;
    }

    private static Dictionary<string, string> WithOverride(Dictionary<string, string> all, string name, string binder)
    {
        var copy = all.Where(kv => !string.Equals(kv.Key, name, StringComparison.OrdinalIgnoreCase)).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);
        copy[name] = binder;
        return copy;
    }

    private string RemoveOverride(int index)
    {
        var key = OverrideEntries()[index].Key;
        Edit(s => s with
        {
            Bookshelf = s.Bookshelf with
            {
                CategoryOverrides = s.Bookshelf.CategoryOverrides.Where(kv => !string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
                    .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase),
            },
        });
        Services.Apps.Refile();
        return $"{key} is no longer filed your way.";
    }

    // ------------------------------------------------------------------------------------------------------------------------------- 8. Drawer

    private List<Row> DrawerRows() => new()
    {
        ToggleOf("Open at the edge of the screen", "While the desk is showing, pushing the pointer against the bottom edge of the screen pulls the drawer out.", s => s.Drawer.OpenOnScreenEdge,
            (s, v) => s with { Drawer = s.Drawer with { OpenOnScreenEdge = v } }),
        ToggleOf("Put the drawer away when a program starts", "The drawer closes after you start a program from it.", s => s.Drawer.CloseWhenLaunching,
            (s, v) => s with { Drawer = s.Drawer with { CloseWhenLaunching = v } }),
        SliderOf("Icon size", "The size of the program icons in the drawer.", 32, 128, 8, v => $"{v:0} px", s => s.Drawer.IconSize,
            (s, v) => s with { Drawer = s.Drawer with { IconSize = (int)Math.Round(v) } }),
    };

    // ------------------------------------------------------------------------------------------------------------------------------- 9. Notifications

    private List<Row> NotificationRows() => new()
    {
        ToggleOf("Post box", "Turn off to stop the desk collecting messages. Calendar reminders are then not delivered.", s => s.Post.Enabled,
            (s, v) => s with { Post = s.Post with { Enabled = v } }),
        SliderOf("Letters kept", "When the box is full, the oldest letters you have read are thrown away first.", 10, 1000, 10, v => $"{v:0} letters", s => s.Post.MaxLetters,
            (s, v) => s with { Post = s.Post with { MaxLetters = (int)Math.Round(v) } }, s => s.Post.Enabled),
        ToggleOf("Slip of paper on the desk", "A small slip of paper appears on the desk for a few seconds when a letter arrives. It is the desk's own note, not a Windows notification.",
            s => s.Post.ShowToast, (s, v) => s with { Post = s.Post with { ShowToast = v } }, s => s.Post.Enabled),
    };

    // ------------------------------------------------------------------------------------------------------------------------------- 10. Calendar and notes

    private List<Row> CalendarRows() => new()
    {
        ChoiceOf("Clock", "Automatic follows your Windows regional settings.", new[]
            {
                Opt("Automatic", ClockFormat.Auto), Opt("24-hour", ClockFormat.TwentyFourHour), Opt("12-hour", ClockFormat.TwelveHour),
            },
            s => s.Time.Clock, (s, v) => s with { Time = s.Time with { Clock = v } }),
        ToggleOf("Seconds on the clock", "The clock shows the seconds as well as the hours and minutes.", s => s.Time.ShowSeconds,
            (s, v) => s with { Time = s.Time with { ShowSeconds = v } }),
        ChoiceOf("Weeks start on", "The day in the first column of the calendar.", new[] { Opt("Monday", WeekStart.Monday), Opt("Sunday", WeekStart.Sunday) },
            s => s.Time.WeekStartsOn, (s, v) => s with { Time = s.Time with { WeekStartsOn = v } }),
        SliderOf("Memo saves after", "How long after you stop typing the memo pad is written to disk.", 1, 60, 1, v => v == 1 ? "1 second" : $"{v:0} seconds",
            s => s.Time.MemoAutosaveSeconds, (s, v) => s with { Time = s.Time with { MemoAutosaveSeconds = (int)Math.Round(v) } }),
        SliderOf("Memo text size", "The size of the writing on the memo pad.", 10, 48, 1, v => $"{v:0}", s => s.Time.MemoFontSize,
            (s, v) => s with { Time = s.Time with { MemoFontSize = (int)Math.Round(v) } }),
        NoteOf("Your calendar, to-do lists, notes and memo pages are kept on this computer, in the desk's data folder. Nothing is sent anywhere."),
    };

    // ------------------------------------------------------------------------------------------------------------------------------- 11. Accessibility

    private List<Row> AccessibilityRows() => new()
    {
        ToggleOf("High contrast", "Black, white and yellow, with heavy outlines.", s => s.Accessibility.HighContrast,
            (s, v) => s with { Accessibility = s.Accessibility with { HighContrast = v } }),
        SliderOf("Text size", "Makes the writing on the panels larger. A panel is made larger to fit when you next open it.", 1, 2, 0.05, Pct, s => s.Accessibility.TextScale,
            (s, v) => s with { Accessibility = s.Accessibility with { TextScale = v } }),
        ToggleOf("Reduce motion", "Things appear and disappear without sliding or folding.", s => s.Accessibility.ReduceMotion,
            (s, v) => s with { Accessibility = s.Accessibility with { ReduceMotion = v } }),
        ToggleOf("Keyboard focus ring", "Outlines the control you are using with the keyboard. Turn off only if the outline gets in your way: without it you cannot see where the keyboard is. " +
                                        "High contrast always shows it.", s => s.Accessibility.KeyboardFocusRings,
            (s, v) => s with { Accessibility = s.Accessibility with { KeyboardFocusRings = v } }),
    };

    // ------------------------------------------------------------------------------------------------------------------------------- 12. Startup

    private List<Row> StartupRows() => new()
    {
        // what Windows says (the Run entry) is the truth here, not the setting: the setting only records the person's wish
        new ToggleRow(this, "Start with Windows", "Adds this program to your own list of start-up programs (Windows Settings, Apps, Startup). It needs no administrator rights and affects no other account. " +
                                                  "Turn it off here at any time.", _ => Services.Actions.StartWithWindowsEnabled, null, custom: SetStartup),
        ToggleOf("Icon in the notification area", "The icon opens the desk and has the Quit command. Without it, starting the program again brings the desk back.", s => s.Startup.ShowTrayIcon,
            (s, v) => s with { Startup = s.Startup with { ShowTrayIcon = v } }),
        ToggleOf("Start with the desk put away", "When it starts, the desk waits in the background until you use a shortcut or the icon.", s => s.Startup.StartHidden,
            (s, v) => s with { Startup = s.Startup with { StartHidden = v } }),
        ToggleOf("Unfold windows when the desk quits", "Windows folded onto the desk are brought back before it closes, so that nothing stays minimised out of sight.", s => s.Startup.RestoreFoldedWindowsOnExit,
            (s, v) => s with { Startup = s.Startup with { RestoreFoldedWindowsOnExit = v } }),
        HeadingOf("Now"),
        ActionOf("Unfold all windows", "Brings back every window that is folded onto the desk.", UnfoldAll, enabled: _ => Services.Folded.Items.Count > 0),
        ActionOf("Show the welcome page", "Opens the page that appeared when the desk first started.", () => Services.Actions.Open(PanelId.FirstRun)),
        ActionOf("Quit the desk", "Closes the desk. Your programs keep running, and your usual desktop is just as it was.", AskQuit, Glyph.Power, ButtonStyle.Danger),
    };

    private void SetStartup(bool on)
    {
        if (!Services.Actions.SetStartWithWindows(on))
        {
            RefreshRows();
            Say(on ? "Windows would not add the desk to your start-up programs."
                   : "Windows would not take the desk out of your start-up programs. You can turn it off in Windows Settings, under Apps, then Startup.", Tone.Danger);
            return;
        }
        Edit(s => s with { Startup = s.Startup with { StartWithWindows = on } });
        Say(on ? "The desk will start when you sign in to Windows." : "The desk will no longer start when you sign in to Windows.");
    }

    private void UnfoldAll()
    {
        var count = Services.Actions.RestoreAllWindows();
        Say(count == 0 ? "No window was folded." : count == 1 ? "Unfolded 1 window." : $"Unfolded {count} windows.");
        RefreshRows();
    }

    private void AskQuit()
    {
        var restores = Services.Settings.Current.Startup.RestoreFoldedWindowsOnExit;
        var message = restores
            ? "The desk closes. Windows folded onto it are unfolded first, and your programs keep running."
            : "The desk closes and your programs keep running. Windows folded onto it stay folded (minimised) until you open them from the taskbar.";
        Ask("Quit the desk?", message, "Quit", true, () => Services.Actions.Quit());
    }

    // ------------------------------------------------------------------------------------------------------------------------------- 13. Diagnostics

    private List<Row> DiagnosticsRows()
    {
        var lines = Services.Actions.Diagnostics().Select(l => (l.Name, l.Value)).ToList();
        var rows = new List<Row>
        {
            lines.Count > 0 ? new LinesRow(this, lines) : NoteOf("The desk has nothing to report yet."),
            ActionOf("Refresh", "Reads the figures again.", RebuildPage, Glyph.Restart),
            ActionOf("Copy to the clipboard", "Copies these lines so that you can paste them into a message.", () => CopyDiagnostics(lines), Glyph.Page),
            ActionOf("Open the log folder", "Opens the folder with the desk's log files.", OpenLogFolder, Glyph.Folder),
            ChoiceOf("Log detail", "Logs stay on this computer and are never sent anywhere.", new[]
                {
                    Opt("Everything", LogLevel.Debug, "More is written; it is only needed when looking for a problem."),
                    Opt("Normal", LogLevel.Info, "What the desk does, and any trouble."),
                    Opt("Warnings", LogLevel.Warn, "Only trouble."),
                    Opt("Errors", LogLevel.Error, "Only the worst trouble."),
                },
                s => s.Performance.LogLevel, (s, v) => s with { Performance = s.Performance with { LogLevel = v } }),
        };
        return rows;
    }

    private void CopyDiagnostics(IReadOnlyList<(string Name, string Value)> lines)
    {
        var text = Branding.ProductName + Environment.NewLine + string.Join(Environment.NewLine, lines.Select(l => $"{l.Name}: {l.Value}"));
        if (Services.Clipboard.SetText(text)) Say("Copied. You can paste it into a message.");
        else Say("Windows would not let the desk use the clipboard just now.", Tone.Danger);
    }

    private void OpenLogFolder()
    {
        if (!Services.Actions.OpenLogFolder()) Say("The log folder could not be opened.", Tone.Danger);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- 14. About

    private List<Row> AboutRows() => new()
    {
        HeadingOf(Branding.ProductName),
        NoteOf("Version " + Branding.Version + ".", Tone.Ink),
        NoteOf("A Windows version of DEsk, the desktop where windows are sheets of paper on a walnut desk lit by one lamp. DEsk was made by fyzugx (https://github.com/fyzugx/DEsk/) " +
               "and is released under the MIT licence. This version is not an official DEsk release."),
        HeadingOf("What it does"),
        NoteOf("It runs in your ordinary Windows session beside Explorer. It does not replace Explorer or the sign-in screen, it never changes how other programs draw their windows or what they do, " +
               "and when you quit it your usual desktop is just as it was."),
        HeadingOf("What it does not do"),
        NoteOf("It collects nothing and sends nothing: it makes no network connections of its own and has no telemetry. It reads each window's title and position so that it can draw paper round it " +
               "and name it when folded, but it never captures what is shown inside a window, and it starts programs only from your Start Menu."),
        HeadingOf("Where things are kept"),
        NoteOf($"Settings, the calendar, notes, the drawer, the post box and the picture of the room are files in the {Branding.DataFolderName} folder inside your Local Application Data folder. " +
               "Delete that folder to remove everything the desk has stored. The only thing kept anywhere else is the start-up entry, and only if you turned it on."),
        HeadingOf("Pictures, sounds and writing"),
        NoteOf("The wood, the paper and the lamp are drawn by the program itself, its sounds are made by the program, and its lettering uses fonts that come with Windows. " +
               "No pictures, recordings or fonts from other sources are included."),
    };
}
