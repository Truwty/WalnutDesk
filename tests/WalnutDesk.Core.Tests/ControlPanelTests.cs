using WalnutDesk.Components.Panels;
using WalnutDesk.Components.Ui;
using WalnutDesk.Core.Geometry;
using WalnutDesk.Core.Imaging;
using WalnutDesk.Core.Windows;
using WalnutDesk.Settings;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Core.Tests;

public class ControlPanelTests
{
    private static (PanelHarness H, ControlPanelPanel P) Start(Action<PanelHarness>? arrange = null, int width = 900, int height = 700, float scale = 1f, bool open = true)
    {
        var h = new PanelHarness();
        arrange?.Invoke(h);
        var p = new ControlPanelPanel(h.Services);
        if (open) h.Open(p, width, height, scale);
        return (h, p);
    }

    private static readonly (string Key, PowerAction Action, string Title, string Confirm, string Done)[] PowerKeys =
    {
        ("Lock", PowerAction.Lock, "Lock the computer?", "Lock", "Locking the computer."),
        ("Sign out", PowerAction.SignOut, "Sign out?", "Sign out", "Signing out."),
        ("Restart", PowerAction.Restart, "Restart the computer?", "Restart", "Restarting."),
        ("Shut down", PowerAction.ShutDown, "Shut down the computer?", "Shut down", "Shutting down."),
    };

    private static (float X, float Y, float R) DialGeometry(PanelHarness h)
    {
        var b = h.Need("Volume", "slider").Bounds;
        return (b.X + b.Width / 2f, b.Y + b.Height / 2f, Math.Min(b.Width, b.Height) / 2f);
    }

    /// <summary>A point on the dial's face where the pointer would be for this fraction of a full turn (0 is the lowest setting, 1 the highest).</summary>
    private static (float X, float Y) OnDial(PanelHarness h, double fraction)
    {
        var (cx, cy, r) = DialGeometry(h);
        var angle = (-135.0 + fraction * 270.0) * Math.PI / 180.0;
        return ((float)(cx + Math.Sin(angle) * r * 0.6), (float)(cy - Math.Cos(angle) * r * 0.6));
    }

    private static bool Overlap(RectF a, RectF b) => a.X < b.Right - 0.5f && b.X < a.Right - 0.5f && a.Y < b.Bottom - 0.5f && b.Y < a.Bottom - 0.5f;

    private static int Differing(PixelBuffer a, PixelBuffer b, RectF area)
    {
        var count = 0;
        for (var y = Math.Max(0, (int)area.Y); y < Math.Min(a.Height, (int)Math.Ceiling(area.Bottom)); y++)
            for (var x = Math.Max(0, (int)area.X); x < Math.Min(a.Width, (int)Math.Ceiling(area.Right)); x++)
                if (a[x, y] != b[x, y]) count++;
        return count;
    }

    // ------------------------------------------------------------------------------------------------------------------------------- reading the computer

    [Fact]
    public void The_dial_shows_the_real_volume_and_has_the_keyboard_first()
    {
        var (h, _) = Start(x => x.System.Volume = new VolumeState(true, 0.4f, false));
        using (h)
        {
            var dial = h.Need("Volume", "slider");
            Assert.Equal("40 percent", dial.Value);
            Assert.True(dial.Enabled);
            Assert.True(dial.Focused);
            Assert.True(h.Texts.Contains("40%"));
            Assert.Equal(0, h.System.VolumeWrites);
        }
    }

    [Fact]
    public void Looking_changes_nothing_opening_and_refreshing_write_no_volume_open_no_page_run_no_power_action_and_leave_the_settings_alone()
    {
        var (h, _) = Start();
        using (h)
        {
            for (var i = 0; i < 3; i++) h.System.RaiseChanged();
            h.Wait(12);
            Assert.Equal(0, h.System.VolumeWrites);
            Assert.Empty(h.System.Executed);
            Assert.Empty(h.System.Opened);
            Assert.Empty(h.Source.Launched);
            Assert.Same(DeskSettings.Defaults, h.Settings.Current);
        }
    }

    [Fact]
    public void The_dial_follows_the_volume_when_something_else_changes_it_without_writing_it_back()
    {
        var (h, _) = Start();
        using (h)
        {
            var before = h.Invalidations;
            h.System.Volume = new VolumeState(true, 0.75f, false);
            h.System.RaiseChanged();
            Assert.Equal("75 percent", h.Need("Volume", "slider").Value);
            Assert.True(h.Texts.Contains("75%"));
            Assert.True(h.Invalidations > before);
            Assert.Equal(0, h.System.VolumeWrites);
        }
    }

    [Fact]
    public void A_mute_done_elsewhere_shows_as_muted()
    {
        var (h, _) = Start();
        using (h)
        {
            Assert.Equal("off", h.Need("Mute", "switch").Value);
            h.System.Volume = new VolumeState(true, 0.4f, true);
            h.System.RaiseChanged();
            Assert.Equal("on", h.Need("Mute", "switch").Value);
            Assert.True(h.Texts.Contains("Muted"));
            Assert.Equal(0, h.System.VolumeWrites);
            h.System.Volume = new VolumeState(true, 0.4f, false);
            h.System.RaiseChanged();
            Assert.Equal("off", h.Need("Mute", "switch").Value);
        }
    }

