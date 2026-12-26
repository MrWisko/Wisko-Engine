using Wisko.Engine.Gameplay;
using Wisko.Engine.Math;
using Wisko.Engine.UI;
using Wisko.Engine.World;

namespace Wisko.Engine.Editor;

/// <summary>What the Particles tab edits: the selection's particles (the first selected Part's are shown).</summary>
internal sealed record ParticleSheetTarget(
    string Selection,
    PartParticles? Particles,
    IReadOnlyList<string> EffectNames,
    int EffectSelected,
    int EffectUsers);

/// <summary>
/// The Environment &amp; Graphics panel's Particles tab (ToolBench ▸ Particles): a Part's particle effect,
/// with presets, effect assets (Assets/Effects/*.particles.json, shared by every Part that uses one), emission, motion and
/// look. Pure: rows from values, edits return new values; the renderer applies them to the selection with undo. Keys "p.*".
/// </summary>
internal static class ParticleSheet
{
    public static readonly string[] AddOptions = ["Default", .. ParticleEffect.Presets.Select(p => p.Name)];

    private static readonly string[] Counts = ["1", "2", "3", "4", "5", "6", "7", "8"];

    private static readonly Dictionary<string, SliderSpec> Sliders = new(StringComparer.Ordinal)
    {
        ["p.rate"] = new(0f, 2000f, 2.5f, 1f, "0", "/s"),
        ["p.lifetime"] = new(0.05f, 20f, 2f, 0f, "0.00", " s"),
        ["p.max"] = new(10f, ParticleEmitter.MaxParticlesPerEmitter, 3f, 10f, "0"),
        ["p.areaX"] = new(0f, 60f, 2f, 0f, "0.0"),
        ["p.areaY"] = new(0f, 60f, 2f, 0f, "0.0"),
        ["p.areaZ"] = new(0f, 60f, 2f, 0f, "0.0"),
        ["p.velX"] = new(-30f, 30f, 1f, 0f, "0.0"),
        ["p.velY"] = new(-30f, 30f, 1f, 0f, "0.0"),
        ["p.velZ"] = new(-30f, 30f, 1f, 0f, "0.0"),
        ["p.spread"] = new(0f, 3f, 1.5f, 0f, "0.00"),
        ["p.gravity"] = new(-2f, 2f, 1f, 0f, "0.00", "×"),
        ["p.spin"] = new(-720f, 720f, 1f, 1f, "0", "°/s"),
        ["p.size"] = new(0.005f, 10f, 3f, 0f, "0.000"),
        ["p.endSize"] = new(0f, 5f, 1.5f, 0f, "0.00", "×"),
        ["p.length"] = new(0f, 5f, 2f, 0f, "0.00"),
        ["p.fadeIn"] = new(0f, 0.9f, 1f, 0f, "0.00"),
        ["p.fadeOut"] = new(0f, 0.95f, 1f, 0f, "0.00"),
        ["p.trail"] = new(0f, 1f, 1f, 0f, "0.00"),
    };

