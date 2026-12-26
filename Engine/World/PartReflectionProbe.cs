namespace Wisko.Engine.World;

/// <summary>
/// A reflection probe: the scene seen from the Part's centre, captured into a cube map that shiny
/// surfaces inside the Part's box reflect (projected onto the box, so walls and objects appear where they are). The
/// Part itself is usually invisible and not collidable; its box is the probe's area. Saved in Scene.json as
/// "ReflectionProbe".
/// </summary>
public sealed record PartReflectionProbe
{
    /// <summary>Pixels per cube face: 64, 128 or 256.</summary>
    public int Resolution { get; init; } = 128;

    /// <summary>Captured again all the time (one face per frame) instead of once.</summary>
    public bool Realtime { get; init; }

    /// <summary>How strongly the captured scene is reflected, 0 to 2.</summary>
    public float Intensity { get; init; } = 1f;

    /// <summary>Probes the renderer keeps (more are ignored, the nearest to the camera first).</summary>
    public const int MaxProbes = 8;

    public static readonly int[] Resolutions = [64, 128, 256];

    public PartReflectionProbe Sanitized() => this with
    {
        Resolution = Resolutions.MinBy(r => global::System.Math.Abs(r - Resolution)),
        Intensity = float.IsFinite(Intensity) ? global::System.Math.Clamp(Intensity, 0f, 2f) : 1f
    };
}
