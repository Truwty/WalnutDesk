using System.Numerics;
using WalnutDesk.Components.Ui;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.Windows;
using WalnutDesk.Rendering.Drawing;
using WalnutDesk.Rendering.Materials;
using WalnutDesk.Rendering.Stage;
using WalnutDesk.Rendering.Stage.Furniture;
using WalnutDesk.Rendering.Text;
using WalnutDesk.Settings;

namespace WalnutDesk.Components.Panels;

/// <summary>
/// The Control Panel. A console of dials, plates and keys that shows what the computer really says: the volume (and follows it when something else changes it), the
/// network, Bluetooth, battery and processor, the screen's backlight (or says plainly that it cannot be changed), and a separate lamp for the room. What this
/// program cannot change is not pretended: those plates have a button that opens the right page of Windows' own Settings. Lock, Sign out, Restart and Shut down
/// each ask first, and none of them forces programs closed.
/// </summary>
public sealed class ControlPanelPanel : PanelBase
{
    /// <summary>The colours of the metal face and the scope's glass and trace (a test checks the writing on them can be read).</summary>
    internal static readonly Rgba MetalTop = Rgba.FromHex(0x34343A), MetalBottom = Rgba.FromHex(0x1B1B1F), ScopeGlass = Rgba.FromHex(0x06180C), ScopeTrace = Rgba.FromHex(0x72F59A);

    private readonly Scope _scope = new();
    private readonly Label _batteryBig = new() { Font = LabelFont.SerifBold, SizeDp = 24f, Align = TextAlign.Center };
    private readonly Label _batterySmall = new() { SizeDp = 12f, Tone = Tone.Soft, Align = TextAlign.Center, Wrap = true };
    private readonly Label _networkBig = new() { Font = LabelFont.SerifBold, SizeDp = 24f, Align = TextAlign.Center };
    private readonly Label _networkSmall = new() { SizeDp = 12f, Tone = Tone.Soft, Align = TextAlign.Center, Wrap = true };
    private readonly Label _bluetoothBig = new() { Font = LabelFont.SerifBold, SizeDp = 24f, Align = TextAlign.Center };
    private readonly Label _bluetoothSmall = new() { SizeDp = 12f, Tone = Tone.Soft, Align = TextAlign.Center, Wrap = true };
    private readonly Button _networkSettings = new("Network settings", style: ButtonStyle.OnDark) { SizeDp = 13f };
    private readonly Button _bluetoothSettings = new("Bluetooth settings", style: ButtonStyle.OnDark) { SizeDp = 13f };
    private readonly Button _soundSettings = new("Sound settings", style: ButtonStyle.OnDark) { SizeDp = 13f };
    private readonly Button _displaySettings = new("Display settings") { SizeDp = 13f };

    private readonly Dial _volume = new() { Name = "Volume" };
    private readonly Label _volumeText = new() { SizeDp = 15f, Tone = Tone.OnDark, Align = TextAlign.Center, Font = LabelFont.SansBold };
    private readonly Toggle _mute = new("Mute") { OnDark = true };

    private readonly Slider _lamp = new() { Name = "Lamp brightness", Minimum = 0.3, Maximum = 1.5, Step = 0.05 };
    private readonly Label _lampText = new() { SizeDp = 13f, Align = TextAlign.Right };
    private readonly Slider _screen = new() { Name = "Screen brightness", Minimum = 0.0, Maximum = 1.0, Step = 0.01 };
    private readonly Label _screenText = new() { SizeDp = 13f, Align = TextAlign.Right };
    private readonly Label _screenNote = new() { SizeDp = 12f, Tone = Tone.Soft, Wrap = true };

    private readonly PowerKey _lock = new(PowerAction.Lock, "Lock", Glyph.Lock, Rgba.FromHex(0x3B63B8));
    private readonly PowerKey _signOut = new(PowerAction.SignOut, "Sign out", Glyph.SignOut, Rgba.FromHex(0x2F7A45));
    private readonly PowerKey _restart = new(PowerAction.Restart, "Restart", Glyph.Restart, Rgba.FromHex(0xA0612F));
    private readonly PowerKey _shutDown = new(PowerAction.ShutDown, "Shut down", Glyph.Power, Rgba.FromHex(0xB02A2A));

    private readonly List<(RectF Rect, string Title, Rgba? Lamp)> _plates = new();
    private RectF _interior;
    private RectF _topRow;
    private RectF _volumeCaption;
    private ControlPanelPlan? _plan;
    private PixelBuffer? _frameWood;
    private (int W, int H) _woodSize;
    private IDisposable? _loadTimer;
    private bool _subscribed;
    private bool _networkLamp, _bluetoothLamp;

    public ControlPanelPanel(PanelServices services) : base(services, PanelId.Control, "Control Panel")
    {
        HeaderOnDark = true;
        // the order they are added in is the order the Tab key and a screen reader visit them: the way the console reads, top to bottom
        foreach (var w in new Widget[]
                 {
                     _scope, _batteryBig, _batterySmall, _networkBig, _networkSmall, _networkSettings, _bluetoothBig, _bluetoothSmall, _bluetoothSettings,
                     _volume, _volumeText, _mute, _soundSettings, _lamp, _lampText, _screen, _screenText, _screenNote, _displaySettings, _lock, _signOut, _restart, _shutDown,
                 })
            Content.Add(w);

        _volume.Format = v => $"{Math.Round(v * 100)} percent";
        _volume.Changed += v => SetVolume(v);
        _mute.Changed += SetMuted;
        _lamp.Format = v => $"{Math.Round(v * 100)} percent";
        _lamp.Changed += v => _lampText.Text = LampText(v);
        _lamp.Committed += SetLamp;
        _screen.Format = v => $"{Math.Round(v * 100)} percent";
        _screen.Changed += v => SetScreenText($"{Math.Round(v * 100)}%");
        _screen.Committed += SetBrightness;
        _soundSettings.Clicked += () => OpenSettings(SettingsPage.Sound, "Sound");
        _networkSettings.Clicked += () => OpenSettings(SettingsPage.Network, "Network");
        _bluetoothSettings.Clicked += () => OpenSettings(SettingsPage.Bluetooth, "Bluetooth");
        _displaySettings.Clicked += () => OpenSettings(SettingsPage.Display, "Display");
        foreach (var key in new[] { _lock, _signOut, _restart, _shutDown }) { var k = key; k.Activated += () => AskPower(k.Action); }
    }

