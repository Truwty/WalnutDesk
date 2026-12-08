using System.Numerics;
using WalnutDesk.Components.Audio;
using WalnutDesk.Components.Panels;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Windows;
using WalnutDesk.Settings;
using WalnutDesk.TestSupport;

namespace WalnutDesk.Core.Tests;

/// <summary>The desk's own sounds, made in code: that each is a proper WAV file, that it is the sound it is meant to be (measured, since nobody is listening), and that volume works.</summary>
public class SoundSynthTests
{
    private static readonly DeskSound[] All = { DeskSound.Paper, DeskSound.Drawer, DeskSound.Click, DeskSound.Bell };

    private static short[] Samples(byte[] wav)
    {
        var s = new short[(wav.Length - 44) / 2];
        for (var i = 0; i < s.Length; i++) s[i] = (short)(wav[44 + i * 2] | wav[45 + i * 2] << 8);
        return s;
    }

    private static int Int32(byte[] b, int at) => b[at] | b[at + 1] << 8 | b[at + 2] << 16 | b[at + 3] << 24;
    private static int Int16(byte[] b, int at) => b[at] | b[at + 1] << 8;
    private static string Text(byte[] b, int at) => new string(new[] { (char)b[at], (char)b[at + 1], (char)b[at + 2], (char)b[at + 3] });

    private static double Peak(byte[] wav) => Samples(wav).Max(s => Math.Abs((int)s)) / 32768.0;

    /// <summary>The share of the sound's power in a band of frequencies (a discrete Fourier transform of its first 8192 samples).</summary>
    private static (double Fraction, double PeakHz, double AroundPeak) Spectrum(byte[] wav, double lowHz, double highHz)
    {
        const int n = 8192;
        var data = new Complex[n];
        var s = Samples(wav);
        for (var i = 0; i < Math.Min(n, s.Length); i++) data[i] = s[i] / 32768.0;
        Fft(data);
        var power = new double[n / 2];
        for (var i = 0; i < power.Length; i++) power[i] = data[i].Magnitude * data[i].Magnitude;
        var total = power.Sum();
        double Hz(int bin) => bin * (double)SoundSynth.SampleRate / n;
        var band = 0.0;
        for (var i = 0; i < power.Length; i++)
            if (Hz(i) >= lowHz && Hz(i) < highHz) band += power[i];
        var top = Array.IndexOf(power, power.Max());
        var near = 0.0;
        for (var i = 0; i < power.Length; i++)
            if (Math.Abs(Hz(i) - Hz(top)) <= 30) near += power[i];
        return (band / total, Hz(top), near / total);
    }

