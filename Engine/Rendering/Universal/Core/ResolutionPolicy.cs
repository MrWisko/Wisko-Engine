using System.Globalization;
using Wisko.Engine.Graphics;

namespace Wisko.Engine.Rendering.Universal;

/// <summary>The machine-local "3D Resolution" choice (editor-graphics.json; never in a project).</summary>
internal readonly record struct RenderResolutionSetting(RenderResolutionMode Mode, int Percent = 100)
{
    public static RenderResolutionSetting Auto => new(RenderResolutionMode.Auto);

    public static RenderResolutionSetting Native => new(RenderResolutionMode.Native);

    /// <summary>A fixed percentage, clamped to 50-100.</summary>
    public static RenderResolutionSetting Fixed(int percent) => new(RenderResolutionMode.Fixed, global::System.Math.Clamp(percent, 50, 100));
}

internal enum RenderResolutionMode
{
    Auto,
    Native,
    Fixed
}

/// <summary>A GPU's class for the resolution budgets (Apple GPUs; measured and tuned in M6).</summary>
internal enum GpuTier
{
    /// <summary>M1/M2/M3/M4/M5 base chips (7-10 GPU cores).</summary>
    Base,

    /// <summary>Pro chips (14-20 cores).</summary>
    Pro,

    /// <summary>Max and Ultra chips.</summary>
    Max
}

/// <summary>Everything the internal 3D resolution depends on.</summary>
internal readonly record struct ResolutionInput(
    int FramebufferWidth,
    int FramebufferHeight,
    float DpiScale,
    QualityLevel Quality,
    QualitySettings Settings,
    bool Msaa,
    int BloomLevels,
    bool AmbientOcclusion,
    GpuTier Tier,
    long RecommendedWorkingSetBytes,
    RenderResolutionSetting Setting);

/// <summary>The chosen internal 3D resolution (<paramref name="Step"/>: the ladder step before the Custom scale) and why.</summary>
internal readonly record struct ResolutionChoice(float Step, float Scale, int Width, int Height, long EstimatedBytes, bool OverBudget, string Reason)
{
    public int Percent => (int)MathF.Round(Scale * 100f, MidpointRounding.AwayFromZero);
}

/// <summary>
/// The internal 3D resolution on Retina Macs (architecture §2.8): the UI always draws at native resolution, the 3D
/// world at framebuffer size x s, with s from a fixed ladder (never continuous), chosen only on events (project open,
/// quality or setting change, a debounced resize, a display change), never per frame: there is no frame-time governor
/// in 1.0. Auto picks the largest s whose pixels fit the quality's budget for the GPU tier and whose targets and shadow
/// maps fit a quarter of the GPU's recommended working set, but never fewer than one 3D pixel per point. The project's
/// Custom render scale multiplies the result (its look is unchanged; only its detail). Low quality draws directly at
/// native resolution. Pure: table-tested headless; used by the Metal backend from M6.
/// </summary>
internal static class ResolutionPolicy
{
    /// <summary>The fixed ladder of scales Auto chooses from.</summary>
    public static readonly float[] Ladder = [1f, 0.875f, 0.75f, 0.625f, 0.5f];

    /// <summary>The share of the GPU's recommended working set that targets and shadow maps may use.</summary>
    public const float MemoryShare = 0.25f;

    /// <summary>
    /// The hysteresis band around the budgets: the current step is kept until it exceeds them by more than this share,
    /// and a larger step is taken only when it fits with this share to spare, so a window resized around a threshold
    /// does not switch back and forth.
    /// </summary>
    public const float Hysteresis = 0.05f;

    /// <summary>The smallest scale any combination gives (a Custom 50% on top of Auto's 50%).</summary>
    public const float MinimumScale = 0.25f;

    /// <summary>Internal-pixel budgets (megapixels) per quality and GPU tier: starting proposal, measured in M6.</summary>
    public static float PixelBudgetMegapixels(QualityLevel quality, GpuTier tier) => (quality, tier) switch
    {
        (QualityLevel.Ultra, GpuTier.Max) => 8.3f,
        (QualityLevel.Ultra, GpuTier.Pro) => 5.2f,
        (QualityLevel.Ultra, _) => 3.7f,
        (_, GpuTier.Max) => 5.2f,
        (_, GpuTier.Pro) => 3.7f,
        _ => 2.3f
    };

