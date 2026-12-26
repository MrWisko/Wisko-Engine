using Wisko.Engine.Math;

namespace Wisko.Engine.Audio;

/// <summary>How a sound plays: level, speed, looping, its bus, and where it is (null: not in the world).</summary>
public sealed record AudioPlayOptions
{
    /// <summary>0 to 4 (1 = as recorded).</summary>
    public float Volume { get; init; } = 1f;

    /// <summary>Playback speed and pitch, 0.1 to 4 (2 = an octave up, twice as fast).</summary>
    public float Pitch { get; init; } = 1f;

    public bool Loop { get; init; }

    /// <summary>"Master", "Music", "Effects", "Ambient", "UI" or a bus a script made. Unknown: Effects.</summary>
    public string Bus { get; init; } = AudioMixer.EffectsBus;

    /// <summary>A position in the world: the sound is heard from there (louder near, panned). Null: flat (Pan applies).</summary>
    public Vector3? Position { get; init; }

    /// <summary>Within this distance (studs) a positioned sound is at full level.</summary>
    public float MinDistance { get; init; } = 10f;

    /// <summary>Beyond this distance (studs) a positioned sound is silent.</summary>
    public float MaxDistance { get; init; } = 200f;

    /// <summary>-1 (left) to 1 (right) for a sound that is not positioned.</summary>
    public float Pan { get; init; }

    /// <summary>Seconds to rise from silence (0: at once).</summary>
    public float FadeIn { get; init; }

    /// <summary>Seconds into the clip to start at.</summary>
    public float StartTime { get; init; }

    public AudioPlayOptions Sanitized() => this with
    {
        Volume = Clamp(Volume, 0f, 4f, 1f),
        Pitch = Clamp(Pitch, 0.1f, 4f, 1f),
        MinDistance = Clamp(MinDistance, 0.01f, 100000f, 10f),
        MaxDistance = global::System.Math.Max(Clamp(MaxDistance, 0.02f, 100000f, 200f), Clamp(MinDistance, 0.01f, 100000f, 10f) + 0.01f),
        Pan = Clamp(Pan, -1f, 1f, 0f),
        FadeIn = Clamp(FadeIn, 0f, 60f, 0f),
        StartTime = Clamp(StartTime, 0f, (float)AudioClip.MaxSeconds, 0f),
        Position = Position is { } p && float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z) ? p : null
    };

    private static float Clamp(float v, float min, float max, float fallback) =>
        float.IsFinite(v) ? global::System.Math.Clamp(v, min, max) : fallback;
}

/// <summary>A bus: sounds mix into it, its effects run, then its volume; every bus feeds Master.</summary>
public sealed class AudioBus
{
    internal AudioBus(string name) => Name = name;

    public string Name { get; }

    /// <summary>0 to 2 (1 = unchanged).</summary>
    public float Volume { get; internal set; } = 1f;

    public bool Muted { get; internal set; }

    internal List<IAudioEffect> Effects { get; } = [];

    internal float[] Buffer = [];

    /// <summary>The loudest sample of the last block after its volume (meters, tests).</summary>
    public float Peak { get; internal set; }
}

/// <summary>
/// Wisko's software mixer: up to <see cref="MaxVoices"/> sounds, each resampled for its pitch, faded,
/// placed in the world (distance attenuation and equal-power panning around the listener) and mixed into a bus;
/// buses run their effects and volume and feed Master, which ends in a soft limiter. 48 kHz stereo float. The device
/// thread calls <see cref="Render"/>; the game calls the rest; one lock guards both (held for a block, ~1 ms).
/// </summary>
public sealed class AudioMixer
{
    public const int SampleRate = 48000;
    public const int MaxVoices = 64;
    public const string MasterBus = "Master";
    public const string MusicBus = "Music";
    public const string EffectsBus = "Effects";
    public const string AmbientBus = "Ambient";
    public const string UiBus = "UI";
    public const int MaxBuses = 32;

    private readonly object _gate = new();
    private readonly List<Voice> _voices = [];
    private readonly Dictionary<string, AudioBus> _buses = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<AudioBus> _busOrder = [];
    private int _nextId;
    private Vector3 _listenerPosition;
    private Vector3 _listenerRight = new(1f, 0f, 0f);

    public AudioMixer()
    {
        foreach (var name in new[] { MasterBus, MusicBus, EffectsBus, AmbientBus, UiBus })
        {
            AddBus(name);
        }
    }

    /// <summary>Frames rendered since the mixer was made.</summary>
    public long FramesRendered { get; private set; }

    /// <summary>Voices playing or paused now.</summary>
    public int VoiceCount
    {
        get
        {
            lock (_gate)
            {
                return _voices.Count;
            }
        }
    }