    public static List<SheetRow> Rows(ParticleSheetTarget? target, string? expandedColor, bool readOnly)
    {
        var rows = new List<SheetRow>();
        if (target is null)
        {
            rows.Add(MaterialSheet.Note("Select an object to give it particles"));
            rows.Add(MaterialSheet.Note("(fire, smoke, sparks, rain, ...)."));
            return rows;
        }

        rows.Add(MaterialSheet.Note(target.Selection));
        if (readOnly)
        {
            rows.Add(MaterialSheet.Note("Stop Play Mode to edit particles."));
        }

        if (target.Particles is not { } particles)
        {
            rows.Add(MaterialSheet.Section("PARTICLES"));
            rows.Add(MaterialSheet.Note("No particles yet. Add an effect:"));
            rows.Add(new SheetRow(SheetRowKind.Choice, "p.add", "Add") { Options = AddOptions, Selected = -1, Value = "Choose…" });
            if (target.EffectNames.Count > 0)
            {
                rows.Add(new SheetRow(SheetRowKind.Choice, "p.asset", "Effect asset")
                {
                    Options = ["None", .. target.EffectNames], Selected = 0
                });
            }

            return Finish(rows, readOnly);
        }

        var e = particles.Effect;
        rows.Add(MaterialSheet.Section("EFFECT"));
        var preset = Array.FindIndex(ParticleEffect.Presets, p => p.Effect.Sanitized() == e);
        rows.Add(new SheetRow(SheetRowKind.Choice, "p.preset", "Preset")
        {
            Options = [.. ParticleEffect.Presets.Select(p => p.Name)], Selected = preset, Value = "Custom"
        });
        rows.Add(new SheetRow(SheetRowKind.Choice, "p.asset", "Effect asset")
        {
            Options = ["None (its own)", .. target.EffectNames], Selected = target.EffectSelected + 1
        });
        rows.Add(new SheetRow(SheetRowKind.Buttons, "p.assetAction", string.Empty)
        {
            Options = [particles.EffectAsset is null ? "Save as Effect Asset" : "Unlink (keep as its own)"]
        });
        if (particles.EffectAsset is not null)
        {
            rows.Add(MaterialSheet.Note(target.EffectUsers > 1
                ? $"Shared: edits change all {target.EffectUsers} objects using it."
                : "Shared asset: edits change the asset."));
        }

        rows.Add(MaterialSheet.Toggle("p.playOnStart", "Play on Start", particles.PlayOnStart));

        rows.Add(MaterialSheet.Section("EMISSION"));
        rows.Add(Slider("p.rate", "Rate", e.Rate));
        rows.Add(Slider("p.lifetime", "Lifetime", e.Lifetime));
        rows.Add(Slider("p.max", "Max Particles", e.MaxParticles));
        rows.Add(Slider("p.areaX", "Area X", e.Area.X));
        rows.Add(Slider("p.areaY", "Area Y", e.Area.Y));
        rows.Add(Slider("p.areaZ", "Area Z", e.Area.Z));

        rows.Add(MaterialSheet.Section("MOTION"));
        rows.Add(Slider("p.velX", "Velocity X", e.Velocity.X));
        rows.Add(Slider("p.velY", "Velocity Y", e.Velocity.Y));
        rows.Add(Slider("p.velZ", "Velocity Z", e.Velocity.Z));
        rows.Add(Slider("p.spread", "Spread", e.Spread));
        rows.Add(Slider("p.gravity", "Gravity", e.Gravity));
        rows.Add(Slider("p.spin", "Spin", e.Spin));
        rows.Add(MaterialSheet.Toggle("p.randomRotation", "Random Rotation", e.RandomRotation));

        rows.Add(MaterialSheet.Section("LOOK"));
        MaterialSheet.Color(rows, "p.color", "Start Color", e.Color, expandedColor);
        MaterialSheet.Color(rows, "p.endColor", "End Color", e.EndColor, expandedColor);
        rows.Add(Slider("p.size", "Size", e.Size));
        rows.Add(Slider("p.endSize", "End Size", e.EndSize));
        rows.Add(Slider("p.fadeIn", "Fade In", e.FadeIn));
        rows.Add(Slider("p.fadeOut", "Fade Out", e.FadeOut));
        rows.Add(Slider("p.length", "Streak Length", e.Length));
        if (e.Length > 0f)
        {
            rows.Add(Slider("p.trail", "Streak Fade", e.TrailFade));
        }

        rows.Add(MaterialSheet.Toggle("p.additive", "Additive (glow)", e.Additive));
        rows.Add(MaterialSheet.Toggle("p.lit", "Lit by the scene", e.Lit));
        rows.Add(new SheetRow(SheetRowKind.Texture, "p.texture", "Texture") { Value = e.Texture is null ? "None" : Path.GetFileName(e.Texture) });
        if (e.Texture is not null)
        {
            rows.Add(new SheetRow(SheetRowKind.Choice, "p.columns", "Atlas Columns") { Options = Counts, Selected = global::System.Math.Clamp(e.Columns, 1, 8) - 1 });
            rows.Add(new SheetRow(SheetRowKind.Choice, "p.rows", "Atlas Rows") { Options = Counts, Selected = global::System.Math.Clamp(e.Rows, 1, 8) - 1 });
        }

        rows.Add(MaterialSheet.Section("PREVIEW"));
        rows.Add(MaterialSheet.Note("Selected objects preview their particles."));
        rows.Add(new SheetRow(SheetRowKind.Buttons, "p.actions", string.Empty) { Options = ["Burst", "Remove Particles"] });
        return Finish(rows, readOnly);
    }

