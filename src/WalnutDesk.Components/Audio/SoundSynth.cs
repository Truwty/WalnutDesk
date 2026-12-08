using WalnutDesk.Components.Panels;

namespace WalnutDesk.Components.Audio;

/// <summary>
/// Makes the desk's own sounds from nothing: noise that is filtered and shaped for the rustle of paper and the slide of a drawer, a short tick for a click, and a few
/// decaying tones for a small bell. No recording is used or needed, so there is nothing to license and nothing to read from the disk. Each sound is a complete WAV file
/// (16-bit, one channel) made in memory, the same bytes every time for the same sound and volume.
/// </summary>
public static class SoundSynth
{
    public const int SampleRate = 22050;

    /// <summary>The sound as a WAV file at a volume from 0 (silent) to 1 (the loudest the desk makes; the system volume still applies on top).</summary>
    public static byte[] Make(DeskSound sound, double volume)
    {
        var v = double.IsNaN(volume) ? 0.0 : Math.Clamp(volume, 0.0, 1.0);
        var samples = sound switch
        {
            DeskSound.Paper => Paper(),
            DeskSound.Drawer => Drawer(),
            DeskSound.Bell => Bell(),
            _ => Click(),
        };
        // the ear hears a doubling of the loudness for about a tenth of the amplitude, so the volume is not applied in a straight line; each sound has its own ceiling
        // so that none of them startles (a click is not as loud as a bell)
        var gain = (float)(Ceiling(sound) * Math.Pow(v, 1.6));
        return Wav(samples, gain);
    }

    /// <summary>How long the sound lasts.</summary>
    public static TimeSpan Length(DeskSound sound) => TimeSpan.FromSeconds(sound switch
    {
        DeskSound.Paper => 0.38,
        DeskSound.Drawer => 0.56,
        DeskSound.Bell => 1.5,
        _ => 0.07,
    });

    private static float Ceiling(DeskSound sound) => sound switch
    {
        DeskSound.Click => 0.55f,
        DeskSound.Paper => 0.70f,
        DeskSound.Drawer => 0.85f,
        _ => 0.75f,
    };

    // ------------------------------------------------------------------------------------------------------------------------------- the sounds

    /// <summary>A soft tick: a very short burst of noise and a tone of about 1.9 kHz that dies away in a few thousandths of a second.</summary>
    private static float[] Click()
    {
        var o = new float[Samples(0.07)];
        var noise = new Noise(0xC11C);
        for (var i = 0; i < o.Length; i++)
        {
            var t = i / (double)SampleRate;
            var tone = Math.Sin(2 * Math.PI * 1900 * t) * Math.Exp(-t / 0.006);
            var tick = noise.Next() * Math.Exp(-t / 0.0015);
            o[i] = (float)((0.8 * tone + 0.5 * tick) * Math.Min(1.0, t / 0.0004));
        }
        return Finish(o, 0.004);
    }

    /// <summary>A sheet rustling: a faint hiss that swells and fades, and a dozen short crinkles of brighter noise at random moments.</summary>
    private static float[] Paper()
    {
        var o = new float[Samples(0.38)];
        var noise = new Noise(0x9A9E2);
        float last = 0f, soft = 0f;
        for (var i = 0; i < o.Length; i++)
        {
            var x = noise.Next();
            var bright = x - 0.92f * last;                      // taking the low part out of noise leaves a hiss...
            last = x;
            soft += 0.5f * (bright - soft);                     // ...and rounding off its very top leaves the band that paper has, between about 1 and 6 kHz
            var along = Math.Sin(Math.PI * i / o.Length);
            o[i] += soft * 0.16f * (float)(along * along);
        }
        for (var g = 0; g < 14; g++)
        {
            var start = (int)(noise.Unit() * 0.30 * SampleRate);
            var length = Samples(0.005 + 0.020 * noise.Unit());
            var amp = 0.25 + 0.75 * noise.Unit();
            var tau = length / 3.0;
            var colour = 0.80f + 0.15f * (float)noise.Unit();
            float before = 0f, rounded = 0f;
            for (var k = 0; k < length && start + k < o.Length; k++)
            {
                var x = noise.Next();
                var y = x - colour * before;
                before = x;
                rounded += 0.5f * (y - rounded);
                o[start + k] += (float)(rounded * amp * Math.Exp(-k / tau) * Math.Min(1.0, k / 12.0));
            }
        }
        return Finish(o, 0.03);
    }