    private static void Fft(Complex[] a)
    {
        var n = a.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            var bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) (a[i], a[j]) = (a[j], a[i]);
        }
        for (var len = 2; len <= n; len <<= 1)
        {
            var w = Complex.FromPolarCoordinates(1, -2 * Math.PI / len);
            for (var i = 0; i < n; i += len)
            {
                var wn = Complex.One;
                for (var k = 0; k < len / 2; k++)
                {
                    var u = a[i + k];
                    var v = a[i + k + len / 2] * wn;
                    a[i + k] = u + v;
                    a[i + k + len / 2] = u - v;
                    wn *= w;
                }
            }
        }
    }

    [Fact]
    public void Every_sound_is_a_well_formed_WAV_file_of_one_channel_and_sixteen_bits()
    {
        foreach (var sound in All)
        {
            foreach (var volume in new[] { 0.0, 0.5, 1.0 })
            {
                var wav = SoundSynth.Make(sound, volume);
                var label = $"{sound} at {volume}";
                Assert.Equal("RIFF", Text(wav, 0));
                Assert.Equal(wav.Length - 8, Int32(wav, 4));
                Assert.Equal("WAVE", Text(wav, 8));
                Assert.Equal("fmt ", Text(wav, 12));
                Assert.Equal(16, Int32(wav, 16));
                Assert.Equal(1, Int16(wav, 20));
                Assert.Equal(1, Int16(wav, 22));
                Assert.Equal(SoundSynth.SampleRate, Int32(wav, 24));
                Assert.Equal(SoundSynth.SampleRate * 2, Int32(wav, 28));
                Assert.Equal(2, Int16(wav, 32));
                Assert.Equal(16, Int16(wav, 34));
                Assert.Equal("data", Text(wav, 36));
                Assert.Equal(wav.Length - 44, Int32(wav, 40));
                Assert.True(wav.Length % 2 == 0, "whole samples: " + label);
            }
        }
    }

    [Fact]
    public void Each_sound_lasts_as_long_as_it_says()
    {
        foreach (var sound in All)
        {
            var samples = Samples(SoundSynth.Make(sound, 1.0)).Length;
            var expected = SoundSynth.Length(sound).TotalSeconds * SoundSynth.SampleRate;
            Assert.True(Math.Abs(samples - expected) <= 1, $"{sound} is {samples} samples long, not {expected}");
        }
        Assert.True(SoundSynth.Length(DeskSound.Click) < TimeSpan.FromSeconds(0.15), "a click is short");
        Assert.True(SoundSynth.Length(DeskSound.Bell) < TimeSpan.FromSeconds(2.5), "a bell does not go on and on");
    }

    [Fact]
    public void Each_sound_is_clearly_audible_at_full_volume_and_never_clips()
    {
        foreach (var sound in All)
        {
            var peak = Peak(SoundSynth.Make(sound, 1.0));
            Assert.True(peak >= 0.5, $"{sound} peaks at only {peak:0.00}");
            Assert.True(peak <= 0.9, $"{sound} peaks at {peak:0.00}: too near the top");
            var rms = Math.Sqrt(Samples(SoundSynth.Make(sound, 1.0)).Average(s => (s / 32768.0) * (s / 32768.0)));
            Assert.True(rms >= 0.03, $"{sound} is barely there (rms {rms:0.000})");
        }
    }

    [Fact]
    public void Each_sound_begins_and_ends_in_silence_so_it_never_clicks_by_accident()
    {
        foreach (var sound in All)
        {
            var s = Samples(SoundSynth.Make(sound, 1.0));
            Assert.Equal(0, (int)s[0]);
            Assert.True(Math.Abs((int)s[^1]) <= 1, $"{sound} ends with {s[^1]}");
            var tail = s.Skip(s.Length - 44).Max(v => Math.Abs((int)v)) / 32768.0;
            Assert.True(tail < 0.01, $"the last two thousandths of a second of {sound} are still at {tail:0.000}");
        }
    }

    [Fact]
    public void A_sound_is_the_same_bytes_every_time()
    {
        foreach (var sound in All)
            foreach (var volume in new[] { 0.3, 1.0 })
                Assert.Equal(SoundSynth.Make(sound, volume), SoundSynth.Make(sound, volume));
    }

    [Fact]
    public void The_four_sounds_are_different_from_one_another()
    {
        for (var a = 0; a < All.Length; a++)
            for (var b = a + 1; b < All.Length; b++)
                Assert.False(SoundSynth.Make(All[a], 1.0).SequenceEqual(SoundSynth.Make(All[b], 1.0)), $"{All[a]} and {All[b]} are the same sound");
    }

    [Fact]
    public void A_click_is_a_short_tone_of_about_two_kilohertz()
    {
        var (high, peakHz, _) = Spectrum(SoundSynth.Make(DeskSound.Click, 1.0), 1500, 1e9);
        Assert.True(peakHz is > 1850 and < 1950, $"the click's pitch is {peakHz:0} Hz");
        Assert.True(high > 0.9, $"only {high:0.00} of the click is above 1.5 kHz");
    }

    [Fact]
    public void Paper_is_a_broad_bright_rustle_not_a_tone()
    {
        var (high, _, nearPeak) = Spectrum(SoundSynth.Make(DeskSound.Paper, 1.0), 3000, 1e9);
        Assert.True(high > 0.7, $"only {high:0.00} of the rustle is above 3 kHz");
        Assert.True(nearPeak < 0.1, $"{nearPeak:0.00} of the rustle is at one pitch: it is a note, not paper");
    }

    [Fact]
    public void A_drawer_is_a_low_rumble()
    {
        var (low, _, _) = Spectrum(SoundSynth.Make(DeskSound.Drawer, 1.0), 0, 1000);
        Assert.True(low > 0.85, $"only {low:0.00} of the drawer is below 1 kHz");
    }

    [Fact]
    public void The_bell_is_a_ringing_tone_at_its_pitch()
    {
        var (_, peakHz, nearPeak) = Spectrum(SoundSynth.Make(DeskSound.Bell, 1.0), 0, 1e9);
        Assert.True(peakHz is > 1040 and < 1055, $"the bell rings at {peakHz:0} Hz");
        Assert.True(nearPeak > 0.6, $"only {nearPeak:0.00} of the bell is at its pitch");
    }

    [Fact]
    public void Volume_scales_a_sound_and_nought_is_silence()
    {
        foreach (var sound in All)
        {
            var silent = Samples(SoundSynth.Make(sound, 0.0));
            Assert.True(silent.All(s => s == 0), $"{sound} at volume 0 makes a sound");
            var before = 0.0;
            foreach (var volume in new[] { 0.1, 0.25, 0.5, 0.75, 1.0 })
            {
                var peak = Peak(SoundSynth.Make(sound, volume));
                Assert.True(peak > before, $"{sound} is no louder at {volume} ({peak:0.000}) than at the volume before ({before:0.000})");
                before = peak;
            }
        }
    }

    [Fact]
    public void Volume_is_not_applied_in_a_straight_line_because_the_ear_is_not()
    {
        foreach (var sound in All)
        {
            var half = Peak(SoundSynth.Make(sound, 0.5)) / Peak(SoundSynth.Make(sound, 1.0));
            Assert.True(half > 0.25 && half < 0.5, $"half volume is {half:0.00} of the amplitude for {sound}");
        }
    }

    [Fact]
    public void Volumes_outside_nought_to_one_and_not_numbers_are_made_safe()
    {
        foreach (var sound in All)
        {
            Assert.Equal(SoundSynth.Make(sound, 1.0), SoundSynth.Make(sound, 7.5));
            Assert.Equal(SoundSynth.Make(sound, 1.0), SoundSynth.Make(sound, double.PositiveInfinity));
            Assert.Equal(SoundSynth.Make(sound, 0.0), SoundSynth.Make(sound, -3.0));
            Assert.Equal(SoundSynth.Make(sound, 0.0), SoundSynth.Make(sound, double.NaN));
            Assert.Equal(SoundSynth.Make(sound, 0.0), SoundSynth.Make(sound, double.NegativeInfinity));
        }
    }
}

