using System.Globalization;
using Wisko.Engine.Graphics;
using Wisko.Engine.Math;
using Wisko.Engine.Rendering.Universal;

namespace Wisko.Tests.Checks;

/// <summary>
/// Universal Graphics M1: the conventions conversions Metal needs (clip depth 0..1, top-left origin) and the Retina
/// resolution policy, both pure and checked headless before any Metal code uses them (M2-M6).
/// </summary>
internal static class UniversalConventionsChecks
{
    public static void Clip(TestReport report)
    {
        var gl = ClipConventions.OpenGl;
        var metal = ClipConventions.Metal;
        var projection = Matrix4.CreatePerspective(MathF.PI / 3f, 16f / 9f, 0.1f, 100f);
        var lookAt = Matrix4.CreateLookAt(new Vector3(3f, 4f, 10f), Vector3.Zero, Vector3.UnitY);
        var viewProjection = Matrix4.Multiply(projection, lookAt);
        report.Check("OpenGL conventions are the identity (projection, sun lookup = the 0.1.0 bias, spot clip)",
            gl.IsIdentity && Same(gl.Projection(projection), projection) && Same(gl.ShadowLookup(viewProjection), Matrix4.Multiply(ShadowPlanning.GlBias, viewProjection))
            && Same(gl.ShadowClip(viewProjection), viewProjection) && !gl.FlipRenderTargetV && !gl.CubeFaceFlipY);

        // Metal projection: the same frustum, depth 0 at the near plane and 1 at the far plane.
        var near = Transform(metal.Projection(projection), new Vector3(0f, 0f, -0.1f));
        var far = Transform(metal.Projection(projection), new Vector3(0f, 0f, -100f));
        var mid = Transform(metal.Projection(projection), new Vector3(1f, 0.5f, -5f));
        var midGl = Transform(projection, new Vector3(1f, 0.5f, -5f));
        report.Check("Metal projection: clip depth 0 at near and 1 at far; x and y as in OpenGL",
            MathF.Abs(near.Z) < 1e-5f && MathF.Abs(far.Z - 1f) < 1e-4f && MathF.Abs(mid.X - midGl.X) < 1e-6f && MathF.Abs(mid.Y - midGl.Y) < 1e-6f
            && MathF.Abs(mid.Z - (midGl.Z * 0.5f + 0.5f)) < 1e-6f,
            string.Create(CultureInfo.InvariantCulture, $"near {near.Z:0.######}, far {far.Z:0.######}, mid {mid.Z:0.######} vs GL {midGl.Z:0.######}"));

        // Sun lookups: every point maps to the texel each backend rendered it into (u equal, v mirrored, same depth).
        var cascade = new SunCascadePlan();
        var camera = new ViewSetup(lookAt, projection, new Vector3(3f, 4f, 10f), (Vector3.Zero - new Vector3(3f, 4f, 10f)).Normalized(),
            Vector3.UnitX, Vector3.UnitY, MathF.PI / 3f, 16f / 9f, 0.1f, 100f, 1280, 720);
        cascade.Fit(camera, new Vector3(0.3f, 0.8f, 0.5f).Normalized(), 2, 2048, 60f);
        var random = new Random(7);
        var worst = 0f;
        var texelsAgree = true;
        const int size = 2048;
        for (var i = 0; i < 500; i++)
        {
            var p = new Vector3((float)random.NextDouble() * 20f - 10f, (float)random.NextDouble() * 6f, (float)random.NextDouble() * 20f - 10f);
            var g = Transform(gl.ShadowLookup(cascade.ViewProjections[0]), p);
            var m = Transform(metal.ShadowLookup(cascade.ViewProjections[0]), p);
            worst = MathF.Max(worst, MathF.Max(MathF.Abs(m.X - g.X), MathF.Max(MathF.Abs(m.Y - (1f - g.Y)), MathF.Abs(m.Z - g.Z))));

            // Where each backend rasterises the point (from the cascade's clip position) is where it looks it up.
            var clip = Transform(cascade.ViewProjections[0], p);
            var glRow = (int)MathF.Floor((clip.Y * 0.5f + 0.5f) * size);              // OpenGL: rows from the bottom
            var metalRow = (int)MathF.Floor((0.5f - clip.Y * 0.5f) * size);           // Metal: rows from the top
            texelsAgree &= Clamp(glRow) == Clamp((int)MathF.Floor(g.Y * size)) && Clamp(metalRow) == Clamp((int)MathF.Floor(m.Y * size));
        }

        report.Check("Sun shadow lookups: Metal reads the texel Metal rendered (u equal, v mirrored, depth equal), OpenGL unchanged",
            worst < 2e-6f && texelsAgree, string.Create(CultureInfo.InvariantCulture, $"worst difference {worst:0.0e0}"));

        // Spot (perspective) lookups through the shader's divide and *0.5+0.5.
        var spot = ShadowPlanning.SpotViewProjection(new LightRecord { Position = new Vector3(0f, 8f, 0f), Direction = new Vector3(0f, -1f, 0f), Range = 20f, OuterAngleRadians = 1f });
        worst = 0f;
        for (var i = 0; i < 200; i++)
        {
            var p = new Vector3((float)random.NextDouble() * 6f - 3f, (float)random.NextDouble() * 4f, (float)random.NextDouble() * 6f - 3f);
            var g = Transform(gl.ShadowClip(spot), p) * 0.5f + new Vector3(0.5f, 0.5f, 0.5f);
            var m = Transform(metal.ShadowClip(spot), p) * 0.5f + new Vector3(0.5f, 0.5f, 0.5f);
            // Metal's stored depth for this point: the 0..1 projection's z / w.
            var stored = Transform(ClipConventions.RemapDepthToZeroOne(spot), p).Z;
            worst = MathF.Max(worst, MathF.Max(MathF.Abs(m.X - g.X), MathF.Max(MathF.Abs(m.Y - (1f - g.Y)), MathF.Max(MathF.Abs(m.Z - g.Z), MathF.Abs(m.Z - stored)))));
        }

        report.Check("Spot shadow lookups: u equal, v mirrored, depth equal to what Metal's depth pass stores",
            worst < 5e-6f, string.Create(CultureInfo.InvariantCulture, $"worst difference {worst:0.0e0}"));
        report.Check("Metal samples its render targets with v flipped and mirrors cube faces (M5 verifies the cube on the GPU)",
            metal.FlipRenderTargetV && metal.CubeFaceFlipY && !metal.IsIdentity);
    }