    public override SizeI PreferredSize(float scale, SizeI available)
    {
        // larger text needs a larger console (not in proportion: the plates have room to spare)
        var grow = Math.Max(1f, MathF.Sqrt(Theme.TextScale));
        return FitTo(scale, available, 900f, 700f, 620f, 540f, grow);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- life

    protected override void OnOpening()
    {
        Subscribe(true);
        _scope.Reset();
        StartLoadTimer();
        Refresh();
        SampleLoad();
        Root.Focus(_volume, announce: false);
        Say(string.Empty);
    }

    /// <summary>
    /// The plates are as tall as what is written on them (the battery, the network, Bluetooth), and the scope is there or not as the settings say, so the console is not the same
    /// before the computer has been read as after. Read it now, without opening, so that the 3D console made in advance is the one the first opening finds.
    /// </summary>
    protected override void OnPrepare()
    {
        _scope.Visible = Services.Settings.Current.Panel.ShowLoad;
        Refresh();
    }

    /// <summary>Reads the processor and memory every second, two seconds or five, as the settings say, and not at all when the person has hidden them.</summary>
    private void StartLoadTimer()
    {
        _loadTimer?.Dispose();
        _loadTimer = null;
        var panel = Services.Settings.Current.Panel;
        _scope.Visible = panel.ShowLoad;
        if (!panel.ShowLoad || !IsOpen) return;
        var every = panel.Polling switch { PanelPolling.Fast => 1, PanelPolling.Slow => 5, _ => 2 };
        _loadTimer = Services.Scheduler.Every(TimeSpan.FromSeconds(every), SampleLoad);
    }

    protected override void OnClosed()
    {
        Subscribe(false);
        _loadTimer?.Dispose();
        _loadTimer = null;
    }

    protected override void OnDispose() => OnClosed();

    private void Subscribe(bool on)
    {
        if (on == _subscribed) return;
        _subscribed = on;
        if (on) { Services.System.Changed += Refresh; Services.Settings.Changed += OnSettings; }
        else { Services.System.Changed -= Refresh; Services.Settings.Changed -= OnSettings; }
    }

    private void OnSettings(DeskSettings before, DeskSettings after)
    {
        if (before.Lighting.LampIntensity != after.Lighting.LampIntensity) ShowLamp();
        if (before.Panel != after.Panel)
        {
            var wasShown = _scope.Visible;
            StartLoadTimer();
            if (_scope.Visible && !wasShown) SampleLoad();
            if (Size.Width > 1) Layout();
            Root.RequestPaint();
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- what the computer says

    private static string LampText(double v) => $"{Math.Round(v * 100)}%";

    /// <summary>The figure on the Screen plate, with a name a screen reader can use on its own ("Screen: 70%").</summary>
    private void SetScreenText(string text)
    {
        _screenText.Text = text;
        _screenText.Name = "Screen: " + text;
    }

    private void ShowLamp()
    {
        var v = Services.Settings.Current.Lighting.LampIntensity;
        _lamp.SetSilently(v);
        _lampText.Text = LampText(_lamp.Value);
        Root.RequestPaint();
    }

    /// <summary>Reads everything again. Called when the panel opens and whenever Windows says the volume, network or power changed (whoever changed it).</summary>
    private void Refresh()
    {
        var volume = Services.System.GetVolume();
        _volume.Enabled = _mute.Enabled = volume.Available;
        _volume.SetSilently(volume.Level);
        if (_mute.Checked != volume.Muted) _mute.Set(volume.Muted, notify: false);
        _volumeText.Text = !volume.Available ? "No sound device" : volume.Muted ? "Muted" : $"{Math.Round(volume.Level * 100)}%";
        _volume.Name = "Volume";

        var network = Services.System.GetNetwork();
        (_networkBig.Text, _networkSmall.Text, _networkLamp) = !network.Known ? ("Unknown", "Windows did not say whether this computer is online.", false)
            : !network.Connected ? ("Offline", "Not connected to a network.", false)
            : (network.Kind switch { LinkKind.WiFi => "Wi-Fi", LinkKind.Ethernet => "Ethernet", LinkKind.Mobile => "Mobile", _ => "Online" }, network.Name.Length > 0 ? network.Name : "Connected", true);
        _networkBig.Name = "Network: " + _networkBig.Text;
        _networkSmall.Name = _networkSmall.Text;

        var bluetooth = Services.System.GetBluetooth();
        (_bluetoothBig.Text, _bluetoothSmall.Text, _bluetoothLamp) = bluetooth.Presence switch
        {
            RadioPresence.Absent => ("None", "No Bluetooth adapter was found.", false),
            RadioPresence.Present when bluetooth.IsOn == true => ("On", "The Bluetooth radio is on.", true),
            RadioPresence.Present when bluetooth.IsOn == false => ("Off", "The Bluetooth radio is off.", false),
            RadioPresence.Present => ("Present", "Adapter found; on or off can't be read here.", true),
            _ => ("Unknown", "Windows did not say whether there is a Bluetooth adapter.", false),
        };
        _bluetoothBig.Name = "Bluetooth: " + _bluetoothBig.Text;
        _bluetoothSmall.Name = _bluetoothSmall.Text;

        var battery = Services.System.GetBattery();
        (_batteryBig.Text, _batterySmall.Text) = battery.HasBattery
            ? ($"{Math.Round(Math.Clamp(battery.Level, 0f, 1f) * 100)}%", battery.OnAc ? "Plugged in" : "On battery")
            : ("LINE", "Mains power, no battery.");
        _batteryBig.Name = "Battery: " + _batteryBig.Text;
        _batterySmall.Name = _batterySmall.Text;

        var brightness = Services.System.GetBrightness();
        _screen.Enabled = brightness.Supported;
        _screen.Visible = brightness.Supported;      // a slider that cannot be moved would only show a stale number
        if (brightness.Supported)
        {
            _screen.SetSilently(brightness.Level);
            SetScreenText($"{Math.Round(_screen.Value * 100)}%");
            _screenNote.Text = string.Empty;
        }
        else
        {
            SetScreenText("NO BACKLIGHT");
            _screenNote.Text = string.IsNullOrWhiteSpace(brightness.Reason) ? "Windows does not let programs change this screen's brightness." : brightness.Reason;
        }
        _screenNote.Visible = !brightness.Supported;
        ShowLamp();
        UpdateLayoutDependentState();
        Root.RequestPaint();
    }

    private void UpdateLayoutDependentState()
    {
        if (Size.Width > 1) Layout();
    }

    private void SampleLoad()
    {
        if (!_scope.Visible) return;
        var (cpu, memory) = Services.System.GetLoad();
        _scope.Push(cpu, memory);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the person's changes

    private void SetVolume(double level)
    {
        if (!Services.System.SetVolume((float)level))
        {
            Say("Windows would not change the volume.", Tone.Danger);
            Refresh();
            return;
        }
        _volumeText.Text = _mute.Checked ? "Muted" : $"{Math.Round(level * 100)}%";
        Root.RequestPaint();
    }

    private void SetMuted(bool muted)
    {
        if (!Services.System.SetMuted(muted))
        {
            Say("Windows would not change the sound.", Tone.Danger);
            Refresh();
            return;
        }
        _volumeText.Text = muted ? "Muted" : $"{Math.Round(_volume.Value * 100)}%";
        Say(muted ? "Sound muted." : "Sound on.");
        Root.RequestPaint();
    }

    private void SetBrightness(double level)
    {
        if (!Services.System.SetBrightness((float)level))
        {
            Say("Windows would not change the screen's brightness.", Tone.Danger);
            Refresh();
        }
    }

    /// <summary>The lamp is a picture of a lamp in the room: it is changed when the knob is let go, because drawing the room again takes a moment.</summary>
    private void SetLamp(double level)
    {
        Services.Settings.Update(s => s with { Lighting = s.Lighting with { LampIntensity = level } });
        Say($"Lamp at {Math.Round(level * 100)}%.");
    }

    private void OpenSettings(SettingsPage page, string name)
    {
        if (Services.System.OpenSettings(page)) Say("Opened " + name + " settings in Windows.");
        else Say("Windows Settings could not be opened.", Tone.Danger);
    }

    private void AskPower(PowerAction action)
    {
        var (title, message, confirm, dangerous) = action switch
        {
            PowerAction.Lock => ("Lock the computer?", "The screen locks and you will need to sign in again. Programs keep running.", "Lock", false),
            PowerAction.SignOut => ("Sign out?", "Programs are asked to close; any that have unsaved work will ask you what to do, and may stop the sign-out.", "Sign out", true),
            PowerAction.Restart => ("Restart the computer?", "Programs are asked to close first; any that have unsaved work will ask you what to do, and may stop the restart.", "Restart", true),
            _ => ("Shut down the computer?", "Programs are asked to close first; any that have unsaved work will ask you what to do, and may stop the shutdown.", "Shut down", true),
        };
        Ask(title, message, confirm, dangerous, () =>
        {
            if (Services.System.Execute(action)) Say(action switch { PowerAction.Lock => "Locking the computer.", PowerAction.SignOut => "Signing out.", PowerAction.Restart => "Restarting.", _ => "Shutting down." });
            else Say("Windows did not accept that request. Nothing was changed.", Tone.Danger);
        });
    }

    // ------------------------------------------------------------------------------------------------------------------------------- layout

    protected override void Layout()
    {
        // the console has room round its face for the walnut cheeks at its sides, a little above it, and the plinth it stands on below; when large text or a small screen
        // leaves the parts too little room that frame gives way (a half, then all of it) before any control is squeezed. The flat high-contrast drawing has no frame.
        foreach (var k in Theme.HighContrast ? new[] { 0f } : new[] { 1f, 0.5f, 0f })
            if (LayOut(k)) return;
    }

    /// <summary>Lays everything out with this much of the frame's margins. Returns whether the parts got all the room they ask for.</summary>
    private bool LayOut(float frame)
    {
        var sideM = Px(44f) * frame;
        var topM = Px(28f) * frame;
        var bottomM = Px(44f) * frame;
        _interior = new RectF(sideM, topM, Math.Max(1f, Size.Width - 2 * sideM), Math.Max(1f, Size.Height - topM - bottomM));
        _plan = null;
        var body = LayoutFrame(Lay.Inset(_interior, Px(18f), Px(12f)));
        var gap = Px(12f);
        _plates.Clear();

        // What each part needs, worked out first: a small screen or large text takes the spare room away before it squeezes any part.
        var titleRow = Math.Max(Px(18f), Ui.LineHeight(Theme.Sans, 11f));
        var buttonH = Math.Max(Px(32f), Ui.LineHeight(Theme.Sans, 13f) + Px(10f));
        var bigH = Ui.LineHeight(Theme.SerifBold, 24f);
        var keyLabelH = Math.Max(Px(20f), Ui.LineHeight(Theme.SansBold, 12f));

        var topCols = _scope.Visible ? Lay.Cols(new RectF(body.X, body.Y, body.Width, 1f), gap, -1.05f, -1f, -1.25f, -1.25f) : Lay.Cols(new RectF(body.X, body.Y, body.Width, 1f), gap, -1f, -1.25f, -1.25f);
        var first = _scope.Visible ? 1 : 0;
        float PlateNeed(RectF column, Label small, bool hasButton) => Px(16f) + titleRow + bigH + small.HeightFor(Ui, Math.Max(1f, column.Width - Px(20f))) + (hasButton ? buttonH + Px(6f) : 0f);
        var needTop = Math.Max(PlateNeed(topCols[first], _batterySmall, false), Math.Max(PlateNeed(topCols[first + 1], _networkSmall, true), PlateNeed(topCols[first + 2], _bluetoothSmall, true)));
        if (_scope.Visible) needTop = Math.Max(needTop, Px(120f));

        var muteNeed = Px(2f) + Px(36f) + Px(10f) + Ui.TextWidth(Theme.Sans, 14f, _mute.Text) + Px(8f);
        var soundNeed = Ui.TextWidth(Theme.Sans, 13f, _soundSettings.Text) + Px(26f);
        var leftW = Math.Min(body.Width * 0.6f, Math.Max(body.Width * 0.3f, muteNeed + gap + soundNeed));
        var rightW = Math.Max(1f, body.Width - leftW - gap * 2f);
        var displayW = Math.Min(rightW * 0.5f, Math.Max(Px(150f), Ui.TextWidth(Theme.Sans, 13f, _displaySettings.Text) + Px(26f)));
        var lampNeed = Px(16f) + titleRow + Px(2f) + Px(28f) + Px(4f);
        var screenNeed = Px(16f) + titleRow + Px(2f) + (_screen.Visible ? Px(28f) + Px(2f) + buttonH
            : Math.Max(buttonH, _screenNote.HeightFor(Ui, Math.Max(1f, rightW - Px(28f) - displayW - Px(12f)))));
        var needLeft = titleRow + Px(110f) + Px(26f) + buttonH + Px(4f);
        var needMid = Math.Max(needLeft, lampNeed + gap + screenNeed);

        var keys = new[] { _lock, _signOut, _restart, _shutDown };
        var keyLabelW = keys.Max(k => Ui.TextWidth(Theme.SansBold, 12f, k.Label.ToUpperInvariant()));
        var needKeys = Px(80f) + Px(4f) + keyLabelH;

        var needs = new[] { needTop, needMid, needKeys };
        var weights = new[] { 0.6f, 2.0f, 0.8f };
        var available = Math.Max(1f, body.Height - gap * 2f);
        var free = available - needs.Sum();
        var fits = free >= 0f;
        var heights = new float[3];
        for (var i = 0; i < 3; i++) heights[i] = free >= 0f ? needs[i] + free * weights[i] / weights.Sum() : needs[i] * available / needs.Sum();
        var rows = new RectF[3];
        var y = body.Y;
        for (var i = 0; i < 3; i++) { rows[i] = new RectF(body.X, y, body.Width, heights[i]); y += heights[i] + gap; }

        // the top row: the scope (when the person wants the load shown), then battery, network and Bluetooth
        _topRow = rows[0];
        var top = _scope.Visible ? Lay.Cols(rows[0], gap, -1.05f, -1f, -1.25f, -1.25f) : Lay.Cols(rows[0], gap, -1f, -1.25f, -1.25f);
        if (_scope.Visible)
        {
            var scopeSize = Math.Min(top[0].Width, top[0].Height);
            _scope.Bounds = new RectF(top[0].X + (top[0].Width - scopeSize) / 2f, top[0].Y + (top[0].Height - scopeSize) / 2f, scopeSize, scopeSize);
        }

        void Plate(RectF cell, string title, Label big, Label small, Rgba? lamp, Button? button)
        {
            var plateArea = button is null ? cell : new RectF(cell.X, cell.Y, cell.Width, Math.Max(1f, cell.Height - buttonH - Px(6f)));
            _plates.Add((plateArea, title, lamp));
            var inner = Lay.Inset(plateArea, Px(10f), Px(8f));
            big.Bounds = new RectF(inner.X, inner.Y + titleRow, inner.Width, bigH);
            small.Bounds = new RectF(inner.X, big.Bounds.Bottom, inner.Width, Math.Max(1f, inner.Bottom - big.Bounds.Bottom));
            if (button is not null) button.Bounds = new RectF(cell.X, cell.Bottom - buttonH, cell.Width, buttonH);
        }
        var on = Rgba.FromHex(0x58D26F);
        var off = Rgba.FromHex(0x6B6B62);
        Plate(top[first], "BATTERY", _batteryBig, _batterySmall, null, null);
        Plate(top[first + 1], "NETWORK", _networkBig, _networkSmall, _networkLamp ? on : off, _networkSettings);
        Plate(top[first + 2], "BLUETOOTH", _bluetoothBig, _bluetoothSmall, _bluetoothLamp ? on : off, _bluetoothSettings);

        // the middle row: the volume dial on the left, the lamp and the screen on the right
        var leftCol = new RectF(rows[1].X, rows[1].Y, leftW, rows[1].Height);
        var rightCol = new RectF(leftCol.Right + gap * 2f, rows[1].Y, rightW, rows[1].Height);
        _volumeCaption = new RectF(leftCol.X, leftCol.Y, leftCol.Width, titleRow);
        var lowest = new RectF(leftCol.X, leftCol.Bottom - buttonH, leftCol.Width, buttonH);
        // the Mute switch gets the room its words need first; the Sound settings button takes what is left (and says only "Sound" if that is short)
        var soundW = Math.Min(Math.Max(Px(150f), soundNeed), Math.Max(Px(72f), lowest.Width - muteNeed - gap));
        _soundSettings.Text = soundW + 0.5f >= soundNeed ? "Sound settings" : "Sound";
        _soundSettings.Bounds = new RectF(lowest.Right - soundW, lowest.Y, soundW, buttonH);
        _mute.Bounds = new RectF(lowest.X, lowest.Y, Math.Max(1f, lowest.Width - soundW - gap), buttonH);
        var readout = new RectF(leftCol.X, lowest.Y - Px(26f), leftCol.Width, Px(22f));
        _volumeText.Bounds = readout;
        var dialArea = RectF.FromLtrb(leftCol.X, _volumeCaption.Bottom, leftCol.Right, readout.Y);
        var dialSize = Math.Max(1f, Math.Min(dialArea.Width, dialArea.Height));
        _volume.Bounds = new RectF(dialArea.X + (dialArea.Width - dialSize) / 2f, dialArea.Y, dialSize, dialSize);

        var spare = rightCol.Height - gap - lampNeed - screenNeed;
        var lampH = spare >= 0f ? lampNeed + spare * 0.4f : (rightCol.Height - gap) * lampNeed / (lampNeed + screenNeed);
        var lampPlate = new RectF(rightCol.X, rightCol.Y, rightCol.Width, lampH);
        var screenPlate = new RectF(rightCol.X, lampPlate.Bottom + gap, rightCol.Width, Math.Max(1f, rightCol.Bottom - lampPlate.Bottom - gap));

        _plates.Add((lampPlate, "LAMP", null));
        var lampInner = Lay.Inset(lampPlate, Px(14f), Px(8f));
        _lampText.Bounds = new RectF(lampInner.Right - Px(80f), lampInner.Y, Px(80f), titleRow);
        _lamp.Bounds = new RectF(lampInner.X, lampInner.Y + titleRow + Px(2f), lampInner.Width, Math.Max(Px(28f), lampInner.Bottom - lampInner.Y - titleRow - Px(2f)));

        _plates.Add((screenPlate, "SCREEN", null));
        var screenInner = Lay.Inset(screenPlate, Px(14f), Px(8f));
        _screenText.Bounds = new RectF(screenInner.Right - Px(150f), screenInner.Y, Px(150f), titleRow);
        _screen.Bounds = new RectF(screenInner.X, screenInner.Y + titleRow + Px(2f), screenInner.Width, Px(28f));
        var underTitle = screenInner.Y + titleRow + Px(2f);
        var lower = RectF.FromLtrb(screenInner.X, _screen.Visible ? _screen.Bounds.Bottom + Px(2f) : underTitle, screenInner.Right, screenInner.Bottom);
        _displaySettings.Bounds = new RectF(lower.Right - displayW, lower.Bottom - Math.Min(buttonH, Math.Max(1f, lower.Height)), displayW, Math.Min(buttonH, Math.Max(1f, lower.Height)));
        _screenNote.Bounds = new RectF(lower.X, lower.Y, Math.Max(1f, lower.Width - displayW - Px(12f)), Math.Max(1f, lower.Height));

        // the bottom row: the four keys, in the order the Tab key visits them
        var keyRow = rows[2];
        var keyW = Math.Min((keyRow.Width - gap * 3f) / 4f, Math.Max(Px(130f), keyLabelW + Px(16f)));
        var total = keyW * 4f + gap * 3f;
        var x = keyRow.X + (keyRow.Width - total) / 2f;
        foreach (var key in keys)
        {
            key.Bounds = new RectF(x, keyRow.Y, keyW, keyRow.Height);
            x += keyW + gap;
        }
        return fits;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- painting

    /// <summary>Where the parts of the console are on this panel's picture, for the 3D furniture to be built round them.</summary>
    private ControlPanelPlan MakePlan()
    {
        var shelf = RectF.FromLtrb(_interior.X + Px(8f), _topRow.Y - Px(10f), _interior.Right - Px(8f), _topRow.Bottom + Px(8f));
        var keys = new[] { _lock, _signOut, _restart, _shutDown };
        return new ControlPanelPlan
        {
            Width = Size.Width,
            Height = Size.Height,
            Scale = Ui.Scale,
            Face = _interior,
            Shelf = shelf,
            Windows = _plates.Select(p => p.Rect).ToArray(),
            Scope = _scope.Visible ? _scope.Disc(Ui) : null,
            Dial = _volume.Disc(Ui),
            Keys = keys.Select(k => k.Disc(Ui)).ToArray(),
            KeyColours = keys.Select(k => StageMaterials.Linear(k.Colour.R, k.Colour.G, k.Colour.B)).ToArray(),
        };
    }

    protected override void PaintBackdrop(Canvas canvas)
    {
        var t = Theme;
        var radius = Px(14f);
        _volume.Mounted = _scope.Mounted = false;
        foreach (var key in new[] { _lock, _signOut, _restart, _shutDown }) key.Mounted = false;
        if (t.HighContrast)
        {
            canvas.FillRoundRect(Area, radius, Ui.Brush(t.Paper));
            Ui.StrokeRound(canvas, Area, 14f, 2f, t.Ink);
            foreach (var (rect, title, _) in _plates)
            {
                Ui.StrokeRound(canvas, rect, 6f, 2f, t.Ink);
                Ui.DrawText(canvas, title, t.SansBold, 11f, new RectF(rect.X + Px(10f), rect.Y + Px(6f), rect.Width - Px(20f), Px(16f)), t.Ink, TextAlign.Left);
            }
            Ui.DrawText(canvas, "VOLUME", t.SansBold, 11f, _volumeCaption, t.Ink, TextAlign.Center);
            return;
        }

        // the console itself is a solid 3D piece, drawn once in the background and kept; until it has come the flat drawing below stands in
        _plan ??= MakePlan();
        var plan = _plan;
        if (Furniture(plan.Signature(), () => ControlPanelSet.Create(plan).Scene) is { } shot)
        {
            ShowShot(canvas, shot);
            _volume.Mounted = _scope.Mounted = true;
            foreach (var key in new[] { _lock, _signOut, _restart, _shutDown }) key.Mounted = true;
            PaintCards(canvas, mounted: true);
            Ui.DrawText(canvas, "VOLUME", t.SansBold, 11f, _volumeCaption, t.OnDark.WithAlpha(0.9f), TextAlign.Center);
            return;
        }

        if (_frameWood is null || _woodSize != (Size.Width, Size.Height))
        {
            _woodSize = (Size.Width, Size.Height);
            var s = Services.Settings.Current.Room;
            _frameWood = WoodSwatch.Render(Size.Width, Size.Height, 22f * Math.Max(0.6f, Ui.Scale), s.Seed + 2, (float)s.WoodTone, (float)s.Grain, GrainDirection.Vertical, 1.15f, 0.8f);
        }
        canvas.FillRoundRect(Area, radius, PanelArt.PictureBrush(_frameWood, 0, 0));
        Ui.StrokeRound(canvas, Area, 14f, 1.5f, t.WoodDark);
        canvas.StrokeRoundRect(Area.Inflate(-Px(1.5f)), radius - Px(1.5f), Math.Max(1f, Px(1f)), Ui.Brush(Rgba.White), 0.14f);

        // the metal face of the console, finely brushed
        var metal = Brush.Linear(new Vector2(0, _interior.Y), new Vector2(0, _interior.Bottom), (0f, MetalTop), (0.5f, Rgba.FromHex(0x26262B)), (1f, MetalBottom));
        canvas.FillRoundRect(_interior, Px(8f), metal);
        canvas.PushClip(_interior.Outer());
        for (var y = (int)_interior.Y; y < _interior.Bottom; y += 3) canvas.FillRect(new RectF(_interior.X, y, _interior.Width, 1f), Ui.Brush(Rgba.White), y % 2 == 0 ? 0.025f : 0.01f);
        canvas.PopClip();
        canvas.StrokeRoundRect(_interior.Inflate(-Px(1f)), Px(8f), Px(2f), Ui.Brush(Rgba.Black), 0.5f);
        foreach (var (cx, cy) in new[] { (_interior.X + Px(12f), _interior.Y + Px(12f)), (_interior.Right - Px(12f), _interior.Y + Px(12f)), (_interior.X + Px(12f), _interior.Bottom - Px(12f)), (_interior.Right - Px(12f), _interior.Bottom - Px(12f)) })
        {
            canvas.FillCircle(cx, cy, Px(4f), Ui.Brush(t.Brass));
            canvas.FillRect(new RectF(cx - Px(3f), cy - Px(0.5f), Px(6f), Math.Max(1f, Px(1f))), Ui.Brush(Rgba.Black), 0.6f);
        }

        PaintCards(canvas, mounted: false);
        Ui.DrawText(canvas, "VOLUME", t.SansBold, 11f, _volumeCaption, t.OnDark.WithAlpha(0.9f), TextAlign.Center);
    }

    /// <summary>The printed cards in the windows. With the 3D console they sit under its brass bezels (which shade their top and left edges); without it each has its own brass edge.</summary>
    private void PaintCards(Canvas canvas, bool mounted)
    {
        var t = Theme;
        foreach (var (rect, title, lamp) in _plates)
        {
            RectF face;
            if (mounted)
            {
                face = rect.Inflate(Px(2f));
                canvas.FillRoundRect(face, Px(1.5f), Brush.Linear(new Vector2(0, face.Y), new Vector2(0, face.Bottom), (0f, t.Paper), (1f, t.PaperShade)));
                // the bezel stands proud of the card, so it throws its shadow across the card's top and left edges
                canvas.PushClip(face.Outer());
                canvas.FillRect(new RectF(face.X, face.Y, face.Width, Px(9f)), Brush.Linear(new Vector2(0, face.Y), new Vector2(0, face.Y + Px(9f)), (0f, Rgba.Black.WithAlpha(0.42f)), (1f, Rgba.Black.WithAlpha(0f))));
                canvas.FillRect(new RectF(face.X, face.Y, Px(7f), face.Height), Brush.Linear(new Vector2(face.X, 0), new Vector2(face.X + Px(7f), 0), (0f, Rgba.Black.WithAlpha(0.30f)), (1f, Rgba.Black.WithAlpha(0f))));
                canvas.PopClip();
            }
            else
            {
                canvas.DropShadow(rect, Px(4f), 0f, Px(2f), Px(6f), Rgba.Black.WithAlpha(0.6f));
                canvas.FillRoundRect(rect, Px(4f), Ui.Brush(t.Brass));
                face = Lay.Inset(rect, Px(3f));
                canvas.FillRoundRect(face, Px(2.5f), Brush.Linear(new Vector2(0, face.Y), new Vector2(0, face.Bottom), (0f, t.Paper), (1f, t.PaperShade)));
            }
            Ui.DrawText(canvas, title, t.SansBold, 11f, new RectF(face.X + Px(8f), face.Y + Px(4f), face.Width - Px(36f), Px(16f)), t.InkSoft, TextAlign.Left, VAlign.Middle, ellipsis: false);
            if (lamp is { } c) canvas.FillCircle(face.Right - Px(14f), face.Y + Px(12f), Px(5f), Brush.Radial(new Vector2(face.Right - Px(15f), face.Y + Px(10f)), Px(8f), (0f, Rgba.Lerp(c, Rgba.White, 0.6f)), (1f, c.Scaled(0.7f))));
        }
    }

    /// <summary>The glass of the round screen: a soft gleam across it, drawn after the trace so it lies over it.</summary>
    protected override void PaintOverlay(Canvas canvas)
    {
        if (!_scope.Mounted) return;
        var disc = _scope.Disc(Ui);
        var r = disc.Width / 2f * 0.96f;
        var cx = disc.X + disc.Width / 2f;
        var cy = disc.Y + disc.Height / 2f;
        canvas.FillCircle(cx, cy, r, Brush.Radial(new Vector2(cx - r * 0.38f, cy - r * 0.5f), r * 1.25f, (0f, Rgba.White.WithAlpha(0.20f)), (0.45f, Rgba.White.WithAlpha(0.05f)), (1f, Rgba.White.WithAlpha(0f))));
    }
}

/// <summary>A round volume knob: a brass ring with numbers from 0 to 10, a dark cap and a pale pointer. Turn it by dragging round it, with the wheel, or with the arrow keys.</summary>
internal sealed class Dial : Widget
{
    private const double SweepDegrees = 270.0;
    private bool _dragging;
    private double _value;

    public double Value => _value;

    /// <summary>True while the console's 3D picture shows the brass plate and the knob under this: only the printed numbers and the pointer are then drawn here.</summary>
    public bool Mounted { get; set; }

    /// <summary>The square the round dial is in (the plate's size on the picture).</summary>
    public RectF Disc(UiContext ui)
    {
        var r = Math.Min(Bounds.Width, Bounds.Height) / 2f - ui.Px(3f);
        var cx = Bounds.X + Bounds.Width / 2f;
        var cy = Bounds.Y + Bounds.Height / 2f;
        return new RectF(cx - r, cy - r, r * 2f, r * 2f);
    }

    public Func<double, string>? Format { get; set; }
    public event Action<double>? Changed;
    public event Action<double>? Committed;

    public override string Role => "slider";
    public override string ValueText => Format?.Invoke(_value) ?? $"{Math.Round(_value * 100)} percent";
    public override bool Focusable => true;
    protected override bool Hittable => true;
    public override CursorKind Cursor => _dragging ? CursorKind.Grabbing : CursorKind.Grab;

    /// <summary>Moves the pointer without telling anyone (Windows changed the volume, not the person).</summary>
    public void SetSilently(double value)
    {
        var v = Math.Clamp(Math.Round(value * 100.0) / 100.0, 0.0, 1.0);
        if (_dragging || v == _value) return;
        _value = v;
        Invalidate();
    }

    private void Set(double value, bool commit)
    {
        var v = Math.Clamp(Math.Round(value * 100.0) / 100.0, 0.0, 1.0);
        var changed = v != _value;
        _value = v;
        if (changed) { Invalidate(); Changed?.Invoke(v); }
        if (commit) Committed?.Invoke(_value);
    }

    private double FromPoint(float x, float y)
    {
        var cx = Bounds.X + Bounds.Width / 2f;
        var cy = Bounds.Y + Bounds.Height / 2f;
        var degrees = Math.Atan2(x - cx, -(y - cy)) * 180.0 / Math.PI;       // 0 is straight up, turning clockwise
        if (degrees < -SweepDegrees / 2 || degrees > SweepDegrees / 2) return _value < 0.5 ? 0.0 : 1.0;   // the gap at the bottom: stay at the nearer end
        return (degrees + SweepDegrees / 2) / SweepDegrees;
    }

    public override bool OnPointer(PointerEvent e, UiContext ui)
    {
        switch (e.Kind)
        {
            case PointerKind.Down when e.Button == PointerButton.Left:
            case PointerKind.DoubleClick when e.Button == PointerButton.Left:
                _dragging = true;
                Set(FromPoint(e.X, e.Y), commit: false);
                return true;
            case PointerKind.Move when _dragging:
                Set(FromPoint(e.X, e.Y), commit: false);
                return true;
            case PointerKind.Up when _dragging:
                _dragging = false;
                Committed?.Invoke(_value);
                Invalidate();
                return true;
            case PointerKind.Wheel:
                Set(_value + Math.Sign(e.WheelDelta) * 0.05, commit: true);
                return true;
        }
        return false;
    }

    public override bool OnKey(KeyEvent e, UiContext ui)
    {
        if (!e.Down) return false;
        switch (e.VirtualKey)
        {
            case Keys.Left or Keys.Down: Set(_value - 0.02, commit: true); return true;
            case Keys.Right or Keys.Up: Set(_value + 0.02, commit: true); return true;
            case Keys.PageDown: Set(_value - 0.10, commit: true); return true;
            case Keys.PageUp: Set(_value + 0.10, commit: true); return true;
            case Keys.Home: Set(0.0, commit: true); return true;
            case Keys.End: Set(1.0, commit: true); return true;
        }
        return false;
    }

    protected override void PaintSelf(Canvas canvas, UiContext ui)
    {
        var t = ui.Theme;
        var cx = Bounds.X + Bounds.Width / 2f;
        var cy = Bounds.Y + Bounds.Height / 2f;
        var r = Math.Min(Bounds.Width, Bounds.Height) / 2f - ui.Px(3f);
        if (r < 8f) return;
        var op = Opacity;
        Vector2 At(double fraction, float radius)
        {
            var a = (-SweepDegrees / 2 + fraction * SweepDegrees) * Math.PI / 180.0;
            return new Vector2(cx + (float)Math.Sin(a) * radius, cy - (float)Math.Cos(a) * radius);
        }

        if (t.HighContrast)
        {
            canvas.FillCircle(cx, cy, r, ui.Brush(t.Paper), op);
            canvas.StrokeCircle(cx, cy, r, Math.Max(2f, ui.Px(2f)), ui.Brush(t.Ink), op);
            canvas.StrokeCircle(cx, cy, r * 0.62f, Math.Max(2f, ui.Px(2f)), ui.Brush(t.Ink), op);
        }
        else if (!Mounted)
        {
            canvas.DropShadow(new RectF(cx - r, cy - r, r * 2f, r * 2f), r, 0f, ui.Px(4f), ui.Px(10f), Rgba.Black.WithAlpha(0.65f));
            canvas.FillCircle(cx, cy, r, Brush.Linear(new Vector2(cx - r, cy - r), new Vector2(cx + r, cy + r), (0f, Rgba.Lerp(t.Brass, Rgba.White, 0.5f)), (0.45f, t.Brass), (1f, t.Brass.Scaled(0.5f))), op);
            canvas.FillCircle(cx, cy, r * 0.67f, Brush.Radial(new Vector2(cx - r * 0.2f, cy - r * 0.25f), r * 0.95f, (0f, Rgba.FromHex(0x5A554E)), (1f, Rgba.FromHex(0x15130F))), op);
            canvas.StrokeCircle(cx, cy, r * 0.67f, Math.Max(1f, ui.Px(1.2f)), ui.Brush(Rgba.White), 0.2f * op);
        }
        var ink = t.HighContrast ? t.Ink : Rgba.FromHex(0x2E2210);
        for (var i = 0; i <= 10; i++)
        {
            var f = i / 10.0;
            if (i % 2 == 0)
            {
                var size = Math.Max(8f, r / ui.Scale * 0.17f);
                var p = At(f, r * 0.835f);
                TextRenderer.DrawCentered(canvas, i.ToString(), t.SansBold, size * ui.Scale, new RectF(p.X - r * 0.12f, p.Y - r * 0.1f, r * 0.24f, r * 0.2f), ui.Brush(ink), op);
            }
            else
            {
                var a = At(f, r * 0.78f);
                var b = At(f, r * 0.9f);
                canvas.Line(a.X, a.Y, b.X, b.Y, Math.Max(1f, ui.Px(1.5f)), ui.Brush(ink), LineCap.Round, op);
            }
        }
        var tip = At(_value, r * (Mounted ? 0.5f : 0.6f));
        var root = At(_value, r * 0.14f);
        canvas.Line(root.X, root.Y, tip.X, tip.Y, Math.Max(2f, ui.Px(4f)), ui.Brush(t.HighContrast ? t.Ink : Rgba.FromHex(0xF2E8CF)), LineCap.Round, op);
        var mark = At(_value, r * 0.745f);
        canvas.FillCircle(mark.X, mark.Y, Math.Max(2f, r * 0.045f), ui.Brush(t.HighContrast ? t.Ink : Rgba.FromHex(0xD3361F)), op);
        PaintFocusCircle(canvas, ui, cx, cy, r);
    }
}

/// <summary>A big round key with a printed label: Lock, Shut down, Restart, Sign out. It does nothing by itself: the panel asks first.</summary>
internal sealed class PowerKey : Widget
{
    public PowerKey(PowerAction action, string label, Glyph glyph, Rgba colour)
    {
        Action = action;
        Label = label;
        Glyph = glyph;
        Colour = colour;
    }

    public PowerAction Action { get; }
    public string Label { get; }
    public Glyph Glyph { get; }
    public Rgba Colour { get; }
    public event Action? Activated;

    /// <summary>True while the console's 3D picture shows the brass ring and the domed cap under this: only the symbol, a glow or a shading, and the label are drawn here.</summary>
    public bool Mounted { get; set; }

    /// <summary>The square the round key is in (the ring's size on the picture).</summary>
    public RectF Disc(UiContext ui)
    {
        var labelH = Math.Max(ui.Px(20f), ui.LineHeight(ui.Theme.SansBold, 12f));
        var d = Math.Max(1f, Math.Min(Math.Min(Bounds.Width, Bounds.Height - labelH - ui.Px(4f)), ui.Px(120f)));
        return new RectF(Bounds.X + Bounds.Width / 2f - d / 2f, Bounds.Y, d, d);
    }

    public override string Role => "button";
    protected override string DefaultName => Label;
    public override bool Focusable => true;
    protected override bool Hittable => true;
    public override CursorKind Cursor => CursorKind.Hand;

    public override bool OnPointer(PointerEvent e, UiContext ui)
    {
        if (e.Button != PointerButton.Left) return false;
        if (e.Kind == PointerKind.Up && Bounds.Contains(e.X, e.Y)) { Activated?.Invoke(); return true; }
        return e.Kind is PointerKind.Down or PointerKind.Up or PointerKind.DoubleClick;
    }

    public override bool OnKey(KeyEvent e, UiContext ui)
    {
        if (e.VirtualKey is not (Keys.Enter or Keys.Space)) return false;
        if (e.Down && !e.Repeat) Activated?.Invoke();
        return true;
    }

    protected override void PaintSelf(Canvas canvas, UiContext ui)
    {
        var t = ui.Theme;
        var labelH = Math.Max(ui.Px(20f), ui.LineHeight(t.SansBold, 12f));
        var d = Math.Min(Math.Min(Bounds.Width, Bounds.Height - labelH - ui.Px(4f)), ui.Px(120f));
        if (d < 8f) return;
        var cx = Bounds.X + Bounds.Width / 2f;
        var cy = Bounds.Y + d / 2f + (Pressed && !Mounted ? ui.Px(1.5f) : 0f);
        var r = d / 2f;
        var op = Opacity;
        var icon = new RectF(cx - r * 0.42f, cy - r * 0.42f, r * 0.84f, r * 0.84f);
        if (t.HighContrast)
        {
            canvas.FillCircle(cx, cy, r, ui.Brush(Hovered || Pressed ? t.Ink : t.Paper), op);
            canvas.StrokeCircle(cx, cy, r, Math.Max(2f, ui.Px(2f)), ui.Brush(t.Ink), op);
            Glyphs.Draw(canvas, Glyph, icon, Hovered || Pressed ? t.Paper : t.Ink, Math.Max(2f, ui.Px(2.5f)));
        }
        else if (Mounted)
        {
            // the cap is solid in the picture: a pointer over it makes it glow, and a press shades it (as it sinks)
            var capR = r * 0.74f;
            if (Pressed) canvas.FillCircle(cx, cy, capR, ui.Brush(Rgba.Black), 0.30f * op);
            else if (Hovered || Focused) canvas.FillCircle(cx, cy, capR, Brush.Radial(new Vector2(cx - capR * 0.25f, cy - capR * 0.35f), capR * 1.3f, (0f, Rgba.White.WithAlpha(0.34f)), (1f, Rgba.White.WithAlpha(0.04f))), op);
            Glyphs.Draw(canvas, Glyph, icon.Offset(0f, ui.Px(1f)), Rgba.Black.WithAlpha(0.35f), Math.Max(2f, ui.Px(2.6f)));
            Glyphs.Draw(canvas, Glyph, icon, Rgba.FromHex(0xFFF6E4), Math.Max(2f, ui.Px(2.6f)));
        }
        else
        {
            canvas.DropShadow(new RectF(cx - r, cy - r, d, d), r, 0f, ui.Px(Pressed ? 1f : 3f), ui.Px(7f), Rgba.Black.WithAlpha(0.65f));
            canvas.FillCircle(cx, cy, r, Brush.Linear(new Vector2(cx - r, cy - r), new Vector2(cx + r, cy + r), (0f, Rgba.Lerp(t.Brass, Rgba.White, 0.5f)), (0.5f, t.Brass), (1f, t.Brass.Scaled(0.5f))), op);
            var cap = Hovered || Pressed ? Rgba.Lerp(Colour, Rgba.White, Pressed ? 0.05f : 0.18f) : Colour;
            canvas.FillCircle(cx, cy, r * 0.76f, Brush.Radial(new Vector2(cx - r * 0.2f, cy - r * 0.28f), r, (0f, Rgba.Lerp(cap, Rgba.White, 0.35f)), (0.6f, cap), (1f, cap.Scaled(0.55f))), op);
            canvas.StrokeCircle(cx, cy, r * 0.76f, Math.Max(1f, ui.Px(1f)), ui.Brush(Rgba.Black), 0.35f * op);
            Glyphs.Draw(canvas, Glyph, icon.Offset(0f, ui.Px(1f)), Rgba.Black.WithAlpha(0.35f), Math.Max(2f, ui.Px(2.6f)));
            Glyphs.Draw(canvas, Glyph, icon, Rgba.FromHex(0xFFF6E4), Math.Max(2f, ui.Px(2.6f)));
        }
        ui.DrawText(canvas, Label.ToUpperInvariant(), t.SansBold, 12f, new RectF(Bounds.X, Bounds.Bottom - labelH, Bounds.Width, labelH), t.HighContrast ? t.Ink : t.OnDark, TextAlign.Center, VAlign.Middle, true, op);
        PaintFocusCircle(canvas, ui, cx, cy, r);
    }
}

/// <summary>The round screen at the top left of the console: the processor and memory in use now, and a trace of the processor since the panel was opened.</summary>
internal sealed class Scope : Widget
{
    private readonly List<float> _trace = new();

    public float Cpu { get; private set; }
    public float Memory { get; private set; }

    /// <summary>True while the console's 3D picture shows the brass bezel and the recess under this: only the glass, the grid, the trace and the figures are drawn here.</summary>
    public bool Mounted { get; set; }

    /// <summary>The square the round screen is in (the bezel's inner size on the picture).</summary>
    public RectF Disc(UiContext ui)
    {
        var r = Math.Min(Bounds.Width, Bounds.Height) / 2f - ui.Px(2f);
        var cx = Bounds.X + Bounds.Width / 2f;
        var cy = Bounds.Y + Bounds.Height / 2f;
        return new RectF(cx - r, cy - r, r * 2f, r * 2f);
    }

    public override string Role => "text";
    protected override string DefaultName => $"Processor {Math.Round(Cpu)} percent, memory {Math.Round(Memory)} percent";

    public void Reset()
    {
        _trace.Clear();
        Cpu = Memory = 0f;
        Invalidate();
    }

    public void Push(float cpu, float memory)
    {
        Cpu = Math.Clamp(cpu, 0f, 100f);
        Memory = Math.Clamp(memory, 0f, 100f);
        _trace.Add(Cpu);
        if (_trace.Count > 60) _trace.RemoveAt(0);
        Invalidate();
    }

    protected override void PaintSelf(Canvas canvas, UiContext ui)
    {
        var t = ui.Theme;
        var cx = Bounds.X + Bounds.Width / 2f;
        var cy = Bounds.Y + Bounds.Height / 2f;
        var r = Math.Min(Bounds.Width, Bounds.Height) / 2f - ui.Px(2f);
        if (r < 10f) return;
        var green = t.HighContrast ? t.Ink : ControlPanelPanel.ScopeTrace;
        if (t.HighContrast)
        {
            canvas.FillCircle(cx, cy, r, ui.Brush(t.Paper));
            canvas.StrokeCircle(cx, cy, r, Math.Max(2f, ui.Px(2f)), ui.Brush(t.Ink));
        }
        else if (Mounted)
        {
            canvas.FillCircle(cx, cy, r * 0.96f, Brush.Radial(new Vector2(cx, cy), r, (0f, Rgba.FromHex(0x0F3A1E)), (1f, ControlPanelPanel.ScopeGlass)));
        }
        else
        {
            canvas.DropShadow(new RectF(cx - r, cy - r, r * 2f, r * 2f), r, 0f, ui.Px(3f), ui.Px(8f), Rgba.Black.WithAlpha(0.65f));
            canvas.FillCircle(cx, cy, r, Brush.Linear(new Vector2(cx - r, cy - r), new Vector2(cx + r, cy + r), (0f, Rgba.Lerp(t.Brass, Rgba.White, 0.5f)), (0.5f, t.Brass), (1f, t.Brass.Scaled(0.5f))));
            canvas.FillCircle(cx, cy, r * 0.88f, Brush.Radial(new Vector2(cx, cy), r, (0f, Rgba.FromHex(0x0F3A1E)), (1f, ControlPanelPanel.ScopeGlass)));
        }
        var face = r * (Mounted ? 0.9f : 0.88f);
        canvas.PushClip(new RectI((int)(cx - face), (int)(cy - face), (int)(face * 2f), (int)(face * 2f)));
        if (!t.HighContrast)
            for (var i = -3; i <= 3; i++)
            {
                canvas.FillRect(new RectF(cx - face, cy + i * face / 3.2f, face * 2f, 1f), ui.Brush(green), 0.12f);
                canvas.FillRect(new RectF(cx + i * face / 3.2f, cy - face, 1f, face * 2f), ui.Brush(green), 0.12f);
            }
        if (_trace.Count > 1)
        {
            var path = new VectorPath();
            var left = cx - face * 0.78f;
            var width = face * 1.56f;
            var baseline = cy + face * 0.34f;
            var height = face * 0.5f;
            for (var i = 0; i < _trace.Count; i++)
            {
                var x = left + width * i / 59f;
                var y = baseline - height * _trace[i] / 100f;
                if (i == 0) path.MoveTo(x, y); else path.LineTo(x, y);
            }
            canvas.Stroke(path, Math.Max(1.5f, ui.Px(1.5f)), ui.Brush(green));
        }
        canvas.PopClip();
        var size = Math.Max(10f, r / ui.Scale * 0.2f);
        TextRenderer.DrawCentered(canvas, $"CPU {Math.Round(Cpu)}%", t.Mono, size * ui.Scale, new RectF(cx - face, cy - face * 0.66f, face * 2f, face * 0.36f), ui.Brush(green));
        TextRenderer.DrawCentered(canvas, $"MEM {Math.Round(Memory)}%", t.Mono, size * ui.Scale, new RectF(cx - face, cy + face * 0.42f, face * 2f, face * 0.36f), ui.Brush(green));
    }
}