/// <summary>The sounds as the person has asked for them: off unless switched on, at their volume, silenced the moment they switch off.</summary>
public class DeskSoundsTests
{
    private sealed class Rig : IDisposable
    {
        public readonly PanelHarness H = new();
        public readonly FakeSound Player = new();
        public readonly MemoryLog Log = new();
        public long Now;
        public readonly DeskSounds Sounds;

        public Rig(bool on = true, double volume = 0.5)
        {
            H.Settings.Update(s => s with { Audio = new AudioSettings { Enabled = on, Volume = volume } });
            Sounds = new DeskSounds(Player, () => H.Settings.Current.Audio, () => Now, Log);
        }

        public void Dispose() => H.Dispose();
    }

    [Fact]
    public void Nothing_is_played_unless_sounds_are_switched_on()
    {
        using var r = new Rig(on: false);
        foreach (var sound in new[] { DeskSound.Paper, DeskSound.Drawer, DeskSound.Click, DeskSound.Bell })
            Assert.False(r.Sounds.Play(sound));
        Assert.Equal(0, r.Player.Played.Count);
        Assert.True(!DeskSettings.Defaults.Audio.Enabled, "and they are off in a new installation");
    }

    [Fact]
    public void A_sound_is_played_at_the_volume_the_person_chose()
    {
        using var r = new Rig(volume: 0.5);
        Assert.True(r.Sounds.Play(DeskSound.Paper));
        Assert.Equal(1, r.Player.Played.Count);
        Assert.Equal(SoundSynth.Make(DeskSound.Paper, 0.5), r.Player.Played[0]);
    }

    [Fact]
    public void A_change_of_volume_is_heard_with_the_next_sound()
    {
        using var r = new Rig(volume: 0.5);
        r.Sounds.Play(DeskSound.Bell);
        r.H.Settings.Update(s => s with { Audio = s.Audio with { Volume = 1.0 } });
        r.Now += 1000;
        r.Sounds.Play(DeskSound.Bell);
        Assert.Equal(SoundSynth.Make(DeskSound.Bell, 0.5), r.Player.Played[0]);
        Assert.Equal(SoundSynth.Make(DeskSound.Bell, 1.0), r.Player.Played[1]);
    }

    [Fact]
    public void Each_file_is_made_once_and_kept()
    {
        using var r = new Rig();
        r.Sounds.Play(DeskSound.Drawer);
        r.Now += 500;
        r.Sounds.Play(DeskSound.Drawer);
        Assert.Equal(2, r.Player.Played.Count);
        Assert.True(ReferenceEquals(r.Player.Played[0], r.Player.Played[1]), "the same bytes, not made again");
    }