    /// <summary>Voices taken over because more than <see cref="MaxVoices"/> wanted to play.</summary>
    public int VoicesStolen { get; private set; }

    /// <summary>The bus names, Master first.</summary>
    public IReadOnlyList<string> BusNames
    {
        get
        {
            lock (_gate)
            {
                return _busOrder.Select(b => b.Name).ToList();
            }
        }
    }

    public AudioBus? Bus(string name)
    {
        lock (_gate)
        {
            return _buses.GetValueOrDefault(name);
        }
    }

    /// <summary>A new bus feeding Master (a name of 1 to 32 characters; false when it exists or there are 32).</summary>
    public bool TryCreateBus(string name, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(name) || name.Length > 32)
        {
            error = "a bus name has 1 to 32 characters";
            return false;
        }

        lock (_gate)
        {
            if (_buses.ContainsKey(name))
            {
                return true;
            }

            if (_busOrder.Count >= MaxBuses)
            {
                error = $"there can be at most {MaxBuses} buses";
                return false;
            }

            AddBus(name);
            return true;
        }
    }

    private void AddBus(string name)
    {
        var bus = new AudioBus(name);
        _buses[name] = bus;
        _busOrder.Add(bus);
    }

    public void SetBusVolume(string name, float volume)
    {
        lock (_gate)
        {
            if (_buses.TryGetValue(name, out var bus))
            {
                bus.Volume = float.IsFinite(volume) ? global::System.Math.Clamp(volume, 0f, 2f) : 1f;
            }
        }
    }

    public void SetBusMuted(string name, bool muted)
    {
        lock (_gate)
        {
            if (_buses.TryGetValue(name, out var bus))
            {
                bus.Muted = muted;
            }
        }
    }

    /// <summary>Puts an effect of its kind on the bus (replacing one of the same kind), or removes that kind (effect null).</summary>
    public void SetBusEffect(string name, string kind, IAudioEffect? effect)
    {
        lock (_gate)
        {
            if (!_buses.TryGetValue(name, out var bus))
            {
                return;
            }

            var index = bus.Effects.FindIndex(e => string.Equals(e.Kind, kind, StringComparison.OrdinalIgnoreCase));
            if (effect is null)
            {
                if (index >= 0)
                {
                    bus.Effects.RemoveAt(index);
                }
            }
            else if (index >= 0)
            {
                bus.Effects[index] = effect;
            }
            else
            {
                bus.Effects.Add(effect);
            }
        }
    }

    public IReadOnlyList<string> BusEffects(string name)
    {
        lock (_gate)
        {
            return _buses.TryGetValue(name, out var bus) ? bus.Effects.Select(e => e.Kind).ToList() : [];
        }
    }

    /// <summary>Where the sounds are heard from (the camera): its position, and the right direction sounds pan along.</summary>
    public void SetListener(Vector3 position, Vector3 forward, Vector3 up)
    {
        var f = forward.Length > 1e-6f ? forward.Normalized() : new Vector3(0f, 0f, -1f);
        var right = Vector3.Cross(f, up);
        lock (_gate)
        {
            _listenerPosition = position;
            _listenerRight = right.Length > 1e-6f ? right.Normalized() : new Vector3(1f, 0f, 0f);
        }
    }

    /// <summary>Starts a clip; returns its voice id (above 0). Past <see cref="MaxVoices"/> the quietest non-looping voice makes room.</summary>
    public int Play(AudioClip clip, AudioPlayOptions options)
    {
        options = options.Sanitized();
        lock (_gate)
        {
            if (_voices.Count >= MaxVoices)
            {
                var victim = _voices.Where(v => !v.Options.Loop).OrderBy(v => v.LastGain).FirstOrDefault()
                    ?? _voices.OrderBy(v => v.LastGain).First();
                _voices.Remove(victim);
                VoicesStolen++;
            }

            var voice = new Voice(++_nextId, clip, options)
            {
                Cursor = global::System.Math.Min(options.StartTime * SampleRate, clip.Frames - 1),
                Fade = options.FadeIn > 0f ? 0f : 1f,
                FadeStep = options.FadeIn > 0f ? 1f / (options.FadeIn * SampleRate) : 0f
            };
            _voices.Add(voice);
            return voice.Id;
        }
    }

    public bool IsPlaying(int id)
    {
        lock (_gate)
        {
            return Find(id) is { Paused: false };
        }
    }

    public bool Exists(int id)
    {
        lock (_gate)
        {
            return Find(id) is not null;
        }
    }

    /// <summary>Stops a voice now, or fades it out over <paramref name="fadeSeconds"/>.</summary>
    public void Stop(int id, float fadeSeconds = 0f)
    {
        lock (_gate)
        {
            if (Find(id) is not { } voice)
            {
                return;
            }

            if (fadeSeconds > 0f && float.IsFinite(fadeSeconds))
            {
                voice.FadeStep = -1f / (global::System.Math.Min(fadeSeconds, 60f) * SampleRate);
                voice.StopWhenSilent = true;
                voice.Paused = false;
            }
            else
            {
                _voices.Remove(voice);
            }
        }
    }

    public void SetPaused(int id, bool paused)
    {
        lock (_gate)
        {
            if (Find(id) is { } voice)
            {
                voice.Paused = paused;
            }
        }
    }

    /// <summary>Changes a playing voice (volume, pitch, loop, position, distances, pan): the next block uses it.</summary>
    public void Update(int id, Func<AudioPlayOptions, AudioPlayOptions> change)
    {
        lock (_gate)
        {
            if (Find(id) is { } voice)
            {
                voice.Options = change(voice.Options).Sanitized();
            }
        }
    }

    public AudioPlayOptions? OptionsOf(int id)
    {
        lock (_gate)
        {
            return Find(id)?.Options;
        }
    }

    /// <summary>Seconds into its clip.</summary>
    public double TimeOf(int id)
    {
        lock (_gate)
        {
            return Find(id) is { } voice ? voice.Cursor / SampleRate : 0d;
        }
    }

    /// <summary>The clip's length in seconds (0: no such voice).</summary>
    public double LengthOf(int id)
    {
        lock (_gate)
        {
            return Find(id)?.Clip.Seconds ?? 0d;
        }
    }

    /// <summary>The voice's clip name (a project path for project sounds).</summary>
    public string? ClipNameOf(int id)
    {
        lock (_gate)
        {
            return Find(id)?.Clip.Name;
        }
    }

    public void Seek(int id, double seconds)
    {
        lock (_gate)
        {
            if (Find(id) is { } voice && double.IsFinite(seconds))
            {
                voice.Cursor = global::System.Math.Clamp(seconds * SampleRate, 0d, voice.Clip.Frames - 1);
            }
        }
    }

    public void StopAll()
    {
        lock (_gate)
        {
            _voices.Clear();
        }
    }

    /// <summary>Forgets every bus's effects and settings (a new Play session starts from the project's).</summary>
    public void ResetBuses()
    {
        lock (_gate)
        {
            foreach (var bus in _busOrder)
            {
                bus.Volume = 1f;
                bus.Muted = false;
                bus.Effects.Clear();
            }

            _busOrder.RemoveAll(b => b.Name is not (MasterBus or MusicBus or EffectsBus or AmbientBus or UiBus));
            foreach (var name in _buses.Keys.ToList())
            {
                if (!_busOrder.Any(b => b.Name == name))
                {
                    _buses.Remove(name);
                }
            }
        }
    }

    private Voice? Find(int id)
    {
        foreach (var voice in _voices)
        {
            if (voice.Id == id)
            {
                return voice;
            }
        }

        return null;
    }

    /// <summary>
    /// Everything holds where it is and the output is silent (an exported game paused while its window is in the
    /// background). Scripts' own pauses and volumes are untouched.
    /// </summary>
    public bool Suspended { get; set; }

    /// <summary>Mixes the next <paramref name="frames"/> frames into <paramref name="output"/> (interleaved stereo, overwritten).</summary>
    public void Render(Span<float> output, int frames)
    {
        output[..(frames * 2)].Clear();
        if (Suspended)
        {
            return;
        }

        lock (_gate)
        {
            foreach (var bus in _busOrder)
            {
                if (bus.Buffer.Length < frames * 2)
                {
                    bus.Buffer = new float[frames * 2];
                }

                Array.Clear(bus.Buffer, 0, frames * 2);
            }

            for (var i = _voices.Count - 1; i >= 0; i--)
            {
                var voice = _voices[i];
                if (voice.Paused)
                {
                    continue;
                }

                var bus = _buses.GetValueOrDefault(voice.Options.Bus) ?? _buses[EffectsBus];
                if (!MixVoice(voice, bus.Buffer, frames))
                {
                    _voices.RemoveAt(i);
                }
            }

            var master = _buses[MasterBus];
            foreach (var bus in _busOrder)
            {
                if (ReferenceEquals(bus, master))
                {
                    continue;
                }

                FinishBus(bus, frames);
                for (var s = 0; s < frames * 2; s++)
                {
                    master.Buffer[s] += bus.Buffer[s];
                }
            }

            FinishBus(master, frames);
            for (var s = 0; s < frames * 2; s++)
            {
                // A soft limiter: transparent below about 0.5, never past ±1.
                var x = master.Buffer[s];
                output[s] = MathF.Abs(x) < 0.5f ? x : MathF.Tanh(x);
            }

            FramesRendered += frames;
        }
    }

    private static void FinishBus(AudioBus bus, int frames)
    {
        var block = bus.Buffer.AsSpan(0, frames * 2);
        foreach (var effect in bus.Effects)
        {
            effect.Process(block, frames);
        }

        var gain = bus.Muted ? 0f : bus.Volume;
        var peak = 0f;
        for (var s = 0; s < block.Length; s++)
        {
            block[s] *= gain;
            peak = MathF.Max(peak, MathF.Abs(block[s]));
        }

        bus.Peak = peak;
    }

    // One voice's block: pitch by stepping its cursor, linear interpolation, fade, distance and pan. False: it ended.
    private bool MixVoice(Voice voice, float[] target, int frames)
    {
        var clip = voice.Clip;
        var o = voice.Options;
        var (left, right) = Gains(o);
        voice.LastGain = MathF.Max(left, right) * o.Volume;
        var step = (double)o.Pitch;
        var samples = clip.Samples;
        var channels = clip.Channels;
        var positioned = o.Position is not null;
        for (var f = 0; f < frames; f++)
        {
            if (voice.Cursor >= clip.Frames - 1)
            {
                if (!o.Loop)
                {
                    return false;
                }

                voice.Cursor -= clip.Frames - 1;
            }

            var i = (int)voice.Cursor;
            var t = (float)(voice.Cursor - i);
            float l, r;
            if (channels == 1)
            {
                var a = samples[i];
                l = r = a + (samples[i + 1] - a) * t;
            }
            else
            {
                var a0 = samples[i * 2];
                var a1 = samples[i * 2 + 1];
                l = a0 + (samples[i * 2 + 2] - a0) * t;
                r = a1 + (samples[i * 2 + 3] - a1) * t;
                if (positioned)
                {
                    // A stereo clip placed in the world is heard from one point.
                    l = r = (l + r) * 0.5f;
                }
            }

            var fade = voice.Fade;
            if (voice.FadeStep != 0f)
            {
                fade = voice.Fade = global::System.Math.Clamp(voice.Fade + voice.FadeStep, 0f, 1f);
                if (fade >= 1f && voice.FadeStep > 0f)
                {
                    voice.FadeStep = 0f;
                }
                else if (fade <= 0f && voice.StopWhenSilent)
                {
                    return false;
                }
            }

            var g = o.Volume * fade;
            target[f * 2] += l * left * g;
            target[f * 2 + 1] += r * right * g;
            voice.Cursor += step;
        }

        return true;
    }

    // Left and right gains: distance attenuation (full within MinDistance, inverse beyond, silent at MaxDistance)
    // and equal-power panning by where the sound is to the listener's right; flat sounds use their Pan.
    internal (float Left, float Right) Gains(AudioPlayOptions o)
    {
        float pan;
        var distanceGain = 1f;
        if (o.Position is { } p)
        {
            var d = p - _listenerPosition;
            var distance = d.Length;
            if (distance >= o.MaxDistance)
            {
                return (0f, 0f);
            }

            distanceGain = distance <= o.MinDistance ? 1f : o.MinDistance / distance;

            // The last tenth before MaxDistance fades to silence, so there is no step at the edge.
            var edge = (o.MaxDistance - distance) / (o.MaxDistance * 0.1f);
            distanceGain *= global::System.Math.Clamp(edge, 0f, 1f);
            pan = distance > 1e-4f ? Vector3.Dot(d / distance, _listenerRight) : 0f;

            // Behind or very close: never fully one-sided.
            pan *= global::System.Math.Clamp(distance / MathF.Max(o.MinDistance * 0.25f, 0.01f), 0f, 1f);
        }
        else
        {
            pan = o.Pan;
        }

        // Equal power, scaled so the centre is unchanged (1, 1): a sound in front plays as recorded.
        var angle = (pan + 1f) * MathF.PI / 4f;
        return (MathF.Cos(angle) * 1.41421356f * distanceGain, MathF.Sin(angle) * 1.41421356f * distanceGain);
    }

    private sealed class Voice(int id, AudioClip clip, AudioPlayOptions options)
    {
        public int Id { get; } = id;

        public AudioClip Clip { get; } = clip;

        public AudioPlayOptions Options { get; set; } = options;

        public double Cursor { get; set; }

        public bool Paused { get; set; }

        public float Fade { get; set; } = 1f;

        public float FadeStep { get; set; }

        public bool StopWhenSilent { get; set; }

        public float LastGain { get; set; } = 1f;
    }
}