    [Fact]
    public void With_no_sound_device_the_dial_and_Mute_are_unavailable_and_the_panel_says_so()
    {
        var (h, _) = Start(x => x.System.Volume = new VolumeState(false, 0f, false));
        using (h)
        {
            Assert.True(h.Texts.Contains("No sound device"));
            Assert.False(h.Need("Volume", "slider").Enabled);
            Assert.False(h.Need("Mute", "switch").Enabled);
            Assert.True(h.Focused is null || h.Focused.Name != "Volume");
            h.Key(Keys.Up);
            h.Click("Mute", "switch");
            Assert.Equal(0, h.System.VolumeWrites);
        }
    }

    [Fact]
    public void The_network_is_worded_plainly_for_every_answer_Windows_can_give()
    {
        var cases = new (NetworkState State, string Big, string Small)[]
        {
            (new NetworkState(true, true, LinkKind.WiFi, "Home"), "Wi-Fi", "Home"),
            (new NetworkState(true, true, LinkKind.WiFi, string.Empty), "Wi-Fi", "Connected"),
            (new NetworkState(true, true, LinkKind.Ethernet, string.Empty), "Ethernet", "Connected"),
            (new NetworkState(true, true, LinkKind.Mobile, "Roaming"), "Mobile", "Roaming"),
            (new NetworkState(true, true, LinkKind.Other, string.Empty), "Online", "Connected"),
            (new NetworkState(true, false, LinkKind.None, string.Empty), "Offline", "Not connected to a network."),
            (new NetworkState(false, false, LinkKind.None, string.Empty), "Unknown", "Windows did not say whether this computer is online."),
        };
        foreach (var (state, big, small) in cases)
        {
            var (h, _) = Start(x => x.System.Network = state);
            using (h)
            {
                Assert.True(h.Texts.Contains("Network: " + big), "Network: " + big);
                Assert.True(h.Texts.Contains(small), small);
                Assert.True(h.Has("Network settings", "button"));
            }
        }
    }

    [Fact]
    public void Bluetooth_never_claims_more_than_Windows_said()
    {
        var cases = new (BluetoothState State, string Big, string Small)[]
        {
            (new BluetoothState(RadioPresence.Absent, null), "None", "No Bluetooth adapter was found."),
            (new BluetoothState(RadioPresence.Present, true), "On", "The Bluetooth radio is on."),
            (new BluetoothState(RadioPresence.Present, false), "Off", "The Bluetooth radio is off."),
            (new BluetoothState(RadioPresence.Present, null), "Present", "Adapter found; on or off can't be read here."),
            (new BluetoothState(RadioPresence.Unknown, null), "Unknown", "Windows did not say whether there is a Bluetooth adapter."),
        };
        foreach (var (state, big, small) in cases)
        {
            var (h, _) = Start(x => x.System.Bluetooth = state);
            using (h)
            {
                Assert.True(h.Texts.Contains("Bluetooth: " + big), "Bluetooth: " + big);
                Assert.True(h.Texts.Contains(small), small);
                Assert.True(h.Has("Bluetooth settings", "button"));
            }
        }
    }

    [Fact]
    public void The_battery_shows_the_percentage_and_where_the_power_comes_from_or_says_mains()
    {
        var cases = new (BatteryState State, string Big, string Small)[]
        {
            (new BatteryState(false, true, 1f), "LINE", "Mains power, no battery."),
            (new BatteryState(true, false, 0.63f), "63%", "On battery"),
            (new BatteryState(true, true, 0.5f), "50%", "Plugged in"),
            (new BatteryState(true, true, 1.4f), "100%", "Plugged in"),
        };
        foreach (var (state, big, small) in cases)
        {
            var (h, _) = Start(x => x.System.Battery = state);
            using (h)
            {
                Assert.True(h.Texts.Contains("Battery: " + big), "Battery: " + big);
                Assert.True(h.Texts.Contains(small), small);
            }
        }
    }

    [Fact]
    public void Screen_brightness_is_a_slider_when_Windows_allows_it()
    {
        var (h, _) = Start(x => x.System.Brightness = new BrightnessState(true, 0.7f, string.Empty));
        using (h)
        {
            var slider = h.Need("Screen brightness", "slider");
            Assert.Equal("70 percent", slider.Value);
            Assert.True(slider.Enabled);
            Assert.True(h.Texts.Contains("Screen: 70%"));
            Assert.False(h.ShowsText("NO BACKLIGHT"));
            Assert.True(h.Has("Display settings", "button"));
        }
    }