    public static void Resolution(TestReport report)
    {
        // The displays of the plan (framebuffer pixels, scale) and the expected Auto scale per quality and GPU tier.
        var displays = new (string Name, int W, int H, float Dpi)[]
        {
            ("13-inch 1440x900@2", 2880, 1800, 2f), ("14-inch 1512x982@2", 3024, 1964, 2f), ("16-inch 1728x1117@2", 3456, 2234, 2f),
            ("1080p@1", 1920, 1080, 1f), ("1440p@1", 2560, 1440, 1f), ("4K@2", 3840, 2160, 2f), ("5K@2", 5120, 2880, 2f), ("6K@2", 6016, 3384, 2f)
        };
        var expected = new (QualityLevel Quality, GpuTier Tier, float[] Scales)[]
        {
            (QualityLevel.Medium, GpuTier.Pro, [0.75f, 0.75f, 0.625f, 1f, 1f, 0.625f, 0.5f, 0.5f]),
            (QualityLevel.High, GpuTier.Pro, [0.75f, 0.75f, 0.625f, 1f, 1f, 0.625f, 0.5f, 0.5f]),
            (QualityLevel.Ultra, GpuTier.Pro, [1f, 0.875f, 0.75f, 1f, 1f, 0.75f, 0.5f, 0.5f]),
            (QualityLevel.Medium, GpuTier.Base, [0.625f, 0.5f, 0.5f, 1f, 1f, 0.5f, 0.5f, 0.5f]),
            (QualityLevel.Medium, GpuTier.Max, [1f, 0.875f, 0.75f, 1f, 1f, 0.75f, 0.5f, 0.5f]),
        };
        foreach (var (quality, tier, scales) in expected)
        {
            var got = new List<string>();
            var ok = true;
            for (var d = 0; d < displays.Length; d++)
            {
                var choice = ResolutionPolicy.Choose(Input(displays[d].W, displays[d].H, displays[d].Dpi, quality, tier));
                got.Add($"{displays[d].Name} {choice.Percent}%{(choice.OverBudget ? " (over)" : string.Empty)}");
                ok &= MathF.Abs(choice.Scale - scales[d]) < 1e-4f && choice.Scale >= 1f / displays[d].Dpi - 1e-4f;
            }

            report.Check($"3D resolution, Auto, {quality} on a {tier} GPU: the planned ladder step per display, never under one pixel per point",
                ok, string.Join("; ", got));
        }

        var sixK = ResolutionPolicy.Choose(Input(6016, 3384, 2f, QualityLevel.Medium, GpuTier.Pro));
        var p1440 = ResolutionPolicy.Choose(Input(2560, 1440, 1f, QualityLevel.Medium, GpuTier.Base));
        report.Check("3D resolution: when nothing fits, the floor (one pixel per point) is used and recorded as over budget",
            sixK is { Scale: 0.5f, OverBudget: true } && p1440 is { Scale: 1f, OverBudget: true }, $"{sixK.Reason} | {p1440.Reason}");

        var low = ResolutionPolicy.Choose(Input(6016, 3384, 2f, QualityLevel.Low, GpuTier.Base, QualitySettings.Low));
        report.Check("3D resolution: Low draws directly at native resolution", low is { Scale: 1f, Width: 6016, Height: 3384 }, low.Reason);

        var native = ResolutionPolicy.Choose(Input(3456, 2234, 2f, QualityLevel.Ultra, GpuTier.Base) with { Setting = RenderResolutionSetting.Native });
        var fixed60 = ResolutionPolicy.Choose(Input(3456, 2234, 2f, QualityLevel.Ultra, GpuTier.Base) with { Setting = RenderResolutionSetting.Fixed(60) });
        var fixed30 = RenderResolutionSetting.Fixed(30);
        report.Check("3D resolution: Native is 100%, a fixed percentage is used as set (50-100)",
            native.Scale == 1f && MathF.Abs(fixed60.Scale - 0.6f) < 1e-6f && fixed30.Percent == 50, $"{native.Percent}% {fixed60.Percent}% fixed(30)={fixed30.Percent}");

        var custom = ResolutionPolicy.Choose(Input(2880, 1800, 2f, QualityLevel.Custom, GpuTier.Pro, QualitySettings.Medium with { RenderScale = 0.5f }));
        report.Check("3D resolution: a project's Custom render scale multiplies the chosen scale (its detail, not its look)",
            MathF.Abs(custom.Scale - 0.5f) < 1e-6f && custom.Width == 1440 && custom.Reason.Contains("Custom render scale", StringComparison.Ordinal),
            $"{custom.Percent}% {custom.Width}x{custom.Height}: {custom.Reason}");

        // Memory: a small GPU working set lowers the scale; unknown (0) imposes no memory limit.
        var roomy = ResolutionPolicy.Choose(Input(3456, 2234, 2f, QualityLevel.Ultra, GpuTier.Max));
        var tight = ResolutionPolicy.Choose(Input(3456, 2234, 2f, QualityLevel.Ultra, GpuTier.Max) with { RecommendedWorkingSetBytes = 3L << 30 });
        report.Check("3D resolution: targets and shadow maps stay within a quarter of the GPU working set (or the floor is flagged)",
            tight.Scale < roomy.Scale && (tight.EstimatedBytes <= (3L << 30) / 4 || tight.OverBudget),
            string.Create(CultureInfo.InvariantCulture, $"roomy {roomy.Percent}% {roomy.EstimatedBytes / 1048576.0:0} MB, tight {tight.Percent}% {tight.EstimatedBytes / 1048576.0:0} MB"));
        var msaa = Input(2560, 1440, 1f, QualityLevel.Medium, GpuTier.Pro);
        report.Check("Memory estimate: MSAA targets count the single-sample and the 4x texture (bgfx's Metal rule)",
            ResolutionPolicy.EstimateBytes(msaa, 1000, 1000) - ResolutionPolicy.EstimateBytes(msaa with { Msaa = false }, 1000, 1000) == 1000L * 1000 * 8 * 4 * 2);

        // No flicker: the same input always gives the same answer; small changes keep the current size.
        var steady = Input(2880, 1800, 2f, QualityLevel.Medium, GpuTier.Pro);
        var first = ResolutionPolicy.Choose(steady);
        var same = Enumerable.Range(0, 600).All(_ => ResolutionPolicy.Update(steady, first) == first);
        // Hysteresis around the 3.7 MP budget (Medium, Pro): 2560x1440 (3.69 MP) fits at 100%; 2580x1440 (3.72 MP) is
        // just over, so 100% stays; far over (16-inch) steps down; coming back up needs 5% to spare.
        var at100 = ResolutionPolicy.Choose(Input(2560, 1440, 2f, QualityLevel.Medium, GpuTier.Pro));
        var slightlyOver = ResolutionPolicy.Update(Input(2580, 1440, 2f, QualityLevel.Medium, GpuTier.Pro), at100);
        var farOver = ResolutionPolicy.Update(Input(3456, 2234, 2f, QualityLevel.Medium, GpuTier.Pro), at100);
        var at875 = ResolutionPolicy.Choose(Input(2700, 1440, 2f, QualityLevel.Medium, GpuTier.Pro));
        var backNear = ResolutionPolicy.Update(Input(2560, 1440, 2f, QualityLevel.Medium, GpuTier.Pro), at875);
        var backRoomy = ResolutionPolicy.Update(Input(2400, 1350, 2f, QualityLevel.Medium, GpuTier.Pro), at875);
        report.Check("3D resolution never changes in a steady state; resizes around a budget threshold do not switch back and forth (5% band)",
            same && at100.Scale == 1f && slightlyOver is { Scale: 1f, Width: 2580 } && farOver.Scale == 0.625f
            && at875.Scale == 0.875f && backNear is { Scale: 0.875f, Width: 2240 } && backRoomy.Scale == 1f,
            $"{at100.Percent}% -> {slightlyOver.Percent}% ({slightlyOver.Width}) / {farOver.Percent}%; {at875.Percent}% -> {backNear.Percent}% ({backNear.Width}) / {backRoomy.Percent}%");

        var debounce = new ResolutionDebouncer();
        debounce.Resized(0.0);
        var a = debounce.Due(0.1);
        var b = debounce.Due(0.3);
        var c = debounce.Due(0.4);
        debounce.Resized(1.0);
        debounce.Resized(1.2);
        var d1 = debounce.Due(1.3);
        var d2 = debounce.Due(1.46);
        report.Check("Resizes are debounced: one change 250 ms after the last resize event", !a && b && !c && !d1 && d2);
        report.Check("The change is logged in one line",
            ResolutionPolicy.Describe(first, 2880, 1800) == "[Graphics] 3D resolution 75% (2160x1350 of 2880x1800): Auto, Medium, budget 3.7 MP",
            ResolutionPolicy.Describe(first, 2880, 1800));
    }

