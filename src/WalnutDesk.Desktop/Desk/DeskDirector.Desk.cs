using WalnutDesk.Components.Audio;
using WalnutDesk.Components.Panels;
using WalnutDesk.Core.Data;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Quality;
using WalnutDesk.Core.Windows;
using WalnutDesk.Desktop.Recovery;
using WalnutDesk.Desktop.Room;

namespace WalnutDesk.Desktop.Desk;

// The desk half of the director: where the desk is (away, behind the windows, in front of them), the desk on each screen, the pictures of the room, the folded windows
// lying on it, and the panels that open from it.
public sealed partial class DeskDirector
{
    private IDisposable? _abandonTimer;
    private nint _returnTo;

    // ------------------------------------------------------------------------------------------------------------------------------- where the desk is

    /// <summary>Puts the desk away, behind the windows, or in front of them.</summary>
    public void SetPresence(DeskPresence presence) => SetPresence(presence, restoreFocus: true);

    /// <param name="restoreFocus">When the desk leaves the front, the window that had the keyboard before it came forward gets it back. Not wanted when the person has just chosen another window.</param>
    private void SetPresence(DeskPresence presence, bool restoreFocus)
    {
        if (_disposed || presence == _presence) return;
        var before = _presence;
        var comingForward = presence == DeskPresence.Forward && before != DeskPresence.Forward;
        var focusSlot = presence == DeskPresence.Forward ? MonitorForCommand()?.Name : null;
        if (comingForward) _returnTo = ForegroundOfSomeoneElse();

        _presence = presence;
        _log.Info("Desk", "presence", ("from", before.ToString()), ("to", presence.ToString()));
        _abandonTimer?.Dispose();
        _abandonTimer = null;

        if (before == DeskPresence.Away)
        {
            // what the desk shows is made ready as it is shown, not before
            _ticker.Start();
            RequestRooms();
            UpdateCards();
        }

        switch (presence)
        {
            case DeskPresence.Away:
                _slips.Dismiss();
                _ticker.Stop();
                SetLevels(DeskLevel.Hidden, null);
                break;
            case DeskPresence.Behind:
                SetLevels(DeskLevel.Behind, null);
                break;
            default:
                // a panel sits above everything, so the desk coming forward would hide it: it is put away first
                _panels.Close();
                SetLevels(DeskLevel.Forward, focusSlot);
                foreach (var surface in _surfaces.Values) surface.LookAtDesk();
                _sounds.Play(DeskSound.Paper);
                break;
        }

        _frames.RefreshAll();
        if (before == DeskPresence.Forward)
        {
            var target = _returnTo;
            _returnTo = 0;
            if (restoreFocus) ReturnFocusTo(target);
        }
        UpdateJournal();
        RefreshTray();
    }

    private void SetLevels(DeskLevel level, string? focusSlot)
    {
        // the screen that is to have the keyboard is done last, so that it ends up with it
        foreach (var surface in _surfaces.Values.OrderBy(s => s.Slot == focusSlot ? 1 : 0).ToList()) surface.SetLevel(level);
    }

    private static DeskLevel LevelFor(DeskPresence presence) => presence switch
    {
        DeskPresence.Away => DeskLevel.Hidden,
        DeskPresence.Behind => DeskLevel.Behind,
        _ => DeskLevel.Forward,
    };

    /// <summary>The window that has the keyboard, when it belongs to another program (not to the desk itself); 0 otherwise.</summary>
    private nint ForegroundOfSomeoneElse()
    {
        var foreground = _platform.Windows.Foreground;
        return foreground != 0 && !BelongsToDesk(foreground) ? foreground : 0;
    }

    /// <summary>Hands the keyboard back to the window that had it before the desk came forward, if it is still there and open.</summary>
    private void ReturnFocusTo(nint handle)
    {
        if (handle == 0 || _quitting) return;
        if (_platform.Windows.Query(handle) is not { IsMinimized: false }) return;
        var result = _platform.Windows.Activate(handle);
        if (!result.IsOk) _log.Debug("Desk", "focus.not.returned", ("outcome", result.Outcome.ToString()));
    }

