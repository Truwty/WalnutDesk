using System.Globalization;
using System.Numerics;
using WalnutDesk.Components.Audio;
using WalnutDesk.Components.Panels;
using WalnutDesk.Core;
using WalnutDesk.Core.Apps;
using WalnutDesk.Core.Data;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Quality;
using WalnutDesk.Core.Windows;
using WalnutDesk.Desktop.Paper;
using WalnutDesk.Desktop.Recovery;
using WalnutDesk.Settings;

namespace WalnutDesk.Desktop.Desk;

// The platform half of the director: what Windows tells the desk (windows opening and closing, screens changing, the session locking, Explorer restarting, the person
// changing a Windows setting), what the person's own choices ask for (the settings), and the ways in that are always there (the key chords and the icon in the
// notification area). It also holds what the panels are allowed to ask of the desk.
public sealed partial class DeskDirector
{
    private IDisposable? _soundWatch;

    // ------------------------------------------------------------------------------------------------------------------------------- joining the parts together

    private void Connect()
    {
        _platform.Windows.Changed += OnWindowEvent;
        _platform.DisplayChanged += OnDisplayChanged;
        _platform.ShellRestarted += OnShellRestarted;
        _platform.SystemSettingsChanged += OnSystemSettingsChanged;
        _platform.SessionChanged += OnSessionChanged;
        _platform.Tray.CommandChosen += OnTrayCommand;
        _platform.Tray.Clicked += OnTrayClicked;
        _platform.System.Changed += OnSystemChanged;
        _shortcuts.Pressed += OnShortcut;
        _settings.Changed += OnSettingsChanged;
        _post.Arrived += OnLetterArrived;
        _post.Changed += RefreshTray;
        _folded.Changed += OnFoldedChanged;
        _panels.Opened += OnPanelOpened;
        _panels.Closed += OnPanelClosed;
        _panels.Announced += OnPanelAnnounced;
        _room.Ready += OnRoomReady;
        _room.ConsoleDrawn += OnConsoleDrawn;
        _room.Failed += OnRoomFailed;
        _quality.SteppedDown += OnQualitySteppedDown;
        _soundWatch = _sounds.Follow(_settings);
    }