    /// <summary>Chooses the internal 3D resolution (no hysteresis; see <see cref="Update"/>).</summary>
    public static ResolutionChoice Choose(in ResolutionInput input)
    {
        var fbW = global::System.Math.Max(1, input.FramebufferWidth);
        var fbH = global::System.Math.Max(1, input.FramebufferHeight);
        if (!input.Settings.PostProcessing)
        {
            // Low (and Custom without post-processing) draws straight into the window: always native.
            return Make(input, 1f, 1f, fbW, fbH, overBudget: false, "direct output draws at native resolution");
        }

        float scale;
        string reason;
        var overBudget = false;
        switch (input.Setting.Mode)
        {
            case RenderResolutionMode.Native:
                scale = 1f;
                reason = "Native";
                break;
            case RenderResolutionMode.Fixed:
                scale = global::System.Math.Clamp(input.Setting.Percent, 50, 100) / 100f;
                reason = string.Create(CultureInfo.InvariantCulture, $"{input.Setting.Percent}%");
                break;
            default:
                var floor = Floor(input);
                scale = float.NaN;
                foreach (var s in Ladder)
                {
                    if (s < floor - 1e-4f)
                    {
                        break;
                    }

                    if (Fits(input, s, 1f))
                    {
                        scale = s;
                        break;
                    }
                }

                if (float.IsNaN(scale))
                {
                    // Nothing fits: the floor (one 3D pixel per point), recorded as over budget.
                    scale = global::System.Math.Max(floor, Ladder[^1]);
                    overBudget = true;
                }

                reason = AutoReason(input, overBudget);
                break;
        }

        return WithStep(input, scale, overBudget, reason);
    }

    /// <summary>
    /// The resolution after an event (resize, display change), with hysteresis in Auto: the current ladder step stays
    /// while it is within <see cref="Hysteresis"/> over the budgets, and a larger step is taken only when it fits with
    /// <see cref="Hysteresis"/> to spare. Settings changes (quality, the 3D Resolution setting) use <see cref="Choose"/>.
    /// </summary>
    public static ResolutionChoice Update(in ResolutionInput input, ResolutionChoice? current)
    {
        var next = Choose(input);
        if (current is not { } now || input.Setting.Mode != RenderResolutionMode.Auto || !input.Settings.PostProcessing
            || MathF.Abs(next.Step - now.Step) < 1e-4f || now.Step < Floor(input) - 1e-4f)
        {
            return next;
        }

        var keep = next.Step < now.Step
            ? Fits(input, now.Step, 1f + Hysteresis)       // going down: only once clearly over
            : !Fits(input, next.Step, 1f - Hysteresis);    // going up: only with room to spare
        return keep ? WithStep(input, now.Step, overBudget: false, AutoReason(input, overBudget: false)) : next;
    }

    /// <summary>
    /// The choice limited to at most <paramref name="maxStep"/> (after a target allocation failure at runtime, fallback
    /// design F8): the same reason with the reduction named, so it is never silent.
    /// </summary>
    public static ResolutionChoice Capped(in ResolutionInput input, ResolutionChoice choice, float maxStep) =>
        choice.Step <= maxStep + 1e-4f || !input.Settings.PostProcessing
            ? choice
            : WithStep(input, maxStep, choice.OverBudget, choice.Reason + string.Create(CultureInfo.InvariantCulture, $", limited to {maxStep * 100f:0.#}% after a GPU memory failure"));

    /// <summary>The ladder step below <paramref name="step"/> (the smallest step stays).</summary>
    public static float StepBelow(float step)
    {
        foreach (var s in Ladder)
        {
            if (s < step - 1e-4f)
            {
                return s;
            }
        }

        return Ladder[^1];
    }

    /// <summary>The internal size for a scale (rounded, at least one pixel).</summary>
    public static (int Width, int Height) Size(int framebufferWidth, int framebufferHeight, float scale) =>
        (global::System.Math.Max(1, (int)MathF.Round(framebufferWidth * scale)), global::System.Math.Max(1, (int)MathF.Round(framebufferHeight * scale)));

    /// <summary>
    /// GPU memory of the 3D targets and shadow maps at an internal size, with bgfx's Metal allocation rule (an MSAA
    /// target is a single-sample texture plus the multisampled one): HDR colour RGBA16F and depth D32FS8 at the internal
    /// size, a resolved depth, ambient occlusion (2 targets), the bloom chain (RGBA16F from half size), the 8-bit window
    /// target for FXAA and the composite, and the quality's shadow maps (32-bit depth).
    /// </summary>
    public static long EstimateBytes(in ResolutionInput input, int width, int height)
    {
        long pixels = (long)width * height;
        var samples = input.Msaa ? 4 : 1;
        var copies = samples > 1 ? 1 + samples : 1;
        var bytes = pixels * 8 * copies + pixels * 8 * copies + pixels * 4;
        if (input.AmbientOcclusion)
        {
            var aoPixels = input.Settings.AmbientOcclusionHalfResolution ? (long)(width / 2) * (height / 2) : pixels;
            bytes += aoPixels * 4 * 2;
        }

        long w = width, h = height;
        for (var level = 0; level < input.BloomLevels; level++)
        {
            w = global::System.Math.Max(1, w / 2);
            h = global::System.Math.Max(1, h / 2);
            bytes += w * h * 8;
        }

        bytes += (long)input.FramebufferWidth * input.FramebufferHeight * 4;
        return bytes + ShadowBytes(input.Settings);
    }

