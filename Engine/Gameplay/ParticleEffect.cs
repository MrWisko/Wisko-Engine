using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Wisko.Engine.Graphics;
using Wisko.Engine.Math;

namespace Wisko.Engine.Gameplay;

/// <summary>
/// A particle effect's settings (the Particles panel): everything a <see cref="ParticleEmitter"/> takes,
/// as one value. A Part's particles (Part.Particles), an effect asset (Assets/Effects/*.particles.json) and the
/// presets are all one of these. Velocity and Area are in the world's axes; the emitter sits at its Part.
/// </summary>
public sealed record ParticleEffect
{
    public float Rate { get; init; } = 50f;
    public float Lifetime { get; init; } = 2f;
    public Vector3 Velocity { get; init; } = new(0f, 2f, 0f);
    public float Spread { get; init; } = 0.2f;
    public float Gravity { get; init; }
    public Vector3 Area { get; init; }
    public Vector3 Color { get; init; } = new(1f, 1f, 1f);
    public float Size { get; init; } = 0.2f;
    public float Length { get; init; }
    public string? Texture { get; init; }
    public int Columns { get; init; } = 1;
    public int Rows { get; init; } = 1;
    public ParticleFrameMode FrameMode { get; init; } = ParticleFrameMode.OverLife;
    public bool Additive { get; init; }
    public bool Lit { get; init; } = true;
    public IReadOnlyList<(float Time, Vector3 Color)> ColorOverLife { get; init; } = [];
    public IReadOnlyList<(float Time, float Value)> AlphaOverLife { get; init; } = [];
    public IReadOnlyList<(float Time, float Value)> SizeOverLife { get; init; } = [];
    public float Spin { get; init; }
    public bool RandomRotation { get; init; }
    public float TrailFade { get; init; } = 1f;
    public int MaxParticles { get; init; } = 2000;

    public static ParticleEffect Default { get; } = new();

    public bool Equals(ParticleEffect? other) =>
        other is not null && Rate.Equals(other.Rate) && Lifetime.Equals(other.Lifetime) && Velocity.Equals(other.Velocity) && Spread.Equals(other.Spread)
        && Gravity.Equals(other.Gravity) && Area.Equals(other.Area) && Color.Equals(other.Color) && Size.Equals(other.Size) && Length.Equals(other.Length)
        && Texture == other.Texture && Columns == other.Columns && Rows == other.Rows && FrameMode == other.FrameMode && Additive == other.Additive
        && Lit == other.Lit && ColorOverLife.SequenceEqual(other.ColorOverLife) && AlphaOverLife.SequenceEqual(other.AlphaOverLife)
        && SizeOverLife.SequenceEqual(other.SizeOverLife) && Spin.Equals(other.Spin) && RandomRotation == other.RandomRotation
        && TrailFade.Equals(other.TrailFade) && MaxParticles == other.MaxParticles;

    public override int GetHashCode() => HashCode.Combine(Rate, Lifetime, Velocity, Size, Color, Texture, ColorOverLife.Count, MaxParticles);

