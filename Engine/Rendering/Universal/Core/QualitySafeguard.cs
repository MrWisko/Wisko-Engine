using System.Globalization;
using Wisko.Engine.Graphics;

namespace Wisko.Engine.Rendering.Universal;

/// <summary>The safeguard's decision: the 3D View starts at <paramref name="Level"/> instead of the project's level, and why.</summary>
internal readonly record struct SafeguardDecision(QualityLevel ProjectLevel, QualityLevel Level, float EstimatedMs, float BudgetMs, int Width, int Height, string Reason);

/// <summary>
/// The quality safeguard (fallback design doc 05 §5.2 rule 3): when a project's level is above what this Mac is expected
/// to sustain, the editor's 3D View starts at the highest level that is, machine-locally, logged and shown, never silently.
/// The project's saved level is not changed. Reductions come in a fixed order: the internal resolution first (the
/// <see cref="ResolutionPolicy"/> choice at each level), then the quality level. Pure: table-tested headless.
/// <para>
/// The estimate is GPU time = cost per internal megapixel at the level / the GPU's throughput relative to the measured
/// Mac. Costs: measured in M6 on the M5 Pro (16-core GPU, Apple10): the worst of benchmark scenes 1-9, GPU p95 at Auto
/// (100%, 2560x1440), divided by the megapixels; fixed costs such as shadow maps are folded in, so smaller images are
/// over-estimated (the safe side). Relative throughput for other Macs is an <b>estimate</b> from public GPU core counts
/// and generations, not a measurement; only the M5 Pro row is measured (M1-class: PENDING hardware). Budgets: doc 04 §5.
/// </para>
/// </summary>
internal static class QualitySafeguard
{
    /// <summary>Measured GPU ms per internal megapixel (M5 Pro, M6; the M5 Pro's throughput is 1).</summary>
    public static float CostPerMegapixel(QualityLevel level) => level switch
    {
        QualityLevel.Low => 0.52f,       // 1.89 ms p95 (scene 04) at 3.69 MP
        QualityLevel.Medium => 1.28f,    // 4.70 ms (scene 09)
        QualityLevel.High => 1.44f,      // 5.29 ms (scene 09)
        _ => 2.51f                       // Ultra: 9.25 ms (scene 03)
    };

    /// <summary>
    /// The GPU's throughput relative to the measured M5 Pro (1.0): ESTIMATES by Apple GPU family (7 = M1, 8 = M2,
    /// 9 = M3/M4, 10 = M5) and class; to be replaced by measurements on each class (M1: PENDING).
    /// </summary>
    public static float RelativeThroughput(int appleFamily, GpuTier tier)
    {
        var generation = appleFamily switch
        {
            <= 7 => 0.55f,
            8 => 0.7f,
            9 => 0.9f,
            _ => 1f
        };
        var cores = tier switch
        {
            GpuTier.Base => 0.55f,
            GpuTier.Pro => 1f,
            _ => 2f
        };
        return generation * cores;
    }

    /// <summary>
    /// GPU p95 budget (ms) for a level on a GPU class (doc 04 §5): base chips aim at 60 Hz (Ultra is not a target there:
    /// null), Pro and Max chips at 120 Hz.
    /// </summary>
    public static float? BudgetMs(QualityLevel level, GpuTier tier) => (tier, level) switch
    {
        (GpuTier.Base, QualityLevel.Low) => 8f,
        (GpuTier.Base, QualityLevel.Medium) => 16.6f,
        (GpuTier.Base, QualityLevel.High) => 25f,
        (GpuTier.Base, _) => null,
        (_, QualityLevel.Low) => 4f,
        (_, QualityLevel.Medium) => 8.3f,
        (_, QualityLevel.High) => 12f,
        _ => 16.6f
    };

    /// <summary>The estimated GPU ms for a level at an internal size.</summary>
    public static float EstimateMs(QualityLevel level, int width, int height, int appleFamily, GpuTier tier) =>
        CostPerMegapixel(level) * (width * (float)height / 1_000_000f) / RelativeThroughput(appleFamily, tier);

    /// <summary>
    /// The safeguard for a project at <paramref name="projectLevel"/>: null when that level fits its budget (or is Low or
    /// Custom: Custom values are the person's own choice); otherwise the highest lower level that fits, or Low.
    /// <paramref name="inputFor"/> gives the resolution input at a level (that level's quality values, MSAA, bloom, AO).
    /// </summary>
    public static SafeguardDecision? Check(QualityLevel projectLevel, Func<QualityLevel, ResolutionInput> inputFor, int appleFamily)
    {
        if (projectLevel is QualityLevel.Low or QualityLevel.Custom)
        {
            return null;
        }

        var first = Estimate(projectLevel);
        if (first.Budget is { } budget && first.Ms <= budget)
        {
            return null;
        }

        for (var level = projectLevel - 1; level >= QualityLevel.Low; level--)
        {
            var e = Estimate(level);
            if (level == QualityLevel.Low || (e.Budget is { } b && e.Ms <= b))
            {
                return new SafeguardDecision(projectLevel, level, first.Ms, first.Budget ?? 0f, first.Width, first.Height, string.Create(CultureInfo.InvariantCulture,
                    $"{projectLevel} is estimated at {first.Ms:0.0} ms of GPU time per frame at {first.Width}x{first.Height} on this Mac{(first.Budget is { } fb ? " (budget " + fb.ToString("0.#", CultureInfo.InvariantCulture) + " ms)" : " (not a target on this class of Mac)")}; {level} is estimated at {e.Ms:0.0} ms at {e.Width}x{e.Height}"));
            }
        }

        return null;

        (float Ms, float? Budget, int Width, int Height) Estimate(QualityLevel level)
        {
            var input = inputFor(level);
            var choice = ResolutionPolicy.Choose(input);
            return (EstimateMs(level, choice.Width, choice.Height, appleFamily, input.Tier), BudgetMs(level, input.Tier), choice.Width, choice.Height);
        }
    }
}
