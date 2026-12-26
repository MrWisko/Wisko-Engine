namespace Wisko.Engine.World;

/// <summary>
/// A Part's sound: a project WAV file it plays (from Play's start, or when a script says so), heard from
/// where the Part is (Spatial) or flat. Saved in Scene.json as "Sound"; immutable like materials and lights.
/// </summary>
public sealed record PartSound
{
    /// <summary>The project path of a WAV file ("Assets/Sounds/engine.wav").</summary>
    public string Clip { get; init; } = string.Empty;

    /// <summary>0 to 4 (1 = as recorded).</summary>
    public float Volume { get; init; } = 1f;

    /// <summary>Speed and pitch, 0.1 to 4.</summary>
    public float Pitch { get; init; } = 1f;

    public bool Loop { get; init; }

    /// <summary>Starts when Play starts.</summary>
    public bool PlayOnStart { get; init; } = true;

    /// <summary>Heard from the Part's position (louder near, panned); off: the same everywhere.</summary>
    public bool Spatial { get; init; } = true;

    /// <summary>Full level within this many studs.</summary>
    public float MinDistance { get; init; } = 10f;

    /// <summary>Silent beyond this many studs.</summary>
    public float MaxDistance { get; init; } = 200f;

    /// <summary>"Music", "Effects", "Ambient", "UI" (or Master).</summary>
    public string Bus { get; init; } = "Effects";

    public static readonly IReadOnlyList<string> BusChoices = ["Effects", "Music", "Ambient", "UI", "Master"];

    public PartSound Sanitized()
    {
        static float Clamp(float v, float min, float max, float fallback) => float.IsFinite(v) ? global::System.Math.Clamp(v, min, max) : fallback;
        var min = Clamp(MinDistance, 0.1f, 10000f, 10f);
        return this with
        {
            Clip = Clip.Trim().Replace('\\', '/'),
            Volume = Clamp(Volume, 0f, 4f, 1f),
            Pitch = Clamp(Pitch, 0.1f, 4f, 1f),
            MinDistance = min,
            MaxDistance = global::System.Math.Max(Clamp(MaxDistance, 0.2f, 100000f, 200f), min + 0.1f),
            Bus = BusChoices.FirstOrDefault(b => string.Equals(b, Bus, StringComparison.OrdinalIgnoreCase)) ?? "Effects"
        };
    }
}
