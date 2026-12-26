using Wisko.Engine.World;

namespace Wisko.Engine.Audio;

/// <summary>
/// One Play session's sound: what scripts play (Audio.Play) and the Parts' own sounds (Part.Sound), which
/// follow their Parts each frame. Ending the session stops every sound and puts the buses back.
/// </summary>
public sealed class AudioSession
{
    private readonly Dictionary<Part, int> _emitters = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<int> _scriptVoices = [];

    public AudioSession(AudioEngine engine, string? projectRoot)
    {
        Engine = engine;
        ProjectRoot = projectRoot;
    }

    public AudioEngine Engine { get; }

    public string? ProjectRoot { get; }

    public AudioMixer Mixer => Engine.Mixer;

    /// <summary>Sounds started by scripts that are still playing or paused.</summary>
    public int ScriptSoundCount
    {
        get
        {
            _scriptVoices.RemoveWhere(id => !Mixer.Exists(id));
            return _scriptVoices.Count;
        }
    }

    /// <summary>A project sound played by a script; its voice id.</summary>
    public bool TryPlay(string path, AudioPlayOptions options, out int id, out string? error)
    {
        id = 0;
        if (!Engine.TryGetClip(ProjectRoot, path, out var clip, out error))
        {
            return false;
        }

        if (!string.IsNullOrEmpty(options.Bus) && Mixer.Bus(options.Bus) is null)
        {
            error = $"no audio bus \"{options.Bus}\" (buses: {string.Join(", ", Mixer.BusNames)}; Audio.CreateBus makes one)";
            return false;
        }

        id = Mixer.Play(clip!, options);
        _scriptVoices.Add(id);
        return true;
    }

    /// <summary>Loads (decodes) a sound ahead of its first play.</summary>
    public bool TryPreload(string path, out string? error) => Engine.TryGetClip(ProjectRoot, path, out _, out error);

    /// <summary>Play's start: every Part sound marked Play on Start begins (problems logged through <paramref name="warn"/>).</summary>
    public void StartEmitters(IEnumerable<Part> parts, Action<string>? warn)
    {
        foreach (var part in parts)
        {
            if (part.Sound is { PlayOnStart: true } && !PlayEmitter(part, out var error))
            {
                warn?.Invoke($"'{part.Name}' sound: {error}");
            }
        }
    }

    /// <summary>Starts (or restarts) the Part's sound.</summary>
    public bool PlayEmitter(Part part, out string? error)
    {
        error = null;
        if (part.Sound is not { } sound)
        {
            error = $"'{part.Name}' has no sound";
            return false;
        }

        StopEmitter(part, 0f);
        if (!Engine.TryGetClip(ProjectRoot, sound.Clip, out var clip, out error))
        {
            return false;
        }

        _emitters[part] = Mixer.Play(clip!, OptionsOf(part, sound));
        return true;
    }

    public void StopEmitter(Part part, float fadeSeconds)
    {
        if (_emitters.Remove(part, out var id))
        {
            Mixer.Stop(id, fadeSeconds);
        }
    }

    public void SetEmitterPaused(Part part, bool paused)
    {
        if (_emitters.TryGetValue(part, out var id))
        {
            Mixer.SetPaused(id, paused);
        }
    }

    public bool EmitterPlaying(Part part) => _emitters.TryGetValue(part, out var id) && Mixer.IsPlaying(id);

    /// <summary>A changed Part sound (volume, pitch, loop, distances) reaches its playing voice.</summary>
    public void RefreshEmitter(Part part)
    {
        if (part.Sound is { } sound && _emitters.TryGetValue(part, out var id))
        {
            Mixer.Update(id, _ => OptionsOf(part, sound));
        }
    }

    /// <summary>Each frame: Part sounds follow their Parts; finished or destroyed ones are forgotten.</summary>
    public void Update(Func<Part, bool> exists)
    {
        List<Part>? ended = null;
        foreach (var (part, id) in _emitters)
        {
            if (!exists(part) || !Mixer.Exists(id))
            {
                if (!exists(part))
                {
                    Mixer.Stop(id);
                }

                (ended ??= []).Add(part);
                continue;
            }

            if (part.Sound is { Spatial: true })
            {
                var position = part.Position;
                Mixer.Update(id, o => o with { Position = position });
            }
        }

        if (ended is not null)
        {
            foreach (var part in ended)
            {
                _emitters.Remove(part);
            }
        }
    }

    /// <summary>Play stopped: every sound stops and the buses go back to their defaults.</summary>
    public void End()
    {
        Mixer.StopAll();
        Mixer.ResetBuses();
        _emitters.Clear();
        _scriptVoices.Clear();
    }

    private static AudioPlayOptions OptionsOf(Part part, PartSound sound) => new()
    {
        Volume = sound.Volume,
        Pitch = sound.Pitch,
        Loop = sound.Loop,
        Bus = sound.Bus,
        Position = sound.Spatial ? part.Position : null,
        MinDistance = sound.MinDistance,
        MaxDistance = sound.MaxDistance
    };
}