    /// <summary>Every value in range (the emitter's own limits), keys sorted by time and clamped to 0..1.</summary>
    public ParticleEffect Sanitized()
    {
        static float F(float v, float min, float max, float fallback) => float.IsFinite(v) ? global::System.Math.Clamp(v, min, max) : fallback;
        static Vector3 V(Vector3 v, float limit) => new(F(v.X, -limit, limit, 0f), F(v.Y, -limit, limit, 0f), F(v.Z, -limit, limit, 0f));
        static Vector3 C(Vector3 c) => new(F(c.X, 0f, 1f, 1f), F(c.Y, 0f, 1f, 1f), F(c.Z, 0f, 1f, 1f));
        return this with
        {
            Rate = F(Rate, 0f, ParticleEmitter.MaxRate, 50f),
            Lifetime = F(Lifetime, 0.01f, ParticleEmitter.MaxLifetime, 2f),
            Velocity = V(Velocity, 1000f),
            Spread = F(Spread, 0f, 10f, 0.2f),
            Gravity = F(Gravity, -100f, 100f, 0f),
            Area = new Vector3(F(Area.X, 0f, 1000f, 0f), F(Area.Y, 0f, 1000f, 0f), F(Area.Z, 0f, 1000f, 0f)),
            Color = C(Color),
            Size = F(Size, 0.005f, 50f, 0.2f),
            Length = F(Length, 0f, 100f, 0f),
            Texture = string.IsNullOrWhiteSpace(Texture) ? null : Texture.Trim().Replace('\\', '/'),
            Columns = global::System.Math.Clamp(Columns, 1, 64),
            Rows = global::System.Math.Clamp(Rows, 1, 64),
            FrameMode = Enum.IsDefined(FrameMode) ? FrameMode : ParticleFrameMode.OverLife,
            ColorOverLife = [.. ColorOverLife.Take(8).Select(k => (F(k.Time, 0f, 1f, 0f), C(k.Color))).OrderBy(k => k.Item1)],
            AlphaOverLife = [.. AlphaOverLife.Take(8).Select(k => (F(k.Time, 0f, 1f, 0f), F(k.Value, 0f, 1f, 1f))).OrderBy(k => k.Item1)],
            SizeOverLife = [.. SizeOverLife.Take(8).Select(k => (F(k.Time, 0f, 1f, 0f), F(k.Value, 0f, 100f, 1f))).OrderBy(k => k.Item1)],
            Spin = F(Spin, -3600f, 3600f, 0f),
            TrailFade = F(TrailFade, 0f, 1f, 1f),
            MaxParticles = global::System.Math.Clamp(MaxParticles, 1, ParticleEmitter.MaxParticlesPerEmitter)
        };
    }

    /// <summary>Gives the emitter these settings (its position and Enabled are the caller's).</summary>
    public void ApplyTo(ParticleEmitter emitter)
    {
        emitter.Rate = Rate;
        emitter.Lifetime = Lifetime;
        emitter.Velocity = Velocity;
        emitter.Spread = Spread;
        emitter.Gravity = Gravity;
        emitter.Area = Area;
        emitter.Color = Color;
        emitter.Size = Size;
        emitter.Length = Length;
        emitter.Texture = Texture;
        emitter.Columns = Columns;
        emitter.Rows = Rows;
        emitter.FrameMode = FrameMode;
        emitter.Additive = Additive;
        emitter.Lit = Lit;
        emitter.ColorOverLife = ColorOverLife;
        emitter.AlphaOverLife = AlphaOverLife;
        emitter.SizeOverLife = SizeOverLife;
        emitter.Spin = Spin;
        emitter.RandomRotation = RandomRotation;
        emitter.TrailFade = TrailFade;
        emitter.MaxParticles = MaxParticles;
    }

    // ---- The panel's simple view of the over-life keys: an end colour, fade in / out and an end size.

    /// <summary>The colour at the end of a particle's life (its colour when there are no colour keys).</summary>
    public Vector3 EndColor => ColorOverLife.Count == 0 ? Color : ColorOverLife[^1].Color;

    /// <summary>The share of a life spent fading in (0: none).</summary>
    public float FadeIn => AlphaOverLife.Count >= 2 && AlphaOverLife[0].Value < 0.5f ? AlphaOverLife.First(k => k.Value >= 0.99f).Time : 0f;

    /// <summary>The share of a life spent fading out (0: none).</summary>
    public float FadeOut => AlphaOverLife.Count >= 2 && AlphaOverLife[^1].Value < 0.5f ? 1f - AlphaOverLife.Last(k => k.Value >= 0.99f).Time : 0f;

    /// <summary>The size at the end of a life, as a multiple of Size.</summary>
    public float EndSize => SizeOverLife.Count == 0 ? 1f : SizeOverLife[^1].Value;

    public ParticleEffect WithEndColor(Vector3 end) => this with { ColorOverLife = end.Equals(Color) ? [] : [(0f, Color), (1f, end)] };

    /// <summary>A start colour change keeps the end colour as it was.</summary>
    public ParticleEffect WithStartColor(Vector3 start)
    {
        var end = EndColor;
        return (this with { Color = start }).WithEndColor(end);
    }