    private bool BelongsToDesk(nint handle)
    {
        if (handle == 0) return false;
        if (_surfaces.Values.Any(s => s.OverlayHandle == handle)) return true;
        return _platform.Windows.Query(handle) is { } window && window.ProcessId == _platform.ProcessId;
    }

    /// <summary>The screen that has the keyboard gets it back after a panel is put away.</summary>
    private void FocusSurface()
    {
        if (_presence != DeskPresence.Forward || _panels.IsOpen) return;
        var monitor = MonitorForCommand();
        var surface = monitor is not null && _surfaces.TryGetValue(monitor.Name, out var found) ? found : _surfaces.Values.FirstOrDefault();
        surface?.Focus();
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the desk on each screen

    /// <summary>Makes a desk for each screen there is (and puts away the desks of screens that are gone). A desk is never made twice for one screen.</summary>
    private void EnsureSurfaces(IReadOnlyList<MonitorInfo> monitors)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var created = false;
        foreach (var monitor in monitors)
        {
            if (!names.Add(monitor.Name)) continue;
            if (_surfaces.TryGetValue(monitor.Name, out var existing))
            {
                existing.SetMonitor(monitor);
                continue;
            }
            var surface = CreateSurface(monitor);
            _surfaces[monitor.Name] = surface;
            created = true;
            surface.SetLevel(LevelFor(_presence));
            if (_presence != DeskPresence.Away) surface.SetCards(CardsNow());
        }

        foreach (var name in _surfaces.Keys.Where(n => !names.Contains(n)).ToList())
        {
            var gone = _surfaces[name];
            _surfaces.Remove(name);
            Guarded(gone.Dispose);
            _room.Forget(name);
        }

        if (created && _presence == DeskPresence.Forward) FocusSurface();
    }

    private DeskSurface CreateSurface(MonitorInfo monitor)
    {
        var surface = new DeskSurface(_surfaceServices, monitor);
        surface.Activated += target => Safe("desk.activated", () => OnDeskActivated(surface, target));
        surface.CardActivated += card => Safe("card.activated", () => OnCardActivated(card));
        surface.Dismissed += () => Safe("desk.dismissed", () => SetPresence(DeskPresence.Behind));
        surface.EdgePulled += () => Safe("desk.edge", () => OnEdgePulled(surface));
        surface.Abandoned += () => Safe("desk.abandoned", OnDeskAbandoned);
        if (_room.Current(monitor.Name) is { } frame) surface.SetFrame(frame);
        return surface;
    }

    private void OnDeskActivated(DeskSurface surface, DeskTarget target)
    {
        if (DeskTargets.Panel(target) is not { } panel) return;
        OpenPanel(panel, surface.Monitor, target == DeskTarget.AllApps ? new PanelOpenOptions { ShowAllApps = true } : null);
    }

    private void OnEdgePulled(DeskSurface surface)
    {
        if (!_settings.Current.Drawer.OpenOnScreenEdge || _presence != DeskPresence.Forward) return;
        OpenPanel(PanelId.Drawer, surface.Monitor);
    }

    /// <summary>A folded window's card was clicked: the window is unfolded and the desk steps aside so that it can be seen.</summary>
    private void OnCardActivated(CardInfo card)
    {
        var result = ReopenFoldedWindow(card.Handle);
        if (result.IsOk || result.Outcome == CommandOutcome.Gone) return;      // a window that is gone has no card for long
        var reason = result.Outcome == CommandOutcome.Refused
            ? "It may belong to a program that runs with more rights than the desk, which Windows does not let the desk change. "
            : string.Empty;
        Tell("Windows", "A window would not unfold", $"\"{Short(card.Title)}\" could not be brought back. {reason}You can bring it back from the taskbar.", LetterKind.Warning, "unfold-refused");
    }