    private static ResolutionInput Input(int w, int h, float dpi, QualityLevel quality, GpuTier tier, QualitySettings? settings = null) =>
        new(w, h, dpi, quality, settings ?? (quality == QualityLevel.Ultra ? QualitySettings.Ultra : quality == QualityLevel.High ? QualitySettings.High : QualitySettings.Medium),
            Msaa: true, BloomLevels: 5, AmbientOcclusion: true, tier, RecommendedWorkingSetBytes: 18L << 30, RenderResolutionSetting.Auto);

    private static int Clamp(int row) => global::System.Math.Clamp(row, 0, 2047);

    private static Vector3 Transform(in Matrix4 m, Vector3 p)
    {
        var x = m.M11 * p.X + m.M12 * p.Y + m.M13 * p.Z + m.M14;
        var y = m.M21 * p.X + m.M22 * p.Y + m.M23 * p.Z + m.M24;
        var z = m.M31 * p.X + m.M32 * p.Y + m.M33 * p.Z + m.M34;
        var w = m.M41 * p.X + m.M42 * p.Y + m.M43 * p.Z + m.M44;
        return new Vector3(x / w, y / w, z / w);
    }

    private static bool Same(in Matrix4 a, in Matrix4 b) =>
        a.M11 == b.M11 && a.M12 == b.M12 && a.M13 == b.M13 && a.M14 == b.M14 && a.M21 == b.M21 && a.M22 == b.M22 && a.M23 == b.M23 && a.M24 == b.M24
        && a.M31 == b.M31 && a.M32 == b.M32 && a.M33 == b.M33 && a.M34 == b.M34 && a.M41 == b.M41 && a.M42 == b.M42 && a.M43 == b.M43 && a.M44 == b.M44;
}
