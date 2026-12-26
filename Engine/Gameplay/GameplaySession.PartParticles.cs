using Wisko.Engine.World;

namespace Wisko.Engine.Gameplay;

// Parts' own particle effects (Part.Particles) in Play: one emitter each, kept at its Part.
public sealed partial class GameplaySession
{
    private readonly Dictionary<Part, ParticleEmitter> _partEmitters = new(ReferenceEqualityComparer.Instance);

    /// <summary>How many Parts have an emitter now (tests, statistics).</summary>
    public int PartEmitterCount => _partEmitters.Count;

    /// <summary>Play starts: every Part with particles gets its emitter (emitting when Play on start is on).</summary>
    public void StartPartParticles(IEnumerable<Part> parts, Action<string>? warn = null)
    {
        foreach (var part in parts)
        {
            if (part.Particles is { } particles && AttachPartEmitter(part, particles.Effect, particles.PlayOnStart) is null)
            {
                warn?.Invoke($"'{part.Name}': its particles are not shown (at most {ParticleSystem.MaxEmitters} emitters at once)");
            }
        }
    }

    /// <summary>The Part's emitter, or null.</summary>
    public ParticleEmitter? PartEmitter(Part part) =>
        _partEmitters.TryGetValue(part, out var emitter) && !emitter.Destroyed ? emitter : null;

    /// <summary>Gives the Part an emitter with these settings (replacing one it had); null when there is no room.</summary>
    public ParticleEmitter? AttachPartEmitter(Part part, ParticleEffect effect, bool enabled)
    {
        if (_partEmitters.Remove(part, out var old) && !old.Destroyed)
        {
            Particles.Destroy(old);
        }

        if (Particles.Create() is not { } emitter)
        {
            return null;
        }

        effect.Sanitized().ApplyTo(emitter);
        emitter.Position = part.Position;
        emitter.Enabled = enabled;
        _partEmitters[part] = emitter;
        return emitter;
    }

    /// <summary>The Part's emitter goes (its particles with it).</summary>
    public void DetachPartEmitter(Part part)
    {
        if (_partEmitters.Remove(part, out var emitter) && !emitter.Destroyed)
        {
            Particles.Destroy(emitter);
        }
    }

    /// <summary>Each frame, before the particles move: emitters follow their Parts; those of removed Parts go.</summary>
    public void UpdatePartParticles(Func<Part, bool> present)
    {
        if (_partEmitters.Count == 0)
        {
            return;
        }

        List<Part>? gone = null;
        foreach (var (part, emitter) in _partEmitters)
        {
            if (emitter.Destroyed || !present(part))
            {
                (gone ??= []).Add(part);
                continue;
            }

            emitter.Position = part.Position;
        }

        foreach (var part in gone ?? [])
        {
            DetachPartEmitter(part);
        }
    }
}
