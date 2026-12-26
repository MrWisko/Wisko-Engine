using Wisko.Engine.Gameplay;

namespace Wisko.Engine.World;

/// <summary>
/// A Part's particle effect (the Particles panel): the effect's settings, the effect asset it uses (if any)
/// and whether it starts emitting when Play starts. In Play the Part gets one emitter that follows it; in Edit Mode a
/// selected Part previews its effect.
/// </summary>
public sealed record PartParticles
{
    /// <summary>The settings (a linked effect's copy: kept in step with the asset while the project is open).</summary>
    public ParticleEffect Effect { get; init; } = ParticleEffect.Default;

    /// <summary>The effect asset it uses ("Assets/Effects/Fire.particles.json"), or null: its own settings.</summary>
    public string? EffectAsset { get; init; }

    /// <summary>Emits from the start of Play (otherwise a script turns it on: object.Particles.Enabled = true).</summary>
    public bool PlayOnStart { get; init; } = true;

    public PartParticles Sanitized() => this with
    {
        Effect = Effect.Sanitized(),
        EffectAsset = string.IsNullOrWhiteSpace(EffectAsset) ? null : EffectAsset.Trim().Replace('\\', '/')
    };
}