    /// <summary>
    /// The desk was in front and lost the keyboard to another window (the person chose one from the taskbar, say). It steps back behind the windows so that the window can
    /// be seen, unless the keyboard went to one of the desk's own pieces (a panel or a slip), which is not leaving the desk at all.
    /// </summary>
    private void OnDeskAbandoned()
    {
        _abandonTimer?.Dispose();
        _abandonTimer = _scheduler.After(TimeSpan.FromMilliseconds(120), () =>
        {
            _abandonTimer = null;
            if (_disposed || _quitting || _presence != DeskPresence.Forward) return;
            if (_panels.IsOpen || BelongsToDesk(_platform.Windows.Foreground)) return;
            _log.Debug("Desk", "abandoned");
            SetPresence(DeskPresence.Behind, restoreFocus: false);
        });
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the pictures of the room

    /// <summary>Asks for the room on every screen as the settings and the graphics level now describe it. Asking for what is already shown does nothing.</summary>
    private void RequestRooms()
    {
        if (_disposed || _presence == DeskPresence.Away) return;
        var settings = _settings.Current;
        var quality = _quality.Current;
        var reading = _ticker.Reading();
        foreach (var surface in _surfaces.Values)
            _room.Request(surface.Slot, RoomSpec.From(settings, quality, surface.Size), reading);
    }

    private void OnRoomReady(RoomFrame frame)
    {
        if (_disposed) return;
        if (_surfaces.TryGetValue(frame.Slot, out var surface)) surface.SetFrame(frame);
        _quality.Report(frame);
    }

    private void OnConsoleDrawn(RoomFrame frame, RectI area)
    {
        if (_disposed) return;
        if (_surfaces.TryGetValue(frame.Slot, out var surface)) surface.ConsoleChanged(frame, area);
    }

    private void OnRoomFailed(string slot, Exception error)
    {
        if (_disposed) return;
        _log.Warn("Desk", "room.failed", ("screen", slot), ("error", error.Message));
        Tell("Graphics", "The desk could not draw the room",
            "The room could not be drawn for one of your screens, so that screen shows plain dark wood. A lower graphics level may help: Settings, then Graphics.", LetterKind.Error, "room-failed");
    }

    private void OnQualitySteppedDown(QualityProfile profile, string sentence)
    {
        if (_disposed) return;
        Tell("Graphics", "The desk now draws the room more simply", sentence + " You can choose a level yourself in Settings, under Graphics.", LetterKind.Info, "quality");
        RequestRooms();
    }

    /// <summary>Once a second the lit display on the console is given the time (and the volume).</summary>
    private void PublishConsole(ConsoleReading reading)
    {
        if (_disposed) return;
        foreach (var surface in _surfaces.Values)
            if (surface.Level != DeskLevel.Hidden && surface.Frame is { IsDraft: false } frame) _room.UpdateConsole(frame, reading);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- folded windows

    private IReadOnlyList<CardInfo> CardsNow() => _folded.Items.Select(CardInfo.From).ToList();

    private void UpdateCards()
    {
        var cards = CardsNow();
        foreach (var surface in _surfaces.Values) surface.SetCards(cards);
    }

    /// <summary>Unfolds one window. When the desk is in front it steps aside so that the window is seen. The result says why when the window would not unfold.</summary>
    private CommandResult ReopenFoldedWindow(nint handle)
    {
        var result = _shell.Reopen(handle);
        if (!result.IsOk)
        {
            _log.Info("Desk", "unfold.refused", ("outcome", result.Outcome.ToString()), ("code", result.ErrorCode));
            return result;
        }
        if (_presence == DeskPresence.Forward) SetPresence(DeskPresence.Behind, restoreFocus: false);
        return result;
    }

    /// <summary>Unfolds every folded window (without taking the keyboard for any of them) and steps aside. Returns how many were asked.</summary>
    private int UnfoldAll()
    {
        var asked = 0;
        foreach (var sheet in _shell.FoldedSheets)
            if (_platform.Windows.Restore(sheet.Handle).IsOk) asked++;
        _log.Info("Desk", "unfold.all", ("windows", asked));
        if (asked > 0 && _presence == DeskPresence.Forward) SetPresence(DeskPresence.Behind, restoreFocus: false);
        return asked;
    }

    private IEnumerable<JournalEntry> CurrentJournalEntries() =>
        _shell.FoldedSheets.Where(s => s.FoldedByDesk)
            .Select(s => new JournalEntry((long)s.Handle, s.Info.ProcessId, s.Info.ClassName, s.Title, s.WasMaximizedWhenFolded, s.FoldedAt ?? _clock()));

    /// <summary>Writes down which windows the desk has folded, so that a crash cannot leave them lost: the next start brings them back.</summary>
    private void UpdateJournal()
    {
        if (_disposed || _exitPrepared) return;
        try { _journal.Update(_presence != DeskPresence.Away, CurrentJournalEntries()); }
        catch (Exception ex) { _log.Warn("Desk", "journal.update.failed", ("error", ex.Message)); }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- panels

    private bool OpenPanel(PanelId id, MonitorInfo? monitor, PanelOpenOptions? options = null)
    {
        if (_disposed || _quitting || monitor is null) return false;
        return _panels.Open(id, monitor, options);
    }

    private void TogglePanel(PanelId id)
    {
        if (_disposed || _quitting) return;
        var monitor = MonitorForCommand();
        if (monitor is null) return;
        _panels.Toggle(id, monitor);
    }

    private void OnPanelOpened(PanelId id)
    {
        if (id == PanelId.Post) _slips.Dismiss();
        if (_presence != DeskPresence.Forward) return;
        if (_panels.Monitor is { } monitor && _surfaces.TryGetValue(monitor.Name, out var surface))
            surface.LookAt(DeskTargets.For(id));
    }

    private void OnPanelClosed(PanelId id)
    {
        if (_presence != DeskPresence.Forward) return;
        foreach (var surface in _surfaces.Values) surface.LookAtDesk();
        FocusSurface();
    }

    private void OnPanelAnnounced(string text) => _log.Debug("Panels", "announce", ("text", text));

    // ------------------------------------------------------------------------------------------------------------------------------- the person's letters

    /// <summary>Puts a letter in the post box. The desk's own messages only: nothing here comes from another program.</summary>
    private void Tell(string source, string title, string body, LetterKind kind = LetterKind.Info, string? group = null)
    {
        try { _post.Add(source, title, body, kind, group); }
        catch (Exception ex) { _log.Warn("Post", "add.failed", ("error", ex.Message)); }
    }

    private void OnLetterArrived(Letter letter)
    {
        if (_disposed || _quitting) return;
        RefreshTray();
        // a slip comes up only when the desk is in use, the person asked for slips, and they are not already reading the post box
        if (!_settings.Current.Post.ShowToast || _presence == DeskPresence.Away || _panels.Current == PanelId.Post) return;
        // nor while the screen is locked, nor while Windows says a full-screen program or a presentation is in front: the letter waits in the post box
        if (_sessionLocked || MustNotInterrupt()) return;
        _slips.Show(letter);
        _sounds.Play(DeskSound.Bell);
    }

    /// <summary>Windows' answer to "may the person be interrupted?". An answer that cannot be had counts as yes.</summary>
    private bool MustNotInterrupt()
    {
        try { return _platform.DoNotInterrupt; }
        catch (Exception ex) { _log.Debug("Post", "interrupt.query.failed", ("error", ex.Message)); return false; }
    }

    private void OnSlipClicked(Letter letter) => Safe("slip.clicked", () => OpenPanel(PanelId.Post, MonitorForCommand()));

    private static string Short(string text, int most = 60)
    {
        var flat = LetterSlips.Flatten(text, most + 1);
        return flat.Length <= most ? flat : flat[..most].TrimEnd() + "...";
    }

    private void Safe(string what, Action action)
    {
        try { action(); }
        catch (Exception ex) { _log.Error("Desk", what + ".failed", ex); }
    }
}