    public ParticleEffect WithFade(float fadeIn, float fadeOut)
    {
        fadeIn = global::System.Math.Clamp(fadeIn, 0f, 0.9f);
        fadeOut = global::System.Math.Clamp(fadeOut, 0f, 0.95f - fadeIn);
        if (fadeIn <= 0f && fadeOut <= 0f)
        {
            return this with { AlphaOverLife = [] };
        }

        var keys = new List<(float, float)>();
        keys.Add((0f, fadeIn > 0f ? 0f : 1f));
        if (fadeIn > 0f)
        {
            keys.Add((fadeIn, 1f));
        }

        keys.Add((1f - fadeOut, 1f));
        if (fadeOut > 0f)
        {
            keys.Add((1f, 0f));
        }

        return this with { AlphaOverLife = keys };
    }

    public ParticleEffect WithEndSize(float end) => this with { SizeOverLife = MathF.Abs(end - 1f) < 1e-4f ? [] : [(0f, 1f), (1f, global::System.Math.Clamp(end, 0f, 100f))] };

    // ---- Presets (the panel's Preset choice, AddParticles("Fire") in Lua).

    public static readonly (string Name, ParticleEffect Effect)[] Presets =
    [
        ("Fire", new ParticleEffect
        {
            Rate = 120f, Lifetime = 1.1f, Velocity = new(0f, 3.5f, 0f), Spread = 0.35f, Area = new(0.6f, 0.1f, 0.6f), Color = new(1f, 0.85f, 0.45f),
            Size = 0.7f, Additive = true, Lit = false, Spin = 60f, RandomRotation = true, MaxParticles = 600,
            ColorOverLife = [(0f, new Vector3(1f, 0.85f, 0.45f)), (0.5f, new Vector3(1f, 0.38f, 0.12f)), (1f, new Vector3(0.25f, 0.06f, 0.03f))],
            AlphaOverLife = [(0f, 0f), (0.15f, 1f), (1f, 0f)], SizeOverLife = [(0f, 0.6f), (1f, 1.5f)]
        }),
        ("Smoke", new ParticleEffect
        {
            Rate = 25f, Lifetime = 4f, Velocity = new(0f, 1.6f, 0f), Spread = 0.3f, Area = new(0.4f, 0f, 0.4f), Color = new(0.45f, 0.45f, 0.47f),
            Size = 1.2f, Spin = 20f, RandomRotation = true, MaxParticles = 400,
            AlphaOverLife = [(0f, 0f), (0.2f, 1f), (1f, 0f)], SizeOverLife = [(0f, 0.5f), (1f, 3f)]
        }),
        ("Sparks", new ParticleEffect
        {
            Rate = 80f, Lifetime = 0.8f, Velocity = new(0f, 5f, 0f), Spread = 0.9f, Gravity = 1f, Color = new(1f, 0.8f, 0.3f), Size = 0.05f,
            Length = 0.4f, Additive = true, Lit = false, MaxParticles = 500, AlphaOverLife = [(0f, 1f), (0.7f, 1f), (1f, 0f)]
        }),
        ("Rain", new ParticleEffect
        {
            Rate = 600f, Lifetime = 1.4f, Velocity = new(0f, -18f, 0f), Spread = 0.02f, Area = new(30f, 0f, 30f), Color = new(0.65f, 0.75f, 0.9f),
            Size = 0.03f, Length = 0.9f, TrailFade = 0f, MaxParticles = 4000
        }),
        ("Snow", new ParticleEffect
        {
            Rate = 150f, Lifetime = 8f, Velocity = new(0f, -1.2f, 0f), Spread = 0.25f, Area = new(30f, 0f, 30f), Color = new(0.97f, 0.98f, 1f),
            Size = 0.12f, MaxParticles = 3000, AlphaOverLife = [(0f, 0f), (0.1f, 1f), (0.9f, 1f), (1f, 0f)]
        }),
        ("Dust", new ParticleEffect
        {
            Rate = 30f, Lifetime = 2.5f, Velocity = new(0f, 0.6f, 0f), Spread = 1f, Area = new(1f, 0f, 1f), Color = new(0.62f, 0.55f, 0.45f),
            Size = 0.8f, Spin = 15f, RandomRotation = true, MaxParticles = 300, AlphaOverLife = [(0f, 0f), (0.2f, 0.7f), (1f, 0f)],
            SizeOverLife = [(0f, 0.5f), (1f, 2.2f)]
        }),
        ("Magic", new ParticleEffect
        {
            Rate = 70f, Lifetime = 1.6f, Velocity = new(0f, 1.2f, 0f), Spread = 1f, Area = new(0.8f, 0.8f, 0.8f), Color = new(0.55f, 0.75f, 1f),
            Size = 0.18f, Additive = true, Lit = false, Spin = 180f, MaxParticles = 500,
            ColorOverLife = [(0f, new Vector3(0.55f, 0.75f, 1f)), (1f, new Vector3(0.85f, 0.4f, 1f))], AlphaOverLife = [(0f, 0f), (0.2f, 1f), (1f, 0f)],
            SizeOverLife = [(0f, 1f), (1f, 0.2f)]
        }),
        ("Fountain", new ParticleEffect
        {
            Rate = 300f, Lifetime = 2f, Velocity = new(0f, 9f, 0f), Spread = 0.12f, Gravity = 1f, Color = new(0.7f, 0.85f, 1f), Size = 0.08f,
            Length = 0.2f, MaxParticles = 1500, AlphaOverLife = [(0f, 1f), (0.8f, 1f), (1f, 0f)]
        }),
        ("Exhaust", new ParticleEffect
        {
            Rate = 40f, Lifetime = 1.2f, Velocity = new(0f, 0.6f, 0f), Spread = 0.4f, Color = new(0.5f, 0.5f, 0.52f), Size = 0.25f, Spin = 30f,
            RandomRotation = true, MaxParticles = 200, AlphaOverLife = [(0f, 0.6f), (1f, 0f)], SizeOverLife = [(0f, 0.5f), (1f, 2.5f)]
        })
    ];