    [Fact]
    public void When_the_screen_cannot_be_dimmed_the_panel_says_so_and_offers_Display_settings_instead_of_a_dead_slider()
    {
        var (h, _) = Start(x => x.System.Brightness = new BrightnessState(false, 0f, "This monitor has no brightness control Windows can reach."));
        using (h)
        {
            Assert.False(h.Has("Screen brightness"));
            Assert.True(h.Texts.Contains("Screen: NO BACKLIGHT"));
            Assert.True(h.Texts.Contains("This monitor has no brightness control Windows can reach."));
            Assert.True(h.Need("Display settings", "button").Enabled);
            h.Click("Display settings", "button");
            Assert.Equal(new[] { SettingsPage.Display }, h.System.Opened);
        }

        var (h2, _) = Start(x => x.System.Brightness = new BrightnessState(false, 0f, string.Empty));
        using (h2) Assert.True(h2.ShowsText("does not let programs change"));
    }

    [Fact]
    public void Processor_and_memory_are_read_every_two_seconds_while_open_and_never_after_closing()
    {
        var (h, p) = Start(x => x.System.Load = (12f, 48f));
        using (h)
        {
            Assert.Equal(1, h.System.LoadReads);
            Assert.True(h.Has("Processor 12 percent, memory 48 percent"));
            h.System.Load = (80f, 60f);
            h.Wait(1.9);
            Assert.Equal(1, h.System.LoadReads);
            h.Wait(0.2);
            Assert.Equal(2, h.System.LoadReads);
            Assert.True(h.Has("Processor 80 percent, memory 60 percent"));

            p.Closed();
            h.Wait(60);
            Assert.Equal(2, h.System.LoadReads);
        }
    }

    [Fact]
    public void How_often_the_load_is_read_follows_the_setting()
    {
        var (fast, _) = Start(x => x.Settings.Update(s => s with { Panel = s.Panel with { Polling = PanelPolling.Fast } }));
        using (fast)
        {
            var start = fast.System.LoadReads;
            fast.Wait(3.05);
            Assert.Equal(start + 3, fast.System.LoadReads);
        }

        var (slow, _) = Start(x => x.Settings.Update(s => s with { Panel = s.Panel with { Polling = PanelPolling.Slow } }));
        using (slow)
        {
            var start = slow.System.LoadReads;
            slow.Wait(4.9);
            Assert.Equal(start, slow.System.LoadReads);
            slow.Wait(0.2);
            Assert.Equal(start + 1, slow.System.LoadReads);
        }
    }

    [Fact]
    public void The_load_can_be_hidden_and_shown_again_and_while_hidden_it_is_not_read_at_all()
    {
        var (h, _) = Start(x => x.Settings.Update(s => s with { Panel = s.Panel with { ShowLoad = false } }));
        using (h)
        {
            Assert.Equal(0, h.System.LoadReads);
            h.Wait(30);
            Assert.Equal(0, h.System.LoadReads);
            Assert.False(h.Nodes.Any(n => n.Name.StartsWith("Processor", StringComparison.Ordinal)));

            h.Settings.Update(s => s with { Panel = s.Panel with { ShowLoad = true } });
            Assert.True(h.Nodes.Any(n => n.Name.StartsWith("Processor", StringComparison.Ordinal)));
            Assert.Equal(1, h.System.LoadReads);
            h.Wait(2.1);
            Assert.Equal(2, h.System.LoadReads);

            h.Settings.Update(s => s with { Panel = s.Panel with { ShowLoad = false } });
            var reads = h.System.LoadReads;
            h.Wait(30);
            Assert.Equal(reads, h.System.LoadReads);
            Assert.False(h.Nodes.Any(n => n.Name.StartsWith("Processor", StringComparison.Ordinal)));
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- changing things

    [Fact]
    public void The_arrow_keys_turn_the_dial_and_set_the_real_volume_and_it_stops_at_both_ends()
    {
        var (h, _) = Start(x => x.System.Volume = new VolumeState(true, 0.4f, false));
        using (h)
        {
            h.Key(Keys.Up);
            Assert.Equal(0.42f, h.System.Volume.Level, 0.001f);
            Assert.Equal("42 percent", h.Need("Volume", "slider").Value);
            h.Key(Keys.Left);
            h.Key(Keys.Left);
            Assert.Equal(0.38f, h.System.Volume.Level, 0.001f);
            h.Key(Keys.PageUp);
            Assert.Equal(0.48f, h.System.Volume.Level, 0.001f);
            h.Key(Keys.End);
            Assert.Equal(1f, h.System.Volume.Level, 0.001f);
            var writes = h.System.VolumeWrites;
            h.Key(Keys.Up);
            Assert.Equal(1f, h.System.Volume.Level, 0.001f);
            Assert.Equal(writes, h.System.VolumeWrites);
            h.Key(Keys.Home);
            Assert.Equal(0f, h.System.Volume.Level, 0.001f);
            h.Key(Keys.Down);
            Assert.Equal(0f, h.System.Volume.Level, 0.001f);
        }
    }

    [Fact]
    public void Dragging_round_the_dial_turns_it_and_the_volume_follows_the_pointer()
    {
        var (h, _) = Start();
        using (h)
        {
            var (x0, y0) = OnDial(h, 0.25);
            h.Pointer(PointerKind.Move, x0, y0, PointerButton.None);
            h.Pointer(PointerKind.Down, x0, y0);
            Assert.Equal(0.25f, h.System.Volume.Level, 0.02f);
            var (x1, y1) = OnDial(h, 0.8);
            h.Pointer(PointerKind.Move, x1, y1);
            Assert.Equal(0.8f, h.System.Volume.Level, 0.02f);

            // Windows reporting the volume while the hand is still on the knob does not pull the knob away
            h.System.RaiseChanged();
            Assert.Equal(0.8f, h.System.Volume.Level, 0.02f);
            h.Pointer(PointerKind.Up, x1, y1);
            Assert.Equal(0.8, double.Parse(h.Need("Volume", "slider").Value.Split(' ')[0]) / 100.0, 0.02);
        }
    }

    [Fact]
    public void Pointing_into_the_gap_at_the_bottom_of_the_dial_goes_to_the_nearer_end()
    {
        var (low, _) = Start(x => x.System.Volume = new VolumeState(true, 0.3f, false));
        using (low)
        {
            var (cx, cy, r) = DialGeometry(low);
            low.Pointer(PointerKind.Down, cx, cy + r * 0.6f);
            low.Pointer(PointerKind.Up, cx, cy + r * 0.6f);
            Assert.Equal(0f, low.System.Volume.Level, 0.001f);
        }

        var (high, _) = Start(x => x.System.Volume = new VolumeState(true, 0.8f, false));
        using (high)
        {
            var (cx, cy, r) = DialGeometry(high);
            high.Pointer(PointerKind.Down, cx, cy + r * 0.6f);
            high.Pointer(PointerKind.Up, cx, cy + r * 0.6f);
            Assert.Equal(1f, high.System.Volume.Level, 0.001f);
        }
    }

    [Fact]
    public void The_wheel_turns_the_dial_in_small_steps()
    {
        var (h, _) = Start(x => x.System.Volume = new VolumeState(true, 0.4f, false));
        using (h)
        {
            var (cx, cy, _) = DialGeometry(h);
            h.Wheel(cx, cy, 120);
            Assert.Equal(0.45f, h.System.Volume.Level, 0.001f);
            h.Wheel(cx, cy, -120);
            h.Wheel(cx, cy, -120);
            Assert.Equal(0.35f, h.System.Volume.Level, 0.001f);
        }
    }

    [Fact]
    public void Muting_and_unmuting_change_the_real_sound_and_are_announced()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Click("Mute", "switch");
            Assert.True(h.System.Volume.Muted);
            Assert.Equal("on", h.Need("Mute", "switch").Value);
            Assert.True(h.Texts.Contains("Muted"));
            Assert.Equal("Sound muted.", h.Announcements.Last());

            h.Click("Mute", "switch");
            Assert.False(h.System.Volume.Muted);
            Assert.Equal("off", h.Need("Mute", "switch").Value);
            Assert.Equal("Sound on.", h.Announcements.Last());
            Assert.Equal(0.4f, h.System.Volume.Level, 0.001f);
        }
    }