    /// <summary>A drawer: the low rumble and the thin scrape of wood on wood while it runs, then a dull knock as it reaches the end of its run.</summary>
    private static float[] Drawer()
    {
        const double slide = 0.36;
        var o = new float[Samples(0.56)];
        var noise = new Noise(0xD2A3E);
        float low1 = 0f, low2 = 0f, brightLow = 0f, dull = 0f;
        for (var i = 0; i < o.Length; i++)
        {
            var t = i / (double)SampleRate;
            var x = noise.Next();
            low1 += 0.07f * (x - low1);                          // noise with only its low part left: a rumble
            low2 += 0.07f * (low1 - low2);
            brightLow += 0.25f * (x - brightLow);                // and the part between about 100 and 900 Hz: the scrape
            dull += 0.03f * (x - dull);
            var rumble = low2 * 6f;
            var scrape = (brightLow - dull) * 0.9f;
            var swell = Math.Min(1.0, t / 0.05) * (t < slide ? 1.0 : Math.Exp(-(t - slide) / 0.02));
            var catching = 0.72 + 0.28 * Math.Sin(2 * Math.PI * (9 + 5 * Math.Sin(2 * Math.PI * 1.3 * t)) * t);       // the wood catching and letting go
            o[i] = (float)((rumble + scrape) * swell * catching * 0.8);
        }
        var stop = Samples(slide);
        for (var i = 0; stop + i < o.Length; i++)
        {
            var t = i / (double)SampleRate;
            var thump = Math.Sin(2 * Math.PI * 96 * t) * Math.Exp(-t / 0.05) + 0.45 * Math.Sin(2 * Math.PI * 172 * t) * Math.Exp(-t / 0.03);
            var knock = noise.Next() * Math.Exp(-t / 0.004) * 0.35;
            o[stop + i] += (float)(thump + knock);
        }
        return Finish(o, 0.03);
    }

    /// <summary>A small bell: a handful of tones that are not whole multiples of one another, each dying away at its own pace, and one slightly sharp so that the two beat.</summary>
    private static float[] Bell()
    {
        const double f0 = 1046.5;
        var partials = new (double Ratio, double Amp, double Tau)[]
        {
            (1.0, 1.0, 0.9), (2.0, 0.45, 0.6), (2.76, 0.30, 0.35), (3.0, 0.25, 0.30), (4.07, 0.18, 0.20), (5.43, 0.10, 0.12), (6.8, 0.06, 0.08),
        };
        var o = new float[Samples(1.5)];
        for (var i = 0; i < o.Length; i++)
        {
            var t = i / (double)SampleRate;
            var s = 0.0;
            foreach (var (ratio, amp, tau) in partials) s += amp * Math.Sin(2 * Math.PI * f0 * ratio * t) * Math.Exp(-t / tau);
            s += 0.4 * Math.Sin(2 * Math.PI * (f0 + 1.7) * t) * Math.Exp(-t / 0.9);
            o[i] = (float)(s * Math.Min(1.0, t / 0.003));
        }
        return Finish(o, 0.06);
    }

    // ------------------------------------------------------------------------------------------------------------------------------- the pieces

    private static int Samples(double seconds) => (int)Math.Round(seconds * SampleRate);

    /// <summary>Brings the loudest point to exactly 1 and fades the end to nothing, so that no sound ends with a click.</summary>
    private static float[] Finish(float[] o, double fadeSeconds)
    {
        var peak = 0f;
        foreach (var s in o) peak = Math.Max(peak, Math.Abs(s));
        var scale = peak > 1e-6f ? 1f / peak : 0f;
        var fade = Math.Min(o.Length, Math.Max(1, Samples(fadeSeconds)));
        for (var i = 0; i < o.Length; i++)
        {
            var v = o[i] * scale;
            var left = o.Length - 1 - i;
            if (left < fade) v *= left / (float)fade;
            o[i] = v;
        }
        return o;
    }

    /// <summary>A complete WAV file: a 44-byte header and then the samples, 16 bits each.</summary>
    private static byte[] Wav(float[] samples, float gain)
    {
        var data = samples.Length * 2;
        var bytes = new byte[44 + data];
        void Text(int at, string s) { for (var i = 0; i < s.Length; i++) bytes[at + i] = (byte)s[i]; }
        void Int32(int at, int v) { bytes[at] = (byte)v; bytes[at + 1] = (byte)(v >> 8); bytes[at + 2] = (byte)(v >> 16); bytes[at + 3] = (byte)(v >> 24); }
        void Int16(int at, int v) { bytes[at] = (byte)v; bytes[at + 1] = (byte)(v >> 8); }
        Text(0, "RIFF");
        Int32(4, 36 + data);
        Text(8, "WAVE");
        Text(12, "fmt ");
        Int32(16, 16);
        Int16(20, 1);                       // PCM
        Int16(22, 1);                       // one channel
        Int32(24, SampleRate);
        Int32(28, SampleRate * 2);          // bytes a second
        Int16(32, 2);                       // bytes to a sample
        Int16(34, 16);
        Text(36, "data");
        Int32(40, data);
        for (var i = 0; i < samples.Length; i++)
        {
            var v = (int)Math.Round(Math.Clamp(samples[i] * gain, -1f, 1f) * 32767f);
            Int16(44 + i * 2, v);
        }
        return bytes;
    }

    /// <summary>Noise that is the same every time (a small fixed-seed generator, not <see cref="Random"/>, so that a sound is the same on every machine and version).</summary>
    private sealed class Noise
    {
        private uint _state;

        public Noise(uint seed) { _state = seed == 0 ? 0x9E3779B9u : seed; }

        private uint Step()
        {
            _state ^= _state << 13;
            _state ^= _state >> 17;
            _state ^= _state << 5;
            return _state;
        }

        /// <summary>From -1 up to (not including) 1.</summary>
        public float Next() => (Step() >> 8) / 8388608f - 1f;

        /// <summary>From 0 up to (not including) 1.</summary>
        public double Unit() => (Step() >> 8) / 16777216.0;
    }
}