    /// <summary>The quality's shadow maps (32-bit depth): sun cascades, the 4x2 spot atlas, point cubes.</summary>
    public static long ShadowBytes(QualitySettings q)
    {
        long sun = (long)q.ShadowResolution * q.ShadowResolution * q.ShadowCascades * 4;
        long spot = q.MaxSpotShadows > 0 ? (long)q.SpotShadowResolution * 4 * q.SpotShadowResolution * 2 * 4 : 0;
        long point = (long)q.PointShadowResolution * q.PointShadowResolution * 6 * 4 * q.MaxPointShadows;
        return sun + spot + point;
    }

    /// <summary>The log line for a change ("[Graphics] 3D resolution 75% (1920x1080 of 2560x1440): Auto, Medium, budget 3.7 MP").</summary>
    public static string Describe(in ResolutionChoice choice, int framebufferWidth, int framebufferHeight) =>
        $"[Graphics] 3D resolution {choice.Percent}% ({choice.Width}x{choice.Height} of {framebufferWidth}x{framebufferHeight}): {choice.Reason}";

    private static ResolutionChoice Make(in ResolutionInput input, float step, float scale, int width, int height, bool overBudget, string reason) =>
        new(step, scale, width, height, EstimateBytes(input, width, height), overBudget, reason);

    private static ResolutionChoice WithStep(in ResolutionInput input, float step, bool overBudget, string reason)
    {
        var custom = input.Settings.RenderScale;
        var scale = MathF.Max(step * custom, MinimumScale);
        var (width, height) = Size(global::System.Math.Max(1, input.FramebufferWidth), global::System.Math.Max(1, input.FramebufferHeight), scale);
        return Make(input, step, scale, width, height, overBudget,
            custom < 1f ? string.Create(CultureInfo.InvariantCulture, $"{reason}, Custom render scale {custom:0.##}") : reason);
    }

    // Never fewer 3D pixels than points.
    private static float Floor(in ResolutionInput input) => 1f / MathF.Max(input.DpiScale, 1f);

    // Whether a ladder step fits the pixel and memory budgets, each multiplied by margin.
    private static bool Fits(in ResolutionInput input, float step, float margin)
    {
        var (w, h) = Size(global::System.Math.Max(1, input.FramebufferWidth), global::System.Math.Max(1, input.FramebufferHeight), step * input.Settings.RenderScale);
        var budgetPixels = PixelBudgetMegapixels(input.Quality, input.Tier) * 1_000_000f * margin;
        var budgetBytes = input.RecommendedWorkingSetBytes > 0 ? input.RecommendedWorkingSetBytes * (double)MemoryShare * margin : double.MaxValue;
        return (float)w * h <= budgetPixels && EstimateBytes(input, w, h) <= budgetBytes;
    }

    private static string AutoReason(in ResolutionInput input, bool overBudget) => string.Create(CultureInfo.InvariantCulture,
        $"Auto, {input.Quality}, budget {PixelBudgetMegapixels(input.Quality, input.Tier):0.0} MP{(overBudget ? " (over budget at the floor)" : string.Empty)}");
}

/// <summary>
/// Debounces resize events for <see cref="ResolutionPolicy"/>: a new size applies only after no resize for
/// <see cref="QuietSeconds"/>, so dragging a window edge reallocates once, not every frame.
/// </summary>
internal sealed class ResolutionDebouncer
{
    public const double QuietSeconds = 0.25;

    private double _lastResize = double.NegativeInfinity;
    private bool _pending;

    /// <summary>A resize happened at <paramref name="nowSeconds"/>.</summary>
    public void Resized(double nowSeconds)
    {
        _lastResize = nowSeconds;
        _pending = true;
    }

    /// <summary>True once per burst of resizes, when it has been quiet long enough.</summary>
    public bool Due(double nowSeconds)
    {
        if (!_pending || nowSeconds - _lastResize < QuietSeconds)
        {
            return false;
        }

        _pending = false;
        return true;
    }
}