    private void Disconnect()
    {
        _platform.Windows.Changed -= OnWindowEvent;
        _platform.DisplayChanged -= OnDisplayChanged;
        _platform.ShellRestarted -= OnShellRestarted;
        _platform.SystemSettingsChanged -= OnSystemSettingsChanged;
        _platform.SessionChanged -= OnSessionChanged;
        _platform.Tray.CommandChosen -= OnTrayCommand;
        _platform.Tray.Clicked -= OnTrayClicked;
        _platform.System.Changed -= OnSystemChanged;
        _shortcuts.Pressed -= OnShortcut;
        _settings.Changed -= OnSettingsChanged;
        _post.Arrived -= OnLetterArrived;
        _post.Changed -= RefreshTray;
        _folded.Changed -= OnFoldedChanged;
        _panels.Opened -= OnPanelOpened;
        _panels.Closed -= OnPanelClosed;
        _panels.Announced -= OnPanelAnnounced;
        _room.Ready -= OnRoomReady;
        _room.ConsoleDrawn -= OnConsoleDrawn;
        _room.Failed -= OnRoomFailed;
        _quality.SteppedDown -= OnQualitySteppedDown;
        _soundWatch?.Dispose();
        _soundWatch = null;
        _abandonTimer?.Dispose();
        _abandonTimer = null;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- what Windows tells the desk

    private void OnWindowEvent(WindowEvent e)
    {
        if (_disposed) return;
        try
        {
            _registry.Apply(e);
            if (e.Kind == WindowEventKind.Focused) _shell.NoteForeground(e.Handle);
        }
        catch (Exception ex)
        {
            _log.Error("Desk", "window.event.failed", ex, ("kind", e.Kind.ToString()));
        }
    }

    private void OnFoldedChanged()
    {
        if (_disposed) return;
        Safe("folded.changed", () =>
        {
            UpdateCards();
            UpdateJournal();
            RefreshTray();
        });
    }

    /// <summary>A screen came, went, moved, or changed its size or scale, or the taskbar changed. Every part that depends on where the screens are is told.</summary>
    private void OnDisplayChanged()
    {
        if (_disposed || _quitting) return;
        Safe("display.changed", () =>
        {
            var monitors = _platform.Windows.Monitors;
            _log.Info("Desk", "display.changed", ("screens", monitors.Count));
            _quality.Resolve(monitors);
            EnsureSurfaces(monitors);
            foreach (var surface in _surfaces.Values) surface.Reassert();
            RequestRooms();
            _frames.RefreshAll();
            _frames.BringBackAllLost();
            if (_panels.IsOpen && _panels.Monitor is { } open)
            {
                var now = monitors.FirstOrDefault(m => m.Name == open.Name) ?? PrimaryMonitor();
                if (now is not null) _panels.Refit(now);
            }
            _slips.Restyle();
        });
    }

    /// <summary>Explorer started again: the taskbar and the notification area were made anew, and the icon went with the old ones.</summary>
    private void OnShellRestarted()
    {
        if (_disposed || _quitting) return;
        Safe("shell.restarted", () =>
        {
            _log.Info("Desk", "shell.restarted");
            foreach (var surface in _surfaces.Values) surface.Reassert();
            _frames.Restack();
            Guarded(() => _platform.Tray.Hide());
            ApplyTrayIcon();
            OnDisplayChanged();
        });
    }

    /// <summary>The person changed how Windows wants things to look or move (high contrast, fewer animations): the desk follows, unless they asked it not to.</summary>
    private void OnSystemSettingsChanged()
    {
        if (_disposed || _quitting) return;
        Safe("system.settings", () =>
        {
            ApplyMotion();
            ApplyTheme();
            RefreshStyle();
        });
    }

    private void OnSystemChanged()
    {
        if (_disposed) return;
        Safe("system.changed", () =>
        {
            _volume = SafeVolume();
            _ticker.Refresh();
        });
    }

    private void OnSessionChanged(SessionChange change)
    {
        if (_disposed) return;
        Safe("session." + change, () =>
        {
            _log.Info("Desk", "session", ("change", change.ToString()));
            switch (change)
            {
                case SessionChange.Locked:
                case SessionChange.Suspending:
                    _sessionLocked = true;
                    _slips.Dismiss();
                    if (change == SessionChange.Suspending) FlushAll();
                    _ticker.Stop();
                    break;
                case SessionChange.Unlocked:
                case SessionChange.Resumed:
                    _sessionLocked = false;
                    // the screens, and the order of the layers, may well have changed while the person was away
                    if (_presence != DeskPresence.Away) _ticker.Start();
                    OnDisplayChanged();
                    break;
                case SessionChange.Ending:
                    // Windows is about to close every program: what is the person's is written now, and the journal says this was an ordinary ending
                    FlushAll();
                    _journal.EndCleanly(Array.Empty<JournalEntry>());
                    break;
            }
        });
    }

    // ------------------------------------------------------------------------------------------------------------------------------- what the person asked for

    private void OnSettingsChanged(DeskSettings before, DeskSettings after)
    {
        if (_disposed) return;
        Safe("settings.changed", () => ApplySettingsChange(before, after));
    }

    private void ApplySettingsChange(DeskSettings before, DeskSettings after)
    {
        if (before.Performance.LogLevel != after.Performance.LogLevel) _o.SetLogLevel?.Invoke(after.Performance.LogLevel);
        if (before.Performance.CacheRoom != after.Performance.CacheRoom) _room.CacheEnabled = after.Performance.CacheRoom;
        ApplyDataSettings(after);
        if (!after.Post.Enabled || !after.Post.ShowToast) _slips.Dismiss();

        if (before.Motion != after.Motion || before.Accessibility != after.Accessibility) ApplyMotion();
        if (before.Accessibility != after.Accessibility)
        {
            ApplyTheme();
            _slips.Restyle();
        }
        var restyled = RefreshStyle();

        if (before.Room != after.Room || before.Lighting != after.Lighting || before.Performance.Quality != after.Performance.Quality)
        {
            if (before.Performance.Quality != after.Performance.Quality) _quality.Resolve(_platform.Windows.Monitors);
            RequestRooms();
        }

        if (before.Hotkeys != after.Hotkeys) ApplyShortcuts();
        if (before.Startup.ShowTrayIcon != after.Startup.ShowTrayIcon) ApplyTrayIcon();

        if (before.Paper != after.Paper)
        {
            if (!restyled)
            {
                _frames.RefreshAll();
                foreach (var surface in _surfaces.Values) surface.Restyle();
            }
            if (!before.Paper.ExcludedPrograms.SequenceEqual(after.Paper.ExcludedPrograms)) _registry.Refresh();
            UpdateCards();
        }

        if (before.Bookshelf != after.Bookshelf)
        {
            _apps.Refile();
            if (before.Bookshelf.WatchStartMenu != after.Bookshelf.WatchStartMenu) _apps.Watch(after.Bookshelf.WatchStartMenu);
        }

        if (before.Time != after.Time) _ticker.Refresh();
    }

    /// <summary>The settings that belong to the person's own data: the post box and how soon a note is saved.</summary>
    private void ApplyDataSettings(DeskSettings settings)
    {
        _post.Enabled = settings.Post.Enabled;
        _post.MaxLetters = Math.Clamp(settings.Post.MaxLetters, 5, 1000);
        _memo.SaveDelay = TimeSpan.FromSeconds(Math.Clamp(settings.Time.MemoAutosaveSeconds, 1, 60));
    }

    /// <summary>
    /// Whether things move: not when the person turned motion off, asked for less in the desk's own accessibility settings, or (unless they said otherwise) asked Windows
    /// for fewer animations.
    /// </summary>
    private void ApplyMotion()
    {
        var s = _settings.Current;
        _animator.ReducedMotion = !s.Motion.Enabled || s.Accessibility.ReduceMotion || (s.Motion.FollowWindowsSetting && _platform.PrefersReducedMotion);
        _animator.Speed = (float)Math.Clamp(s.Motion.Speed, 0.25, 4.0);
    }

    private void ApplyTheme()
    {
        var a = _settings.Current.Accessibility;
        _themes.Update(a.HighContrast || _platform.HighContrast, a.TextScale, a.KeyboardFocusRings);
    }

    private PaperStyle MakeStyle(DeskSettings s)
    {
        // shadows fall away from the lamp
        var away = s.Lighting.LampSide == LampSide.LowerRight ? new Vector2(-0.7f, -0.7f) : new Vector2(0.7f, -0.7f);
        return PaperStyle.Create(s.Paper.PaperWarmth, s.Paper.ShadowStrength, s.Accessibility.HighContrast || _platform.HighContrast, away);
    }

    /// <summary>Makes the paper style the settings and Windows ask for now. Everything that shows paper is drawn again when it changed.</summary>
    private bool RefreshStyle()
    {
        var next = MakeStyle(_settings.Current);
        if (next == _style) return false;
        _style = next;
        foreach (var surface in _surfaces.Values) surface.Restyle();
        _frames.RefreshAll();
        _slips.Restyle();
        return true;
    }

    /// <summary>
    /// Whether a window's program is on the person's list of programs that get no paper. Only the program's file name is compared (without the folder, and with or without
    /// ".exe"); nothing is ever run, and a program whose name cannot be read is not excluded.
    /// </summary>
    private bool IsExcludedProgram(WindowInfo info)
    {
        var list = _settings.Current.Paper.ExcludedPrograms;
        if (list.Count == 0) return false;
        var name = _platform.Windows.ProcessName(info.ProcessId);
        if (string.IsNullOrWhiteSpace(name)) return false;
        var bare = WithoutExe(name);
        foreach (var entry in list)
        {
            if (string.IsNullOrWhiteSpace(entry)) continue;
            if (string.Equals(WithoutExe(entry.Trim()), bare, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private static string WithoutExe(string name) => name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;

    // ------------------------------------------------------------------------------------------------------------------------------- key chords

    /// <summary>
    /// Registers the key chords the settings ask for. A chord that another program already holds is left alone, and the person is told once in the post box (never again
    /// for the same chord while it stays that way).
    /// </summary>
    private void ApplyShortcuts()
    {
        var before = _shortcuts.Status.ToDictionary(s => s.Slot);
        var after = _shortcuts.Apply(_settings.Current.Hotkeys);
        foreach (var status in after)
        {
            if (status.State is not (ShortcutState.Taken or ShortcutState.Failed)) continue;
            if (before.TryGetValue(status.Slot, out var old) && old.State == status.State && old.Chord == status.Chord) continue;
            var what = ShortcutBindings.Label(status.Slot);
            var body = status.State == ShortcutState.Taken
                ? $"Another program already uses {status.Chord}, so the desk left it alone and the {what.ToLowerInvariant()} has no shortcut for now. You can choose other keys in Settings, under Keyboard shortcuts."
                : $"Windows would not register {status.Chord} for the {what.ToLowerInvariant()}. You can choose other keys in Settings, under Keyboard shortcuts.";
            Tell("Shortcuts", $"{status.Chord} is not working", body, LetterKind.Warning, "shortcut-" + status.Slot);
        }
        RefreshTray();
    }

    private void OnShortcut(ShortcutSlot slot) => Safe("shortcut", () => Execute(ShortcutBindings.CommandFor(slot)));

    // ------------------------------------------------------------------------------------------------------------------------------- the icon in the notification area

    private TrayMenuState MenuState() =>
        new(_presence, _post.Unread, _shell.FoldedSheets.Count > 0, StartWithWindowsNow(), slot => _shortcuts.ReadyChord(slot));

    private void ApplyTrayIcon()
    {
        try
        {
            var tray = _platform.Tray;
            if (!_settings.Current.Startup.ShowTrayIcon)
            {
                tray.Hide();
                return;
            }
            tray.SetMenu(TrayMenus.Build(MenuState()));
            tray.Show(TrayMenus.Tooltip(_presence, _post.Unread));
        }
        catch (Exception ex)
        {
            _log.Warn("Tray", "apply.failed", ("error", ex.Message));
        }
    }

    /// <summary>The menu and the words by the icon say how things stand (where the desk is, how many letters are unread).</summary>
    private void RefreshTray()
    {
        if (_disposed || !_started || !_settings.Current.Startup.ShowTrayIcon) return;
        try
        {
            _platform.Tray.SetMenu(TrayMenus.Build(MenuState()));
            _platform.Tray.SetTooltip(TrayMenus.Tooltip(_presence, _post.Unread));
        }
        catch (Exception ex)
        {
            _log.Warn("Tray", "refresh.failed", ("error", ex.Message));
        }
    }

    private void OnTrayCommand(TrayCommand command)
    {
        if (_disposed) return;
        Safe("tray.command", () =>
        {
            if (command == TrayCommand.StartWithWindows)
            {
                var want = !StartWithWindowsNow();
                if (!SetStartup(want))
                    Tell("Startup", want ? "Windows would not add the desk to your start-up programs" : "Windows would not take the desk out of your start-up programs",
                        "Nothing was changed. You can look at the list in Windows Settings, under Apps, then Startup.", LetterKind.Warning, "startup");
                RefreshTray();
                return;
            }
            Execute(TrayMenus.CommandFor(command));
        });
    }

    /// <summary>A click on the icon opens the desk; another click puts it back behind the windows.</summary>
    private void OnTrayClicked()
    {
        if (_disposed) return;
        Safe("tray.clicked", () => Execute(DeskCommand.ToggleDesk));
    }

    // ------------------------------------------------------------------------------------------------------------------------------- starting with Windows

    /// <summary>What Windows says (the entry in the person's own list of start-up programs), not what the settings remember.</summary>
    private bool StartWithWindowsNow()
    {
        try { return _platform.Startup.IsEnabled(); }
        catch (Exception ex)
        {
            _log.Warn("Startup", "read.failed", ("error", ex.Message));
            return false;
        }
    }

    /// <summary>
    /// Adds the desk to the person's own list of start-up programs, or takes it out. It happens only when the person asks (the Settings page, or the icon's menu): nothing
    /// is added at install time or by default. The setting follows what Windows accepted.
    /// </summary>
    private bool SetStartup(bool enabled)
    {
        try
        {
            if (enabled && string.IsNullOrWhiteSpace(_o.StartupCommand))
            {
                _log.Warn("Startup", "no.command");
                return false;
            }
            if (!_platform.Startup.SetEnabled(enabled, enabled ? _o.StartupCommand : string.Empty)) return false;
            if (_settings.Current.Startup.StartWithWindows != enabled)
                _settings.Update(s => s with { Startup = s.Startup with { StartWithWindows = enabled } });
            return true;
        }
        catch (Exception ex)
        {
            _log.Warn("Startup", "change.failed", ("error", ex.Message));
            return false;
        }
    }

    /// <summary>
    /// The setting only records a wish; Windows' own list is the truth (the person can change it in Windows Settings or Task Manager). When they disagree the setting is
    /// made to agree. The list itself is never written here: only an explicit choice does that.
    /// </summary>
    private void SyncStartupChoice()
    {
        var truth = StartWithWindowsNow();
        if (_settings.Current.Startup.StartWithWindows == truth) return;
        _settings.Update(s => s with { Startup = s.Startup with { StartWithWindows = truth } });
    }

    // ------------------------------------------------------------------------------------------------------------------------------- what the last run left behind

    /// <summary>
    /// When the last run ended badly (a crash, a power cut, the process killed), the windows it had folded are still minimised and nothing shows them any more: they are
    /// unfolded now. A run that ended as the person asked, with windows left folded on purpose, is left as it was.
    /// </summary>
    private void RecoverFromLastRun()
    {
        if (_journal.Previous is not { } previous || previous.CleanExit) return;
        _log.Warn("Recovery", "previous.run.ended.badly", ("folded", previous.Folded.Count));
        if (previous.Folded.Count == 0)
        {
            Tell("Recovery", "The desk did not close properly last time", "No window was left folded, and nothing of yours was lost.", LetterKind.Info, "recovery");
            return;
        }
        var report = NativeRestorer.Restore(_platform.Windows, previous.Folded, _log);
        _log.Info("Recovery", "restored", ("report", report.ToString()));
        var body = report.Restored switch
        {
            0 => "No window needed bringing back.",
            1 => "1 window that the desk had folded was unfolded again.",
            _ => $"{report.Restored} windows that the desk had folded were unfolded again.",
        };
        Tell("Recovery", "The desk did not close properly last time", body, LetterKind.Info, "recovery");
    }

    /// <summary>Tells the person about anything found wrong with their files at start, in the post box, in plain words.</summary>
    private void TellAboutStart()
    {
        var report = SettingsReport;
        if (report.FileUnreadable)
            Tell("Settings", "Your settings file could not be read", "The damaged file was kept beside the settings (its name ends in .bad) and the desk started with its standard settings.", LetterKind.Warning, "settings-unreadable");
        else if (report.Problems.Count > 0)
            Tell("Settings", "Some settings were not valid", $"{report.Problems.Count} of them were outside what is allowed and were replaced by the standard value. Settings, then Diagnostics, has the details.", LetterKind.Info, "settings-problems");

        foreach (var (what, outcome) in _loads)
        {
            switch (outcome)
            {
                case LoadOutcome.RecoveredFromBackup:
                    Tell("Your files", $"Your {what} file was damaged", "The desk used the copy it made at the last save, so the most recent changes may be missing. The damaged file was kept beside it.", LetterKind.Warning, "data-" + what);
                    break;
                case LoadOutcome.StartedFresh:
                    Tell("Your files", $"Your {what} file was damaged", "Neither the file nor its backup could be read, so the desk started with an empty one. The damaged file was kept beside it, in case it can be mended.", LetterKind.Error, "data-" + what);
                    break;
            }
        }
    }

    /// <summary>Writes out everything that is the person's, at once.</summary>
    private void FlushAll()
    {
        Guarded(_post.Flush);
        Guarded(_memo.Flush);
        Guarded(_calendar.Flush);
        Guarded(_drawer.Flush);
        Guarded(_settings.Flush);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- what the panels may ask

    private LaunchResult LaunchApp(AppEntry app)
    {
        LaunchResult result;
        try { result = _platform.Apps.Launch(app); }
        catch (Exception ex)
        {
            _log.Error("Apps", "launch.failed", ex, ("app", app.Name));
            result = new LaunchResult(LaunchOutcome.Failed, ex.Message);
        }
        _log.Info("Apps", "launch", ("app", app.Name), ("outcome", result.Outcome.ToString()));
        // the program's window opens behind the desk when the desk is in front: the desk steps aside so that it is seen
        if (result.IsOk && _presence == DeskPresence.Forward) SetPresence(DeskPresence.Behind, restoreFocus: false);
        return result;
    }

    private string? ExportCalendar(string icsText, out string message)
    {
        try
        {
            var folder = _o.ExportFolder;
            if (string.IsNullOrWhiteSpace(folder)) folder = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (string.IsNullOrWhiteSpace(folder)) folder = _paths.DataRoot;
            Directory.CreateDirectory(folder);

            // a file the person already has is never overwritten
            var stem = $"{Branding.DataFolderName}-calendar-{_now().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}";
            var path = Path.Combine(folder, stem + ".ics");
            for (var n = 2; File.Exists(path) && n < 1000; n++) path = Path.Combine(folder, $"{stem}-{n}.ics");
            if (File.Exists(path))
            {
                message = "There are too many calendar files in that folder already.";
                return null;
            }
            AtomicFile.WriteAllText(path, icsText);
            _log.Info("Calendar", "exported", ("file", path));
            message = "Saved as " + path + ".";
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            _log.Warn("Calendar", "export.failed", ("error", ex.Message));
            message = "The calendar could not be saved: " + ex.Message;
            return null;
        }
    }

    private bool OpenLogFolder()
    {
        try
        {
            var result = _platform.Apps.OpenFolder(_paths.LogRoot);
            if (!result.IsOk) _log.Info("Desk", "log.folder.not.opened", ("outcome", result.Outcome.ToString()));
            return result.IsOk;
        }
        catch (Exception ex)
        {
            _log.Warn("Desk", "log.folder.failed", ("error", ex.Message));
            return false;
        }
    }

    /// <summary>Opens another panel in place of the one asking (after the one asking has finished what it is doing).</summary>
    private void OpenFromPanel(PanelId id) =>
        _scheduler.Post(() => Safe("panel.open", () => OpenPanel(id, _panels.Monitor ?? MonitorForCommand())));

    /// <summary>One line for the Diagnostics page about the 3D furniture of the panels: whether it is on, and if it is, what has been drawn and how long the last piece took.</summary>
    private string FurnitureReport()
    {
        if (_furniture is null) return "not made in this run";
        if (_quality.Current.Mode == QualityMode.Compatibility) return "off: the plainest drawing is in use, so the drawer, shelf, post box and Control Panel stay flat";
        if (_themes.Current.HighContrast) return "off: Windows high contrast is on, so the drawer, shelf, post box and Control Panel stay flat";
        var (drawn, last, failed) = _furniture.Statistics;
        var text = drawn == 0 ? "on; nothing drawn yet" : $"on; {drawn} drawn, the last in {(last / 1000.0).ToString("0.0", CultureInfo.InvariantCulture)} s";
        return failed == 0 ? text : $"{text}; {failed} could not be drawn (the log says why)";
    }

    /// <summary>What the desk knows about itself, as lines for the Diagnostics page. Nothing here leaves the computer unless the person copies it themselves.</summary>
    private IReadOnlyList<DiagnosticLine> BuildDiagnostics()
    {
        var lines = new List<DiagnosticLine>();
        void Add(string name, string value) => lines.Add(new DiagnosticLine(name, value));

        Add("Version", $"{Branding.ProductName} {Branding.Version}");
        Add("Kept in", _paths.IsPortable ? "portable folder: " + _paths.DataRoot : _paths.DataRoot);
        Add("Log files", _paths.LogRoot);
        Add("Drawing", _quality.Description);
        Add("Drawing by", "the processor only (" + Environment.ProcessorCount + " logical processors). No graphics card is used, and nothing here claims ray-tracing hardware.");
        Add("3D furniture", FurnitureReport());

        var number = 1;
        foreach (var surface in _surfaces.Values)
        {
            var monitor = surface.Monitor;
            var scale = (int)Math.Round((monitor.Dpi == 0 ? 96 : monitor.Dpi) * 100.0 / 96.0);
            var frame = surface.Frame;
            var picture = frame is null ? "no picture yet"
                : frame.IsDraft ? "rough picture, the real one is being drawn"
                : frame.FromCache ? "picture read from disk"
                : $"drawn in {frame.RenderTime.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s";
            Add("Screen " + number++, $"{surface.Size.Width} x {surface.Size.Height}, scale {scale}%, {picture}" + (monitor.IsPrimary ? ", main screen" : string.Empty));
        }

        Add("Windows with paper", $"{_frames.ShownCount} shown of {_registry.Count} noticed");
        Add("Folded windows", _shell.FoldedSheets.Count.ToString(CultureInfo.InvariantCulture));
        Add("Programs on the shelf", _apps.HasLoaded ? _apps.Index.Count.ToString(CultureInfo.InvariantCulture) : _apps.IsLoading ? "still looking" : "not looked at yet");
        Add("Letters", $"{_post.Letters.Count} in the post box, {_post.Unread} unread");
        Add("Remote session", _platform.IsRemoteSession ? "yes: the desk keeps its drawing plain" : "no");
        Add("Windows asks for less motion", _platform.PrefersReducedMotion ? "yes" : "no");
        Add("Windows says not to interrupt", _platform.DoNotInterrupt ? "yes: a full-screen program or a presentation is in front; letters wait in the post box" : "no");
        Add("Windows high contrast", _platform.HighContrast ? "yes" : "no");
        foreach (var shortcut in _shortcuts.Status) Add(shortcut.Name, shortcut.Value);

        Add("Settings file", SettingsReport.FileUnreadable ? "could not be read; the standard settings were used"
            : SettingsReport.Problems.Count > 0 ? $"{SettingsReport.Problems.Count} values were replaced by standard ones"
            : SettingsReport.FileExisted ? "read without trouble" : "none yet (a new one will be written)");
        foreach (var (what, outcome) in _loads.Where(l => l.Outcome is LoadOutcome.RecoveredFromBackup or LoadOutcome.StartedFresh))
            Add("Your " + what, outcome == LoadOutcome.RecoveredFromBackup ? "was damaged; the last backup was used" : "was damaged; an empty one was started");
        Add("Last run", _journal.Previous is null ? "nothing recorded" : _journal.PreviousEndedBadly ? "ended unexpectedly" : "ended as asked");
        return lines;
    }

    /// <summary>What a panel may ask of the desk. A panel never reaches Windows by itself; this is the whole of what it can do.</summary>
    private sealed class DeskActions : IDeskActions
    {
        private readonly DeskDirector _d;

        public DeskActions(DeskDirector director) => _d = director;

        public void Open(PanelId panel) => _d.OpenFromPanel(panel);
        public LaunchResult Launch(AppEntry app) => _d.LaunchApp(app);
        public bool ReopenFolded(nint handle) => _d.ReopenFoldedWindow(handle).IsOk;
        public int RestoreAllWindows() => _d.UnfoldAll();
        public string? ExportCalendar(string icsText, out string message) => _d.ExportCalendar(icsText, out message);
        public bool StartWithWindowsEnabled => _d.StartWithWindowsNow();
        public bool SetStartWithWindows(bool enabled) => _d.SetStartup(enabled);
        public IReadOnlyList<DiagnosticLine> Diagnostics() => _d.BuildDiagnostics();
        public bool OpenLogFolder() => _d.OpenLogFolder();
        public void Sound(DeskSound sound) => _d._sounds.Play(sound);
        public void Quit() => _d.Quit();
    }
}