    [Fact]
    public void A_refused_volume_change_is_said_and_the_dial_goes_back_to_what_Windows_really_has()
    {
        var (h, p) = Start(x => x.System.Volume = new VolumeState(true, 0.4f, false));
        using (h)
        {
            h.System.RefuseVolume = true;
            h.Key(Keys.Up);
            Assert.Equal("Windows would not change the volume.", h.Announcements.Last());
            Assert.Equal("40 percent", h.Need("Volume", "slider").Value);
            Assert.True(h.Texts.Contains("40%"));
            Assert.Equal(Tone.DangerOnDark, p.StatusTone);
        }
    }

    [Fact]
    public void A_refused_mute_goes_back_too()
    {
        var (h, _) = Start();
        using (h)
        {
            h.System.RefuseVolume = true;
            h.Click("Mute", "switch");
            Assert.Equal("Windows would not change the sound.", h.Announcements.Last());
            Assert.Equal("off", h.Need("Mute", "switch").Value);
            Assert.False(h.Texts.Contains("Muted"));
        }
    }

    [Fact]
    public void Screen_brightness_is_set_when_the_slider_is_let_go_and_not_while_it_is_dragged()
    {
        var (h, _) = Start(x => x.System.Brightness = new BrightnessState(true, 0.7f, string.Empty));
        using (h)
        {
            var slider = h.Need("Screen brightness", "slider");
            var y = slider.Bounds.Y + slider.Bounds.Height / 2f;
            float X(double fraction) => (float)(slider.Bounds.X + 11 + fraction * (slider.Bounds.Width - 22));
            h.Pointer(PointerKind.Move, X(0.7), y, PointerButton.None);
            h.Pointer(PointerKind.Down, X(0.7), y);
            h.Pointer(PointerKind.Move, X(0.3), y);
            Assert.Equal(0.7f, h.System.Brightness.Level, 0.001f);
            Assert.True(h.Texts.Contains("Screen: 30%") || h.Texts.Contains("30%"));
            h.Pointer(PointerKind.Up, X(0.3), y);
            Assert.Equal(0.3f, h.System.Brightness.Level, 0.02f);
        }

        var (k, _) = Start(x => x.System.Brightness = new BrightnessState(true, 0.7f, string.Empty));
        using (k)
        {
            Assert.True(k.TabTo("Screen brightness", "slider"));
            k.Key(Keys.Right);
            Assert.Equal(0.71f, k.System.Brightness.Level, 0.001f);
            Assert.Equal("71 percent", k.Need("Screen brightness", "slider").Value);
            k.Key(Keys.End);
            Assert.Equal(1f, k.System.Brightness.Level, 0.001f);
        }
    }

