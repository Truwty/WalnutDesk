using WalnutDesk.Components.Panels;
using WalnutDesk.Core.IO;
using WalnutDesk.Core.Windows;
using WalnutDesk.Settings;

namespace WalnutDesk.Components.Audio;

/// <summary>
/// The desk's sounds as the person has asked for them: nothing at all unless sounds are switched on, at the volume they chose, and silenced at once when they switch
/// them off. The WAV files are made when first wanted and kept. Used on the interface thread only.
/// </summary>
public sealed class DeskSounds
{
    /// <summary>The same sound is not started again within this many milliseconds (a drag that raises a sheet many times a second makes one rustle, not a roar).</summary>
    public const long MinimumGapMs = 60;

    /// <summary>Below this volume nothing is played: it could not be heard, and it would only wake the sound device.</summary>
    public const double Quietest = 0.02;

    private readonly ISoundPlayer _player;
    private readonly Func<AudioSettings> _audio;
    private readonly Func<long> _nowMs;
    private readonly ILog _log;
    private readonly Dictionary<(DeskSound Sound, int Step), byte[]> _made = new();
    private readonly Dictionary<DeskSound, long> _last = new();

    public DeskSounds(ISoundPlayer player, Func<AudioSettings> audio, Func<long> nowMs, ILog? log = null)
    {
        _player = player;
        _audio = audio;
        _nowMs = nowMs;
        _log = log ?? NullLog.Instance;
    }

    /// <summary>Plays a sound if sounds are on and it is loud enough to hear and not a repeat of one just started. True when it was handed to the player.</summary>
    public bool Play(DeskSound sound)
    {
        var audio = _audio();
        if (!audio.Enabled || double.IsNaN(audio.Volume) || audio.Volume < Quietest) return false;
        var now = _nowMs();
        if (_last.TryGetValue(sound, out var last) && now - last < MinimumGapMs && now >= last) return false;
        var step = (int)Math.Round(Math.Clamp(audio.Volume, 0.0, 1.0) * 20.0);
        if (!_made.TryGetValue((sound, step), out var wav))
        {
            wav = SoundSynth.Make(sound, step / 20.0);
            _made[(sound, step)] = wav;
        }
        try
        {
            _player.Play(wav);
        }
        catch (Exception ex)
        {
            _log.Warn("Sound", "play.failed", ("sound", sound), ("error", ex.Message));          // a sound is a pleasantry: a failure to make one is written down and no more
            return false;
        }
        _last[sound] = now;
        return true;
    }

    /// <summary>Stops whatever is playing.</summary>
    public void Silence()
    {
        try { _player.Stop(); }
        catch (Exception ex) { _log.Warn("Sound", "stop.failed", ("error", ex.Message)); }
    }

    /// <summary>Silences a sound that is playing the moment the person switches sounds off or turns the volume right down (it does not wait for it to finish).</summary>
    public IDisposable Follow(SettingsStore settings)
    {
        void Changed(DeskSettings before, DeskSettings after)
        {
            var wasOn = before.Audio.Enabled && before.Audio.Volume >= Quietest;
            var isOn = after.Audio.Enabled && after.Audio.Volume >= Quietest;
            if (wasOn && !isOn) Silence();
        }
        settings.Changed += Changed;
        return new Release(() => settings.Changed -= Changed);
    }

    private sealed class Release(Action release) : IDisposable
    {
        private Action? _release = release;
        public void Dispose() => Interlocked.Exchange(ref _release, null)?.Invoke();
    }
}