    public static ParticleEffect? Preset(string name) =>
        Presets.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)).Effect;

    // ---- Effect assets (Assets/Effects/*.particles.json).

    public const string Folder = "Assets/Effects";
    public const string Extension = ".particles.json";

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = null,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static SharedAssetLibrary<ParticleEffect> CreateLibrary() => new(Folder, Extension, Write, Read);

    public static string Write(ParticleEffect effect, string name) =>
        JsonSerializer.Serialize(ToDto(effect, name), Json).Replace("\r\n", "\n") + "\n";

    public static (ParticleEffect? Item, string? Error) Read(string text)
    {
        try
        {
            var dto = JsonSerializer.Deserialize<ParticleEffectDto>(text, Json);
            if (dto is null || dto.FormatVersion is < 1 or > 1)
            {
                return (null, "not a Wisko particle effect (FormatVersion 1)");
            }

            return (FromDto(dto), null);
        }
        catch (JsonException ex)
        {
            return (null, "not valid JSON (" + ex.Message + ")");
        }
    }

    internal static ParticleEffectDto ToDto(ParticleEffect e, string? name)
    {
        var d = Default;
        return new ParticleEffectDto
        {
            FormatVersion = name is null ? null : 1,
            Name = name,
            Rate = e.Rate,
            Lifetime = e.Lifetime,
            Velocity = [e.Velocity.X, e.Velocity.Y, e.Velocity.Z],
            Spread = e.Spread,
            Gravity = e.Gravity.Equals(d.Gravity) ? null : e.Gravity,
            Area = e.Area.Equals(d.Area) ? null : [e.Area.X, e.Area.Y, e.Area.Z],
            Color = Hex(e.Color),
            Size = e.Size,
            Length = e.Length.Equals(d.Length) ? null : e.Length,
            Texture = e.Texture,
            Columns = e.Columns == 1 ? null : e.Columns,
            Rows = e.Rows == 1 ? null : e.Rows,
            FrameMode = e.FrameMode == d.FrameMode ? null : e.FrameMode.ToString(),
            Additive = e.Additive ? true : null,
            Lit = e.Lit ? null : false,
            ColorOverLife = e.ColorOverLife.Count == 0 ? null : [.. e.ColorOverLife.Select(k => new ColorKeyDto { Time = k.Time, Color = Hex(k.Color) })],
            AlphaOverLife = e.AlphaOverLife.Count == 0 ? null : [.. e.AlphaOverLife.Select(k => new[] { k.Time, k.Value })],
            SizeOverLife = e.SizeOverLife.Count == 0 ? null : [.. e.SizeOverLife.Select(k => new[] { k.Time, k.Value })],
            Spin = e.Spin.Equals(d.Spin) ? null : e.Spin,
            RandomRotation = e.RandomRotation ? true : null,
            TrailFade = e.TrailFade.Equals(d.TrailFade) ? null : e.TrailFade,
            MaxParticles = e.MaxParticles == d.MaxParticles ? null : e.MaxParticles
        };
    }

    internal static ParticleEffect FromDto(ParticleEffectDto dto)
    {
        var d = Default;
        static Vector3 Vec(float[]? v, Vector3 fallback) => v is { Length: 3 } ? new Vector3(v[0], v[1], v[2]) : fallback;
        return new ParticleEffect
        {
            Rate = dto.Rate ?? d.Rate,
            Lifetime = dto.Lifetime ?? d.Lifetime,
            Velocity = Vec(dto.Velocity, d.Velocity),
            Spread = dto.Spread ?? d.Spread,
            Gravity = dto.Gravity ?? d.Gravity,
            Area = Vec(dto.Area, d.Area),
            Color = TryHex(dto.Color, out var color) ? color : d.Color,
            Size = dto.Size ?? d.Size,
            Length = dto.Length ?? d.Length,
            Texture = dto.Texture,
            Columns = dto.Columns ?? 1,
            Rows = dto.Rows ?? 1,
            FrameMode = Enum.TryParse<ParticleFrameMode>(dto.FrameMode, ignoreCase: true, out var mode) && Enum.IsDefined(mode) ? mode : d.FrameMode,
            Additive = dto.Additive == true,
            Lit = dto.Lit != false,
            ColorOverLife = [.. (dto.ColorOverLife ?? []).Where(k => TryHex(k.Color, out _)).Select(k => (k.Time, TryHex(k.Color, out var c) ? c : d.Color))],
            AlphaOverLife = [.. (dto.AlphaOverLife ?? []).Where(k => k is { Length: 2 }).Select(k => (k[0], k[1]))],
            SizeOverLife = [.. (dto.SizeOverLife ?? []).Where(k => k is { Length: 2 }).Select(k => (k[0], k[1]))],
            Spin = dto.Spin ?? d.Spin,
            RandomRotation = dto.RandomRotation == true,
            TrailFade = dto.TrailFade ?? d.TrailFade,
            MaxParticles = dto.MaxParticles ?? d.MaxParticles
        }.Sanitized();
    }

    public static string Hex(Vector3 c) => string.Create(CultureInfo.InvariantCulture,
        $"#{(int)MathF.Round(global::System.Math.Clamp(c.X, 0f, 1f) * 255f):X2}{(int)MathF.Round(global::System.Math.Clamp(c.Y, 0f, 1f) * 255f):X2}{(int)MathF.Round(global::System.Math.Clamp(c.Z, 0f, 1f) * 255f):X2}");

    public static bool TryHex(string? text, out Vector3 color)
    {
        color = default;
        var s = (text ?? string.Empty).Trim().TrimStart('#');
        if (s.Length != 6 || !uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v))
        {
            return false;
        }

        color = new Vector3(((v >> 16) & 255) / 255f, ((v >> 8) & 255) / 255f, (v & 255) / 255f);
        return true;
    }
}

/// <summary>A particle effect in JSON: an effect asset's file, or a Part's "Particles" in Scene.json.</summary>
internal sealed class ParticleEffectDto
{
    public int? FormatVersion { get; set; }
    public string? Name { get; set; }
    public float? Rate { get; set; }
    public float? Lifetime { get; set; }
    public float[]? Velocity { get; set; }
    public float? Spread { get; set; }
    public float? Gravity { get; set; }
    public float[]? Area { get; set; }
    public string? Color { get; set; }
    public float? Size { get; set; }
    public float? Length { get; set; }
    public string? Texture { get; set; }
    public int? Columns { get; set; }
    public int? Rows { get; set; }
    public string? FrameMode { get; set; }
    public bool? Additive { get; set; }
    public bool? Lit { get; set; }
    public ColorKeyDto[]? ColorOverLife { get; set; }
    public float[][]? AlphaOverLife { get; set; }
    public float[][]? SizeOverLife { get; set; }
    public float? Spin { get; set; }
    public bool? RandomRotation { get; set; }
    public float? TrailFade { get; set; }
    public int? MaxParticles { get; set; }
}

internal sealed class ColorKeyDto
{
    public float Time { get; set; }
    public string? Color { get; set; }
}