    [Fact]
    public void A_refused_brightness_change_says_so_and_the_slider_goes_back()
    {
        var (h, p) = Start(x => x.System.Brightness = new BrightnessState(true, 0.7f, string.Empty));
        using (h)
        {
            h.System.RefuseBrightness = true;
            Assert.True(h.TabTo("Screen brightness", "slider"));
            h.Key(Keys.Right);
            Assert.Equal("Windows would not change the screen's brightness.", h.Announcements.Last());
            Assert.Equal("70 percent", h.Need("Screen brightness", "slider").Value);
            Assert.Equal(Tone.DangerOnDark, p.StatusTone);
        }
    }

    [Fact]
    public void The_lamp_slider_changes_the_room_only_when_it_is_let_go()
    {
        var (h, _) = Start();
        using (h)
        {
            var changes = 0;
            h.Settings.Changed += (_, _) => changes++;
            var slider = h.Need("Lamp brightness", "slider");
            Assert.Equal("100 percent", slider.Value);
            var y = slider.Bounds.Y + slider.Bounds.Height / 2f;
            float X(double fraction) => (float)(slider.Bounds.X + 11 + fraction * (slider.Bounds.Width - 22));
            h.Pointer(PointerKind.Move, X(0.5), y, PointerButton.None);
            h.Pointer(PointerKind.Down, X(0.5), y);
            h.Pointer(PointerKind.Move, X(0.8), y);
            Assert.Equal(1.0, h.Settings.Current.Lighting.LampIntensity, 6);
            Assert.Equal(0, changes);
            Assert.True(h.Texts.Contains("125%"));
            h.Pointer(PointerKind.Up, X(0.8), y);
            Assert.Equal(1.25, h.Settings.Current.Lighting.LampIntensity, 6);
            Assert.Equal(1, changes);
            Assert.Equal("Lamp at 125%.", h.Announcements.Last());
        }

        var (k, _) = Start();
        using (k)
        {
            Assert.True(k.TabTo("Lamp brightness", "slider"));
            k.Key(Keys.Right);
            Assert.Equal(1.05, k.Settings.Current.Lighting.LampIntensity, 6);
            k.Key(Keys.Home);
            Assert.Equal(0.3, k.Settings.Current.Lighting.LampIntensity, 6);
            k.Key(Keys.End);
            Assert.Equal(1.5, k.Settings.Current.Lighting.LampIntensity, 6);
        }
    }

    [Fact]
    public void The_lamp_does_not_touch_the_brightness_of_the_screen()
    {
        var (h, _) = Start(x => x.System.Brightness = new BrightnessState(true, 0.7f, string.Empty));
        using (h)
        {
            Assert.True(h.TabTo("Lamp brightness", "slider"));
            h.Key(Keys.End);
            Assert.Equal(0.7f, h.System.Brightness.Level, 0.001f);
            Assert.Equal(1.5, h.Settings.Current.Lighting.LampIntensity, 6);
        }
    }