    private static List<SheetRow> Finish(List<SheetRow> rows, bool readOnly)
    {
        if (readOnly)
        {
            for (var i = 0; i < rows.Count; i++)
            {
                rows[i] = rows[i] with { Enabled = false };
            }
        }

        return rows;
    }

    internal static SheetRow Slider(string key, string label, float value) => MaterialSheet.Slider(key, label, value, Sliders);

    public static bool IsSlider(string key) => Sliders.ContainsKey(key);

    /// <summary>A slider moved: the effect with that value.</summary>
    public static ParticleEffect Slide(ParticleEffect e, string key, float fraction)
    {
        if (!Sliders.TryGetValue(key, out var spec))
        {
            return e;
        }

        var v = spec.ValueAt(fraction);
        return (key switch
        {
            "p.rate" => e with { Rate = v },
            "p.lifetime" => e with { Lifetime = v },
            "p.max" => e with { MaxParticles = (int)MathF.Round(v) },
            "p.areaX" => e with { Area = new Vector3(v, e.Area.Y, e.Area.Z) },
            "p.areaY" => e with { Area = new Vector3(e.Area.X, v, e.Area.Z) },
            "p.areaZ" => e with { Area = new Vector3(e.Area.X, e.Area.Y, v) },
            "p.velX" => e with { Velocity = new Vector3(v, e.Velocity.Y, e.Velocity.Z) },
            "p.velY" => e with { Velocity = new Vector3(e.Velocity.X, v, e.Velocity.Z) },
            "p.velZ" => e with { Velocity = new Vector3(e.Velocity.X, e.Velocity.Y, v) },
            "p.spread" => e with { Spread = v },
            "p.gravity" => e with { Gravity = v },
            "p.spin" => e with { Spin = v },
            "p.size" => e with { Size = v },
            "p.endSize" => e.WithEndSize(v),
            "p.fadeIn" => e.WithFade(v, e.FadeOut),
            "p.fadeOut" => e.WithFade(e.FadeIn, v),
            "p.length" => e with { Length = v },
            "p.trail" => e with { TrailFade = v },
            _ => e
        }).Sanitized();
    }

    /// <summary>A switch or choice: the particles after it (null: the key is not one of these).</summary>
    public static PartParticles? Click(PartParticles p, string key, SheetHitPart part, int index)
    {
        var e = p.Effect;
        switch (key)
        {
            case "p.playOnStart":
                return p with { PlayOnStart = !p.PlayOnStart };
            case "p.additive":
                return p with { Effect = e with { Additive = !e.Additive } };
            case "p.lit":
                return p with { Effect = e with { Lit = !e.Lit } };
            case "p.randomRotation":
                return p with { Effect = e with { RandomRotation = !e.RandomRotation } };
            case "p.preset":
            {
                var current = Array.FindIndex(ParticleEffect.Presets, x => x.Effect.Sanitized() == e);
                var chosen = MaterialSheet.Step(part, index, current < 0 ? 0 : current, ParticleEffect.Presets.Length);
                return p with { Effect = ParticleEffect.Presets[chosen].Effect.Sanitized() };
            }

            case "p.columns":
                return p with { Effect = (e with { Columns = MaterialSheet.Step(part, index, e.Columns - 1, Counts.Length) + 1 }).Sanitized() };
            case "p.rows":
                return p with { Effect = (e with { Rows = MaterialSheet.Step(part, index, e.Rows - 1, Counts.Length) + 1 }).Sanitized() };
            default:
                return null;
        }
    }

    /// <summary>The effect for an "Add" choice (index into <see cref="AddOptions"/>: Default, then the presets).</summary>
    public static ParticleEffect AddChoice(int index) =>
        index <= 0 || index > ParticleEffect.Presets.Length ? ParticleEffect.Default : ParticleEffect.Presets[index - 1].Effect.Sanitized();

    public static ParticleEffect SetColor(ParticleEffect e, string key, Vector3 color) => key switch
    {
        "p.color" => e.WithStartColor(color).Sanitized(),
        "p.endColor" => e.WithEndColor(color).Sanitized(),
        _ => e
    };

    public static Vector3? ColorOf(ParticleEffect e, string key) => key switch
    {
        "p.color" => e.Color,
        "p.endColor" => e.EndColor,
        _ => null
    };
}