    [Fact]
    public void The_same_sound_is_not_started_again_within_a_moment_but_another_sound_is()
    {
        using var r = new Rig();
        Assert.True(r.Sounds.Play(DeskSound.Paper));
        r.Now = 30;
        Assert.False(r.Sounds.Play(DeskSound.Paper), "a drag that raises a sheet many times a second makes one rustle");
        Assert.True(r.Sounds.Play(DeskSound.Click));
        r.Now = DeskSounds.MinimumGapMs;
        Assert.True(r.Sounds.Play(DeskSound.Paper));
        Assert.Equal(3, r.Player.Played.Count);
    }

    [Fact]
    public void A_clock_that_goes_backwards_does_not_silence_the_desk()
    {
        using var r = new Rig();
        r.Now = 10_000;
        Assert.True(r.Sounds.Play(DeskSound.Click));
        r.Now = 100;                                   // the clock was set back
        Assert.True(r.Sounds.Play(DeskSound.Click));
    }

    [Fact]
    public void Too_quiet_to_hear_plays_nothing()
    {
        // given the settings directly: the settings store would already have put a volume that is not a number back to its default
        foreach (var (volume, played) in new[] { (0.0, false), (0.01, false), (double.NaN, false), (DeskSounds.Quietest, true), (1.0, true) })
        {
            var player = new FakeSound();
            var sounds = new DeskSounds(player, () => new AudioSettings { Enabled = true, Volume = volume }, () => 0L);
            Assert.Equal(played, sounds.Play(DeskSound.Click));
            Assert.Equal(played ? 1 : 0, player.Played.Count);
        }
    }

    [Fact]
    public void A_player_that_fails_is_written_in_the_log_and_the_desk_carries_on()
    {
        using var h = new PanelHarness();
        var log = new MemoryLog();
        var now = 0L;
        h.Settings.Update(s => s with { Audio = s.Audio with { Enabled = true } });
        var broken = new ThrowingPlayer { Fail = true };
        var sounds = new DeskSounds(broken, () => h.Settings.Current.Audio, () => now, log);
        Assert.False(sounds.Play(DeskSound.Bell));
        Assert.True(log.Has("Sound", "play.failed"));
        broken.Fail = false;
        Assert.True(sounds.Play(DeskSound.Bell), "a failure does not hold the sound back: the next try goes straight through");
        sounds.Silence();
        broken.Fail = true;
        sounds.Silence();                              // does not throw either
        Assert.True(log.Has("Sound", "stop.failed"));
    }

    [Fact]
    public void Switching_sounds_off_or_turning_them_right_down_silences_what_is_playing_at_once()
    {
        using var r = new Rig();
        using var follow = r.Sounds.Follow(r.H.Settings);
        r.H.Settings.Update(s => s with { Audio = s.Audio with { Volume = 0.8 } });
        Assert.Equal(0, r.Player.Stops);                                                       // a louder sound is no reason to stop
        r.H.Settings.Update(s => s with { Audio = s.Audio with { Enabled = false } });
        Assert.Equal(1, r.Player.Stops);
        r.H.Settings.Update(s => s with { Audio = s.Audio with { Enabled = false, Volume = 0.3 } });
        Assert.Equal(1, r.Player.Stops);                                                       // it was off already: nothing to stop
        r.H.Settings.Update(s => s with { Audio = s.Audio with { Enabled = true } });
        Assert.Equal(1, r.Player.Stops);
        r.H.Settings.Update(s => s with { Audio = s.Audio with { Volume = 0.0 } });
        Assert.Equal(2, r.Player.Stops);
    }

    [Fact]
    public void Once_released_it_no_longer_follows_the_settings()
    {
        using var r = new Rig();
        var follow = r.Sounds.Follow(r.H.Settings);
        follow.Dispose();
        follow.Dispose();                                                                      // twice is harmless
        r.H.Settings.Update(s => s with { Audio = s.Audio with { Enabled = false } });
        Assert.Equal(0, r.Player.Stops);
    }

    [Fact]
    public void Silence_stops_the_player()
    {
        using var r = new Rig();
        r.Sounds.Silence();
        Assert.Equal(1, r.Player.Stops);
    }

    private sealed class ThrowingPlayer : ISoundPlayer
    {
        public bool Fail { get; set; }
        public void Play(byte[] wavFile) { if (Fail) throw new InvalidOperationException("no sound device"); }
        public void Stop() { if (Fail) throw new InvalidOperationException("no sound device"); }
    }
}