    [Fact]
    public void The_lamp_slider_follows_a_change_made_elsewhere()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Settings.Update(s => s with { Lighting = s.Lighting with { LampIntensity = 0.5 } });
            Assert.Equal("50 percent", h.Need("Lamp brightness", "slider").Value);
            Assert.True(h.Texts.Contains("50%"));
        }
    }

    [Fact]
    public void Each_settings_button_opens_its_own_page_of_Windows_Settings_and_nothing_else()
    {
        var (h, _) = Start();
        using (h)
        {
            var pages = new (string Button, SettingsPage Page, string Said)[]
            {
                ("Sound settings", SettingsPage.Sound, "Opened Sound settings in Windows."),
                ("Network settings", SettingsPage.Network, "Opened Network settings in Windows."),
                ("Bluetooth settings", SettingsPage.Bluetooth, "Opened Bluetooth settings in Windows."),
                ("Display settings", SettingsPage.Display, "Opened Display settings in Windows."),
            };
            foreach (var (button, page, said) in pages)
            {
                h.Click(button, "button");
                Assert.Equal(page, h.System.Opened.Last());
                Assert.Equal(said, h.Announcements.Last());
            }
            Assert.Equal(4, h.System.Opened.Count);
            Assert.Empty(h.Source.Launched);
        }
    }

    [Fact]
    public void A_settings_page_that_cannot_be_opened_is_said_plainly()
    {
        var (h, p) = Start();
        using (h)
        {
            h.System.RefuseSettings = true;
            h.Click("Network settings", "button");
            Assert.Equal("Windows Settings could not be opened.", h.Announcements.Last());
            Assert.Equal(Tone.DangerOnDark, p.StatusTone);
            Assert.Empty(h.System.Opened);
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- power

    [Fact]
    public void Each_power_key_asks_first_and_only_the_confirming_button_does_anything()
    {
        foreach (var (key, action, title, confirm, done) in PowerKeys)
        {
            var (h, _) = Start();
            using (h)
            {
                h.Click(key, "button");
                Assert.True(h.Has(title, "dialog"), key);
                Assert.Empty(h.System.Executed);
                Assert.Equal("Cancel", h.Focused?.Name);
                Assert.False(h.Nodes.First(n => n.Name == key && n.Role == "button").Enabled, "the console under the question is out of reach");

                h.ClickNode(h.Nodes.Last(n => n.Name == confirm && n.Role == "button"));
                Assert.Equal(new[] { action }, h.System.Executed);
                Assert.Equal(done, h.Announcements.Last());
                Assert.False(h.Has(title, "dialog"));
            }
        }
    }

    [Fact]
    public void Cancel_Escape_and_Enter_on_Cancel_do_nothing_and_the_keyboard_goes_back_to_the_key()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Click("Restart", "button");
            h.Key(Keys.Escape);
            Assert.False(h.Has("Restart the computer?", "dialog"));
            Assert.Empty(h.System.Executed);
            Assert.Equal(0, h.CloseRequests);
            Assert.Equal("Restart", h.Focused?.Name);

            h.Click("Restart", "button");
            h.Click("Cancel", "button");
            Assert.False(h.Has("Restart the computer?", "dialog"));
            Assert.Empty(h.System.Executed);
            Assert.Equal("Restart", h.Focused?.Name);

            h.Click("Shut down", "button");
            h.Key(Keys.Enter);
            Assert.False(h.Has("Shut down the computer?", "dialog"));
            Assert.Empty(h.System.Executed);

            h.Click("Sign out", "button");
            h.Key(Keys.Space);
            Assert.False(h.Has("Sign out?", "dialog"));
            Assert.Empty(h.System.Executed);

            // with nothing being asked, Escape means what it always does: put the panel away
            h.Key(Keys.Escape);
            Assert.Equal(1, h.CloseRequests);
        }
    }

    [Fact]
    public void The_keyboard_can_ask_and_confirm_without_the_mouse_and_the_key_up_does_not_confirm()
    {
        var (h, _) = Start();
        using (h)
        {
            Assert.True(h.TabTo("Shut down", "button"));
            h.Key(Keys.Space);
            Assert.True(h.Has("Shut down the computer?", "dialog"));
            Assert.Empty(h.System.Executed);

            h.Key(Keys.Tab);
            Assert.Equal("Shut down", h.Focused?.Name);
            Assert.True(h.Focused!.Enabled);
            h.Key(Keys.Enter);
            Assert.Equal(new[] { PowerAction.ShutDown }, h.System.Executed);
        }
    }

    [Fact]
    public void A_refused_power_request_says_nothing_was_changed()
    {
        var (h, p) = Start();
        using (h)
        {
            h.System.RefusePower = true;
            h.Click("Restart", "button");
            h.ClickNode(h.Nodes.Last(n => n.Name == "Restart" && n.Role == "button"));
            Assert.Empty(h.System.Executed);
            Assert.Equal("Windows did not accept that request. Nothing was changed.", h.Announcements.Last());
            Assert.Equal(Tone.DangerOnDark, p.StatusTone);
        }
    }

    [Fact]
    public void The_questions_are_honest_about_what_programs_with_unsaved_work_can_do()
    {
        foreach (var (key, action, title, _, _) in PowerKeys)
        {
            var (h, _) = Start();
            using (h)
            {
                h.Click(key, "button");
                var nodes = h.Nodes.ToList();
                var at = nodes.FindIndex(n => n.Role == "dialog");
                Assert.True(at >= 0);
                var message = nodes[at + 2].Name;
                if (action == PowerAction.Lock)
                {
                    Assert.Contains("Programs keep running", message);
                    Assert.DoesNotContain("unsaved", message);
                }
                else
                {
                    Assert.Contains("unsaved work", message);
                    Assert.Contains("may stop", message);
                }
                Assert.Contains("?", title);
            }
        }
    }

    [Fact]
    public void Clicking_beside_the_question_or_on_the_console_under_it_does_not_answer_it()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Click("Shut down", "button");
            h.ClickAt(8, 8);
            Assert.True(h.Has("Shut down the computer?", "dialog"));

            var lockKey = h.Nodes.First(n => n.Name == "Lock" && n.Role == "button");
            h.ClickNode(lockKey);
            Assert.False(h.Has("Lock the computer?", "dialog"));
            Assert.True(h.Has("Shut down the computer?", "dialog"));
            Assert.Empty(h.System.Executed);
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------- reading and reaching it

    [Fact]
    public void Tab_visits_every_control_in_the_order_the_console_reads()
    {
        var (h, _) = Start();
        using (h)
        {
            var seen = new List<string>();
            for (var i = 0; i < 30; i++)
            {
                var f = h.Focused;
                if (f is null || seen.Contains(f.Name)) break;
                seen.Add(f.Name);
                h.Key(Keys.Tab);
            }
            Assert.Equal(new[]
            {
                "Volume", "Mute", "Sound settings", "Lamp brightness", "Screen brightness", "Display settings", "Lock", "Sign out", "Restart", "Shut down",
                "Close Control Panel", "Network settings", "Bluetooth settings",
            }, seen);

            // the loop ended back on the dial; Shift+Tab goes the other way, to the control before it
            Assert.Equal("Volume", h.Focused?.Name);
            h.Key(Keys.Tab, KeyModifiers.Shift);
            Assert.Equal("Bluetooth settings", h.Focused?.Name);
            h.Key(Keys.Tab);
            h.Key(Keys.Tab);
            Assert.Equal("Mute", h.Focused?.Name);
            h.Key(Keys.Tab, KeyModifiers.Shift);
            Assert.Equal("Volume", h.Focused?.Name);
        }
    }

    [Fact]
    public void Everything_has_a_name_and_a_role_and_the_controls_say_what_they_are()
    {
        var (h, _) = Start();
        using (h)
        {
            Assert.All(h.Nodes, n =>
            {
                Assert.True(n.Name.Length > 0, "a control with no name");
                Assert.True(n.Role.Length > 0, n.Name + " has no role");
            });
            Assert.Equal("slider", h.Need("Volume").Role);
            Assert.Equal("switch", h.Need("Mute").Role);
            Assert.Equal("slider", h.Need("Lamp brightness").Role);
            foreach (var (key, _, _, _, _) in PowerKeys) Assert.Equal("button", h.Need(key).Role);
            Assert.True(h.Has("Control Panel", "text"));
            Assert.True(h.Has("Close Control Panel", "button"));
        }
    }

    [Fact]
    public void Nothing_overlaps_or_leaves_the_panel_at_other_sizes_text_sizes_and_contrast()
    {
        var shapes = new (int W, int H, float Scale, double Text, bool Contrast)[]
        {
            (900, 700, 1f, 1.0, false),
            (900, 700, 1f, 1.6, false),
            (900, 700, 1f, 2.0, true),
            (1100, 820, 1.25f, 1.0, false),
            (1350, 1050, 1.5f, 1.3, true),
            (820, 640, 1f, 1.0, false),
        };
        var states = new Action<PanelHarness>?[]
        {
            null,
            x => x.System.Brightness = new BrightnessState(false, 0f, "Windows does not let programs change the brightness of an external monitor."),
            x => { x.System.Battery = new BatteryState(true, false, 0.63f); x.System.Bluetooth = new BluetoothState(RadioPresence.Present, null); x.System.Network = new NetworkState(true, true, LinkKind.WiFi, "A long network name to test"); },
            x => x.Settings.Update(s => s with { Panel = s.Panel with { ShowLoad = false } }),
        };
        foreach (var (w, hgt, scale, text, contrast) in shapes)
        {
            for (var i = 0; i < states.Length; i++)
            {
                var label = $"{w}x{hgt} at {scale}, text {text}{(contrast ? ", high contrast" : string.Empty)}, state {i}";
                var (h, _) = Start(x => { x.Themes.Update(contrast, text, true); states[i]?.Invoke(x); }, w, hgt, scale);
                using (h)
                {
                    var nodes = h.Nodes.ToList();
                    foreach (var n in nodes)
                        Assert.True(n.Bounds.X >= -0.5f && n.Bounds.Y >= -0.5f && n.Bounds.Right <= w + 0.5f && n.Bounds.Bottom <= hgt + 0.5f, $"{n.Name} leaves the panel at {label}: {n.Bounds}");

                    foreach (var n in nodes.Where(n => n.Role is "button" or "slider" or "switch"))
                        Assert.True(n.Bounds.Width >= 24 * scale - 1 && n.Bounds.Height >= 24 * scale - 1, $"{n.Name} is too small to hit at {label}: {n.Bounds}");

                    for (var a = 0; a < nodes.Count; a++)
                        for (var b = a + 1; b < nodes.Count; b++)
                            Assert.False(Overlap(nodes[a].Bounds, nodes[b].Bounds), $"{nodes[a].Name} and {nodes[b].Name} overlap at {label}: {nodes[a].Bounds} / {nodes[b].Bounds}");
                }
            }
        }
    }

    [Fact]
    public void The_control_that_has_the_keyboard_is_outlined()
    {
        var (h, _) = Start();
        using (h)
        {
            h.Key(Keys.Tab);
            for (var i = 0; i < 13; i++)
            {
                var f = h.Focused;
                Assert.NotNull(f);
                var with = h.Render();
                h.ClickAt(6, 6);                      // a click on bare metal: the keyboard stays where it was but the ring is put away
                var without = h.Render();
                var around = new RectF(f!.Bounds.X - 10, f.Bounds.Y - 10, f.Bounds.Width + 20, f.Bounds.Height + 20);
                Assert.True(Differing(with, without, around) > 20, "no ring round " + f.Name);
                Assert.Equal(f.Name, h.Focused?.Name);
                h.Key(Keys.Tab);
            }
        }
    }

    [Fact]
    public void Writing_on_the_metal_and_on_the_plates_can_be_read_in_both_themes()
    {
        foreach (var contrast in new[] { false, true })
        {
            var t = Theme.Create(TestFonts.Get(), contrast);
            Assert.True(Theme.Contrast(t.Ink, t.Paper) >= 4.5, "ink on paper");
            Assert.True(Theme.Contrast(t.Ink, t.PaperShade) >= 4.5, "ink on shaded paper");
            Assert.True(Theme.Contrast(t.InkSoft, t.Paper) >= 4.5, "soft ink on paper");
            Assert.True(Theme.Contrast(t.InkSoft, t.PaperShade) >= 4.5, "soft ink on shaded paper");
            if (contrast) continue;
            Assert.True(Theme.Contrast(t.OnDark, ControlPanelPanel.MetalTop) >= 4.5, "pale writing on the top of the metal");
            Assert.True(Theme.Contrast(t.OnDark, ControlPanelPanel.MetalBottom) >= 4.5, "pale writing on the bottom of the metal");
            Assert.True(Theme.Contrast(t.DangerOnDark, ControlPanelPanel.MetalTop) >= 4.5, "a warning on the metal");
            Assert.True(Theme.Contrast(ControlPanelPanel.ScopeTrace, ControlPanelPanel.ScopeGlass) >= 4.5, "the scope's numbers");
        }
    }

    [Fact]
    public void A_warning_on_the_metal_is_in_the_light_red_and_an_ordinary_message_in_the_pale_ink()
    {
        var (h, p) = Start();
        using (h)
        {
            h.System.RefuseVolume = true;
            h.Key(Keys.Up);
            Assert.Equal(Tone.DangerOnDark, p.StatusTone);
            h.System.RefuseVolume = false;
            h.Click("Mute", "switch");
            Assert.Equal(Tone.OnDark, p.StatusTone);
        }
    }

    [Fact]
    public void Closing_stops_listening_and_opening_again_reads_everything_afresh()
    {
        var (h, p) = Start();
        using (h)
        {
            var timers = h.Clock.PendingTimers;
            p.Closed();
            Assert.True(h.Clock.PendingTimers < timers, "the blink and load timers are put away");
            var reads = h.System.VolumeReads;
            var invalidated = h.Invalidations;

            h.System.Volume = new VolumeState(true, 0.9f, false);
            h.System.RaiseChanged();
            h.Settings.Update(s => s with { Lighting = s.Lighting with { LampIntensity = 0.5 } });
            h.Wait(30);
            Assert.Equal(reads, h.System.VolumeReads);
            Assert.Equal(invalidated, h.Invalidations);

            p.Opening();
            Assert.Equal("90 percent", h.Need("Volume", "slider").Value);
            Assert.Equal("50 percent", h.Need("Lamp brightness", "slider").Value);
        }
    }

    [Fact]
    public void Closing_with_a_question_open_puts_the_question_away_and_nothing_is_done()
    {
        var (h, p) = Start();
        using (h)
        {
            h.Click("Shut down", "button");
            Assert.True(h.Has("Shut down the computer?", "dialog"));
            p.Closed();
            p.Opening();
            Assert.False(h.Has("Shut down the computer?", "dialog"));
            Assert.Empty(h.System.Executed);
            Assert.True(h.Need("Shut down", "button").Enabled);
        }
    }

    [Fact]
    public void Larger_text_makes_a_larger_console_and_it_still_fits_a_small_screen()
    {
        var (h, p) = Start(open: false);
        using (h)
        {
            var normal = p.PreferredSize(1f, new SizeI(1920, 1080));
            h.Themes.Update(false, 1.6, true);
            var large = p.PreferredSize(1f, new SizeI(1920, 1080));
            Assert.True(large.Width > normal.Width && large.Height > normal.Height);
            Assert.True(large.Width <= 1920 && large.Height <= 1080);

            var small = p.PreferredSize(1f, new SizeI(800, 600));
            Assert.True(small.Width <= 800 && small.Height <= 600);

            h.Themes.Update(false, 1.0, true);
            Assert.Equal(normal.Width * 2, p.PreferredSize(2f, new SizeI(3840, 2160)).Width);
        }
    }

    [Fact]
    public void Painting_works_in_every_state_and_the_two_themes_look_different()
    {
        var (h, _) = Start();
        using (h)
        {
            var normal = h.Render();
            Assert.True(normal.Pixels.Count(p => (p >> 24) != 0) > normal.Pixels.Length * 0.9);

            h.System.Brightness = new BrightnessState(false, 0f, "No backlight.");
            h.System.Volume = new VolumeState(false, 0f, false);
            h.System.Network = new NetworkState(false, false, LinkKind.None, string.Empty);
            h.System.Bluetooth = new BluetoothState(RadioPresence.Absent, null);
            h.System.Battery = new BatteryState(true, false, 0.2f);
            h.System.RaiseChanged();
            var odd = h.Render();
            Assert.True(Differing(normal, odd, new RectF(0, 0, normal.Width, normal.Height)) > 1000);

            h.Themes.Update(true, 1.0, true);
            var contrast = h.Render();
            Assert.True(Differing(odd, contrast, new RectF(0, 0, normal.Width, normal.Height)) > 10000);
            Assert.True(contrast.Pixels.Count(p => (p >> 24) != 0) > contrast.Pixels.Length * 0.9);
        }
    }
}
