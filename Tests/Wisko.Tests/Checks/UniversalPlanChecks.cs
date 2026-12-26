using System.Globalization;
using Wisko.Engine.Atmosphere;
using Wisko.Engine.Graphics;
using Wisko.Engine.Math;
using Wisko.Engine.Rendering;
using Wisko.Engine.Rendering.Universal;
using Wisko.Engine.World;

namespace Wisko.Tests.Checks;

/// <summary>
/// Universal Graphics M1: the backend-neutral frame planning, headless (no GPU), so every backend is held to the same
/// decisions: light selection and per-object limits, culling and draw order, the sun's cascades (golden values from the
/// 0.1.0 code, which M1 moved unchanged), shadow slots and cache signatures, the light layout, calibration, and
/// material resolution with missing or broken textures (through a fake texture factory).
/// </summary>
internal static class UniversalPlanChecks
{
    public static void Lights(TestReport report)
    {
        var textures = new FakeTextureFactory();
        var materials = new MaterialResolver(new TextureCache(textures));
        var meshes = new UniversalMeshCache(new FakeMeshFactory());
        var collector = new SceneCollector();
        var camera = Vector3.Zero;

        // 70 point lights at growing distance (equal brightness): the 64 nearest stay, in scene order.
        var parts = new List<Part>();
        for (var i = 0; i < 70; i++)
        {
            parts.Add(LightPart($"L{i}", new Vector3(10f + (69 - i), 0f, 0f), new PartLight { Intensity = 40f, Range = 20f }));
        }

        collector.Collect(parts, [], [], materials, meshes, 4, camera);
        var kept = collector.Lights.Select(l => l.Part.Name).ToList();
        report.Check("More than 64 lights: the 64 that matter most to the camera are kept, in scene order",
            kept.Count == SceneCollector.MaxLights && kept.SequenceEqual(Enumerable.Range(6, 64).Select(i => $"L{i}")),
            $"{kept.Count} kept, first {kept.FirstOrDefault()}, last {kept.LastOrDefault()}");

        // Ties: 70 equal lights at the same place keep the first ones in scene order.
        parts.Clear();
        for (var i = 0; i < 70; i++)
        {
            parts.Add(LightPart($"T{i}", new Vector3(30f, 0f, 0f), new PartLight { Intensity = 40f, Range = 20f }));
        }

        // A directional light last still comes first in importance.
        parts.Add(LightPart("Sun2", new Vector3(500f, 500f, 500f), PartLight.Create(LightType.Directional)));
        collector.Collect(parts, [], [], materials, meshes, 4, camera);
        kept = collector.Lights.Select(l => l.Part.Name).ToList();
        var circle = kept.Where(n => n.StartsWith('T')).ToList();
        report.Check("Equal scores keep scene order; a directional light is always kept",
            kept.Count == 64 && kept.Contains("Sun2") && circle.SequenceEqual(Enumerable.Range(0, 63).Select(i => $"T{i}")),
            $"{kept.Count} kept, directional {kept.Contains("Sun2")}, circle {circle.Count} (last {circle.LastOrDefault()})");

        // Per object: one Part among 20 lights at different distances; the limit picks the strongest at its bounds.
        parts.Clear();
        var target = new Part("Target", Vector3.Zero, new Vector3(2f, 2f, 2f), Part.DefaultColor);
        parts.Add(target);
        for (var i = 0; i < 20; i++)
        {
            parts.Add(LightPart($"P{i}", new Vector3(2f + i * 0.5f, 0f, 0f), new PartLight { Intensity = 40f, Range = 30f }));
        }

        parts.Add(LightPart("Far", new Vector3(100f, 0f, 0f), new PartLight { Intensity = 1000f, Range = 20f }));
        foreach (var (limit, expected) in new[] { (4, 4), (16, 16), (0, 1), (99, 16) })
        {
            collector.Collect(parts, [], [], materials, meshes, limit, camera);
            var item = collector.Items.Single(i => i.Part == target);
            var chosen = collector.LightIndices.Skip(item.LightStart).Take(item.LightCount).Select(i => collector.Lights[i].Part.Name).ToList();
            report.Check($"Lights per object limit {limit}: the {expected} strongest at the object, strongest first; out of range never",
                item.LightCount == expected && chosen.SequenceEqual(Enumerable.Range(0, expected).Select(i => $"P{i}")) && !chosen.Contains("Far"),
                string.Join(",", chosen));
        }

        // Unlit materials take no lights.
        target.Material = SurfaceMaterial.Default with { Mode = ShadingMode.Unlit };
        collector.Collect(parts, [], [], materials, meshes, 8, camera);
        report.Check("An Unlit material is lit by no light", collector.Items.Single(i => i.Part == target).LightCount == 0);

        // A spot light pointing away does not light an object behind it.
        parts.Clear();
        target.Material = null;
        parts.Add(target);
        parts.Add(LightPart("SpotAway", new Vector3(10f, 0f, 0f), PartLight.Create(LightType.Spot), rotation: new Vector3(0f, -90f, 0f)));
        parts.Add(LightPart("SpotAt", new Vector3(-10f, 0f, 0f), PartLight.Create(LightType.Spot), rotation: new Vector3(0f, -90f, 0f)));
        collector.Collect(parts, [], [], materials, meshes, 8, camera);
        var target2 = collector.Items.Single(i => i.Part == target);
        var spots = collector.LightIndices.Skip(target2.LightStart).Take(target2.LightCount).Select(i => collector.Lights[i].Part.Name).ToList();
        report.Check("Spot lights: only one whose cone reaches the object lights it",
            spots.SequenceEqual(["SpotAt"]), $"{string.Join(",", spots)}; directions {string.Join(" ", collector.Lights.Select(l => $"{l.Part.Name}={Fmt(l.Direction)}"))}");

        // The packed layout (16 floats) round-trips every field the shaders read.
        var record = new LightRecord
        {
            Type = LightType.Spot, Position = new Vector3(1f, 2f, 3f), Range = 7f, Radiance = new Vector3(4f, 5f, 6f),
            Direction = new Vector3(0f, -1f, 0f), CosOuter = 0.5f, CosInner = 0.75f, ShadowSlot = 3
        };
        var data = new float[SceneCollector.MaxLights * LightPacker.FloatsPerLight];
        data[40] = 99f;
        var count = LightPacker.Pack([record, record with { Type = LightType.Directional, ShadowSlot = -1 }], data);
        report.Check("Light layout: 16 floats per light round-trip (position, range, radiance, type, direction, cones, shadow slot); stale data cleared",
            count == 2
            && data[0] == 1f && data[1] == 2f && data[2] == 3f && data[3] == 7f && data[4] == 4f && data[5] == 5f && data[6] == 6f && data[7] == 1f
            && data[8] == 0f && data[9] == -1f && data[10] == 0f && data[11] == 0.5f && data[12] == 0.75f && data[13] == 3f
            && data[16 + 7] == 2f && data[16 + 13] == -1f && data[40] == 0f && data[32] == 0f,
            string.Join(",", data.Take(32).Select(v => v.ToString(CultureInfo.InvariantCulture))));
    }

    public static void Visibility(TestReport report)
    {
        var meshes = new FakeMeshFactory();
        var rigid = meshes.Create("rigid", Cube(), [0, 1, 2], skinned: false);
        var skinned = meshes.Create("skinned", CubeSkinned(), [0, 1, 2], skinned: true);
        var view = CameraView(new Vector3(0f, 0f, 20f), new Vector3(0f, 0f, -1f));
        var items = new List<DrawItem>
        {
            Item(skinned, new Vector3(0f, 0f, 0f), transparent: false),   // 0 opaque skinned
            Item(rigid, new Vector3(1f, 0f, 0f), transparent: false),     // 1 opaque rigid
            Item(rigid, new Vector3(0f, 0f, 40f), transparent: false),    // 2 behind the camera: culled
            Item(rigid, new Vector3(0f, 0f, -10f), transparent: true),    // 3 transparent, far (30)
            Item(rigid, new Vector3(0f, 0f, 10f), transparent: true),     // 4 transparent, near (10)
            Item(rigid, new Vector3(2f, 0f, 0f), transparent: false),     // 5 opaque rigid
            Item(rigid, new Vector3(0f, 0f, -10f), transparent: true),    // 6 transparent, as far as 3 (tie)
            Item(rigid, new Vector3(500f, 0f, 0f), transparent: false),   // 7 far off to the side: culled
        };
        var opaque = new List<int>();
        var transparent = new List<int>();
        var culled = UniversalVisibility.Classify(items, view, opaque, transparent);
        report.Check("Culling: objects behind the camera or outside the frustum are left out",
            culled == 2 && !opaque.Contains(2) && !opaque.Contains(7), $"culled {culled}");
        report.Check("Opaque order: rigid before skinned, then scene order",
            opaque.SequenceEqual([1, 5, 0]), string.Join(",", opaque));
        report.Check("Transparent order: back to front; equal distances keep scene order",
            transparent.SequenceEqual([3, 6, 4]) && MathF.Abs(items[3].SortKey - 30f) < 1e-3f && MathF.Abs(items[4].SortKey - 10f) < 1e-3f,
            $"{string.Join(",", transparent)} keys {items[3].SortKey:0.###}/{items[4].SortKey:0.###}");
    }

    public static void Shadows(TestReport report)
    {
        // The sun's cascades for two fixed views: golden values from the 0.1.0 fit (moved unchanged in M1).
        var plan = new SunCascadePlan();
        var towardSun = new Vector3(0.3f, 0.8f, 0.5f).Normalized();
        var view = CameraView(new Vector3(0f, 20f, 40f), new Vector3(0f, -0.4f, -1f).Normalized(), fovDegrees: 55f, aspect: 16f / 9f, near: 0.1f, far: 2000f);
        plan.Fit(view, towardSun, 4, 2048, 150f);
        CheckCascades(report, "4 cascades, 2048, 150 studs", plan, GoldenA);
        var view2 = CameraView(new Vector3(-35f, 6f, 12f), new Vector3(0.8f, -0.1f, -0.3f).Normalized(), fovDegrees: 70f, aspect: 4f / 3f, near: 0.1f, far: 500f);
        plan.Fit(view2, new Vector3(-0.2f, 0.95f, 0.1f).Normalized(), 2, 1024, 80f);
        CheckCascades(report, "2 cascades, 1024, 80 studs", plan, GoldenB);

        // Texel snapping: the projected origin falls on a whole texel for every cascade (no shimmer while moving).
        var snapped = true;
        for (var c = 0; c < plan.Count; c++)
        {
            var ox = plan.ViewProjections[c].M14 * plan.Resolution * 0.5f;
            var oy = plan.ViewProjections[c].M24 * plan.Resolution * 0.5f;
            snapped &= MathF.Abs(ox - MathF.Round(ox)) < 2e-3f && MathF.Abs(oy - MathF.Round(oy)) < 2e-3f;
        }

        report.Check("Sun cascades are snapped to whole shadow-map texels", snapped);
        report.Check("The sun casts only with cascades and above the horizon",
            SunCascadePlan.Casts(2, Vector3.UnitY) && !SunCascadePlan.Casts(0, Vector3.UnitY) && !SunCascadePlan.Casts(3, new Vector3(0f, -0.5f, 0.8f)));

        // Shadow slots: strongest first, ties in scene order, limits clamped, everything else -1.
        var lights = new List<LightRecord>();
        for (var i = 0; i < 10; i++)
        {
            lights.Add(new LightRecord { Type = LightType.Spot, WantsShadow = i != 4, Score = i == 7 ? 5f : 1f, ShadowSlot = 42, Range = 10f });
        }

        lights.Add(new LightRecord { Type = LightType.Point, WantsShadow = true, Score = 2f, ShadowSlot = 42, Range = 10f });
        lights.Add(new LightRecord { Type = LightType.Point, WantsShadow = true, Score = 3f, ShadowSlot = 42, Range = 10f });
        lights.Add(new LightRecord { Type = LightType.Point, WantsShadow = true, Score = 9f, ShadowSlot = 42, Range = 10f });
        var (chosenSpots, chosenPoints) = ShadowPlanning.Choose(lights, 4, 99);
        report.Check("Shadow slots: the strongest spot lights first, ties in scene order, at most the quality's limit",
            chosenSpots.SequenceEqual([7, 0, 1, 2]) && lights.All(l => l.ShadowSlot == -1), string.Join(",", chosenSpots));
        report.Check("Shadow slots: at most 2 point lights, the strongest", chosenPoints.SequenceEqual([12, 11]), string.Join(",", chosenPoints));
        var (none, _) = ShadowPlanning.Choose(lights, -3, 0);
        report.Check("Shadow slots: a negative limit gives none", none.Count == 0);

        // Cache signatures: unchanged scene -> same; a caster in range moves -> changes; out of range -> same; animated -> always new.
        var meshes = new FakeMeshFactory();
        var mesh = meshes.Create("box", Cube(), [0, 1, 2], skinned: false);
        var light = new LightRecord { Type = LightType.Spot, Position = Vector3.Zero, Direction = new Vector3(0f, -1f, 0f), Range = 10f, CosOuter = 0.5f };
        var scene = new List<DrawItem> { Item(mesh, new Vector3(0f, -3f, 0f), false), Item(mesh, new Vector3(50f, 0f, 0f), false) };
        var s1 = ShadowPlanning.Signature(light, scene);
        var s2 = ShadowPlanning.Signature(light, scene);
        scene[1] = Item(mesh, new Vector3(60f, 0f, 0f), false);
        var s3 = ShadowPlanning.Signature(light, scene);
        scene[0] = Item(mesh, new Vector3(0f, -4f, 0f), false);
        var s4 = ShadowPlanning.Signature(light, scene);
        var animated = scene[0];
        animated.Animated = true;
        scene[0] = animated;
        var s5 = ShadowPlanning.Signature(light, scene);
        var s6 = ShadowPlanning.Signature(light, scene);
        report.Check("Shadow cache: same scene same signature; a far caster moving keeps it; a caster in range moving changes it",
            s1 == s2 && s2 == s3 && s3 != s4 && (s1 & 1) == 1);
        report.Check("Shadow cache: an animated caster in range re-renders every frame (a new even signature each time)",
            s5 != s6 && (s5 & 1) == 0 && (s6 & 1) == 0 && s5 != s4);

        // Spot tiles: the 4 x 2 atlas.
        Span<float> rect = stackalloc float[4];
        var (col, row) = ShadowPlanning.SpotTile(6, rect);
        report.Check("Spot atlas: slot 6 is column 2, row 1 (offset 0.5, 0.5; scale 0.25, 0.5)",
            col == 2 && row == 1 && rect[0] == 0.5f && rect[1] == 0.5f && rect[2] == 0.25f && rect[3] == 0.5f);
    }

    public static void Calibration(TestReport report)
    {
        var day = AtmosphereSettings.Default;
        var lit = UniversalLighting.From(day);
        report.Check("Calibration: exposure is 2^(Exposure x 2.2); dielectric reflection within 0.2-1; sun radiance not negative",
            MathF.Abs(lit.Exposure - MathF.Pow(2f, day.Exposure * 2.2f)) < 1e-6f && lit.DielectricReflection is >= 0.2f and <= 1f
            && lit.SunRadiance.X >= 0f && lit.SunRadiance.Y >= 0f && lit.SunRadiance.Z >= 0f,
            string.Create(CultureInfo.InvariantCulture, $"exposure {lit.Exposure}, dielectric {lit.DielectricReflection}, sun {Fmt(lit.SunRadiance)}, ambient {Fmt(lit.AmbientUp)}/{Fmt(lit.AmbientDown)}"));
        CheckClose(report, "Calibration of the default Atmosphere (golden, 0.1.0)",
            [lit.TowardSun.X, lit.TowardSun.Y, lit.TowardSun.Z, lit.SunRadiance.X, lit.SunRadiance.Y, lit.SunRadiance.Z,
             lit.AmbientUp.X, lit.AmbientUp.Y, lit.AmbientUp.Z, lit.AmbientDown.X, lit.AmbientDown.Y, lit.AmbientDown.Z, lit.Exposure, lit.DielectricReflection],
            GoldenCalibration);
        var plain = UniversalLighting.From(day with { Enabled = false });
        report.Check("Calibration without an Atmosphere: neutral exposure and reflections, the plain light's direction",
            plain.Exposure == 1f && plain.DielectricReflection == 1f && (plain.AmbientUp - plain.AmbientDown).Length == 0f
            && (plain.TowardSun - AtmosphereUniforms.PlainLightDirection * -1f).Length < 1e-6f);
        report.Check("Perceptual intensities: display-space x intensity in linear light (power 2.2 above 1)",
            MathF.Abs(UniversalCalibration.Perceptual(new Vector3(1f, 1f, 1f), 2f).X - MathF.Pow(2f, 2.2f)) < 1e-4f
            && MathF.Abs(UniversalCalibration.Perceptual(new Vector3(0.5f, 0.5f, 0.5f), 1f).X - ColorSpace.SrgbToLinear(0.5f)) < 1e-6f);
        var wb = UniversalCalibration.WhiteBalance(0.4f, -0.3f);
        report.Check("White balance keeps luminance", MathF.Abs(UniversalCalibration.Luminance(wb) - 1f) < 1e-5f, Fmt(wb));

        var plan = new UniversalFramePlan();
        var changed = plan.Configure(GraphicsSettings.Default with { Temperature = 0.1f }, QualitySettings.Low, day);
        var again = plan.Configure(plan.Settings, QualitySettings.Low, day);
        report.Check("Frame plan: Low draws directly (no post-processing, no AO, no bloom, no spot shadows); unchanged settings are no change",
            !plan.PostProcessing && !plan.AmbientOcclusion && plan.BloomLevels == 0 && plan.MaxSpotShadows == 0 && !again && changed);
        plan.Configure(GraphicsSettings.Default with { ShadowsEnabled = false }, QualitySettings.High, day);
        report.Check("Frame plan: shadows off means no sun, spot or point shadows",
            plan.SunCascades == 0 && plan.MaxSpotShadows == 0 && plan.MaxPointShadows == 0 && plan.SunShadowDistance == 0f);
        plan.Configure(GraphicsSettings.Default, QualitySettings.High with { RenderScale = 0.75f }, day);
        report.Check("Frame plan: the internal size follows the render scale (2560x1440 at 75% = 1920x1080; never below 1 pixel)",
            plan.InternalSize(2560, 1440) == (1920, 1080) && plan.InternalSize(1, 1) == (1, 1));
    }

    public static void Materials(TestReport report, string work)
    {
        var project = Path.Combine(work, "project");
        Directory.CreateDirectory(Path.Combine(project, "Assets"));
        File.WriteAllBytes(Path.Combine(project, "Assets", "ok.png"), PngEncoder.EncodeRgba([255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255, 255, 255, 255, 255], 2, 2));
        File.WriteAllBytes(Path.Combine(project, "Assets", "broken.png"), [0x89, 0x50, 0x4E, 0x47, 1, 2, 3]);
        var factory = new FakeTextureFactory();
        var cache = new TextureCache(factory);
        var materials = new MaterialResolver(cache) { ProjectRoot = project };
        var part = new Part("Textured", Vector3.Zero, Part.DefaultSize, new Vector3(1f, 1f, 1f))
        {
            Material = SurfaceMaterial.Default with
            {
                BaseColorTexture = "Assets/ok.png",
                NormalTexture = "Assets/broken.png",
                OcclusionTexture = "Assets/missing.png",
                MetallicRoughnessTexture = "../outside.png"
            }
        };
        var gpu = materials.ForPrimitive(part);
        report.Check("Materials: a valid project texture is uploaded once; broken, missing and outside-the-project ones resolve to none",
            gpu.BaseTexture is FakeTexture { Width: 2, Height: 2 } && gpu.NormalTexture is null && gpu.OcclusionTexture is null && gpu.MetalRoughTexture is null
            && factory.Created == 1 && (gpu.Flags & 31) == 1,
            $"created {factory.Created}, flags {gpu.Flags}");
        report.Check("Materials: each failure is reported once, with its reason",
            cache.Failures.Count == 3 && cache.Failures.Any(f => f.Contains("broken.png")) && cache.Failures.Any(f => f.Contains("missing.png"))
            && cache.Failures.Any(f => f.Contains("outside.png") && f.Contains("inside the project")),
            string.Join(" | ", cache.Failures));
        _ = materials.ForPrimitive(part);
        report.Check("Materials: a second frame reuses the texture and reports nothing new", factory.Created == 1 && cache.Failures.Count == 3);
        cache.Clear();
        report.Check("Materials: clearing the cache releases every texture", factory.Live == 0, $"live {factory.Live}");
        var none = new MaterialResolver(new TextureCache(factory)) { ProjectRoot = null };
        var unsaved = none.ForPrimitive(part);
        report.Check("Materials: an unsaved project (no folder) draws without its textures", unsaved.BaseTexture is null);
    }

    // ---- golden values (0.1.0 code, moved unchanged in M1; the image check proved the move identical) ----

    private static readonly float[] GoldenA =
    [
        4f, 127.5f,
        11.029421f, 0.012573242f, 12.875f, 0.033300694f, 0f, -0.01998042f, 1.1923828f, -0.016146617f, 0.022874372f, -0.026911026f, 1.0239258f, -0.0020792163f, -0.005544577f, -0.0034653603f, 1.1300648f,
        25.307693f, 0.027160645f, 27.8125f, 0.015415602f, 0f, -0.009249362f, 0.7138672f, -0.0074746143f, 0.010589035f, -0.012457689f, 0.6479492f, -0.0017255276f, -0.004601407f, -0.002875879f, 0.96856886f,
        55.18788f, 0.05908203f, 60.5f, 0.0070867175f, 0f, -0.004252031f, 0.51123047f, -0.00343616f, 0.0048678927f, -0.0057269325f, 0.49023438f, -0.0012522553f, -0.0033393472f, -0.0020870918f, 0.7719492f,
        150f, 0.16229248f, 166.1875f, 0.0025798958f, 0f, -0.0015479377f, 0.41455078f, -0.0012509226f, 0.0017721402f, -0.0020848708f, 0.4169922f, -0.00045587932f, -0.0012156782f, -0.0007597988f, 0.6858593f
    ];
    private static readonly float[] GoldenB =
    [
        2f, 68f,
        14.805916f, 0.036621094f, 18.75f, 0.011925695f, 0f, 0.023851393f, 0.61035156f, 0.023216935f, 0.0061097196f, -0.0116084665f, 1.2246094f, 0.0013011189f, -0.006180315f, -0.0006505594f, 0.9542506f,
        80f, 0.1932373f, 98.9375f, 0.0022600815f, 0f, 0.004520163f, 0.5f, 0.004399924f, 0.0011578748f, -0.0021999623f, 0.44921875f, 0.00051781733f, -0.0024596322f, -0.00025890867f, 0.7450743f
    ];
    private static readonly float[] GoldenCalibration =
    [
        0.44723576f, 0.79863554f, 0.40269285f, 1.6776409f, 1.6138946f, 1.5391365f, 0.067437276f, 0.07786507f, 0.10653924f,
        0.02436148f, 0.021521905f, 0.018885411f, 1f, 0.2f
    ];

    private static void CheckCascades(TestReport report, string label, SunCascadePlan plan, float[] golden)
    {
        var values = new List<float> { plan.Count, plan.FadeStart };
        for (var c = 0; c < plan.Count; c++)
        {
            values.Add(plan.Far[c]);
            values.Add(plan.Texel[c]);
            values.Add(plan.Radius[c]);
            var m = plan.ShadowMatrices[c];
            values.AddRange([m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24, m.M31, m.M32, m.M33, m.M34]);
        }

        CheckClose(report, $"Sun cascades ({label}): splits, texel sizes, radii and shadow matrices as in 0.1.0", [.. values], golden);
    }

    private static void CheckClose(TestReport report, string name, float[] values, float[] golden)
    {
        var text = string.Join(", ", values.Select(v => v.ToString("R", CultureInfo.InvariantCulture) + "f"));
        if (golden.Length == 0)
        {
            report.Check(name + " (no golden recorded)", false, text);
            return;
        }

        var worst = 0f;
        var ok = values.Length == golden.Length;
        for (var i = 0; ok && i < values.Length; i++)
        {
            // Relative 1e-5 (1e-6 absolute near zero): CPUs and math libraries may differ in the last bits.
            var error = MathF.Abs(values[i] - golden[i]) / MathF.Max(MathF.Abs(golden[i]), 0.1f);
            worst = MathF.Max(worst, error);
            ok &= error < 1e-5f;
        }

        report.Check(name, ok, ok ? string.Create(CultureInfo.InvariantCulture, $"{values.Length} values, worst relative difference {worst:0.0e0}") : text);
    }

    // ---- helpers ----

    private static Part LightPart(string name, Vector3 position, PartLight light, Vector3? rotation = null) =>
        new(name, position, new Vector3(1f, 1f, 1f), Part.DefaultColor, rotation) { Light = light, Material = SurfaceMaterial.Default with { Mode = ShadingMode.Unlit } };

    private static ViewSetup CameraView(Vector3 position, Vector3 forward, float fovDegrees = 60f, float aspect = 16f / 9f, float near = 0.1f, float far = 1000f)
    {
        forward = forward.Normalized();
        var right = Vector3.Cross(forward, Vector3.UnitY).Normalized();
        var up = Vector3.Cross(right, forward);
        var fov = fovDegrees * MathF.PI / 180f;
        var view = Matrix4.CreateLookAt(position, position + forward, Vector3.UnitY);
        return new ViewSetup(view, Matrix4.CreatePerspective(fov, aspect, near, far), position, forward, right, up, fov, aspect, near, far, 1280, 720);
    }

    private static DrawItem Item(IUniversalMesh mesh, Vector3 position, bool transparent)
    {
        var model = Matrix4.ComposeTrs(position, Vector3.Zero, new Vector3(1f, 1f, 1f));
        var (min, max) = SceneCollector.TransformBounds(model, mesh.BoundsMin, mesh.BoundsMax);
        return new DrawItem
        {
            Mesh = mesh, Model = model, WorldMin = min, WorldMax = max,
            Material = new GpuMaterial { AlphaMode = transparent ? AlphaMode.Blend : AlphaMode.Opaque, CastShadows = true, Opacity = 1f }
        };
    }

    private static float[] Cube()
    {
        var v = new float[2 * UniversalVertices.FloatsPerVertex];
        v[0] = v[1] = v[2] = -0.5f;
        v[16] = v[17] = v[18] = 0.5f;
        return v;
    }

    private static float[] CubeSkinned()
    {
        var v = new float[2 * UniversalVertices.SkinnedFloatsPerVertex];
        v[0] = v[1] = v[2] = -0.5f;
        v[24] = v[25] = v[26] = 0.5f;
        return v;
    }

    private static string Fmt(Vector3 v) => string.Create(CultureInfo.InvariantCulture, $"({v.X:0.####}, {v.Y:0.####}, {v.Z:0.####})");

    internal sealed class FakeTexture(int id, int width, int height, FakeTextureFactory owner) : IUniversalTexture
    {
        private bool _disposed;

        public int Id { get; } = id;

        public int Width { get; } = width;

        public int Height { get; } = height;

        public long Bytes => (long)Width * Height * 4;

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                owner.Live--;
            }
        }
    }

    internal sealed class FakeTextureFactory : IUniversalTextureFactory
    {
        public int Created { get; private set; }

        public int Live { get; set; }

        public IUniversalTexture Create(TextureImage image, bool srgb)
        {
            Created++;
            Live++;
            return new FakeTexture(Created, image.Width, image.Height, this);
        }
    }

    internal sealed class FakeMesh(string name, int indexCount, bool skinned, Vector3 min, Vector3 max, long bytes) : IUniversalMesh
    {
        private static int _created;

        public string Name { get; } = name;

        public int SortId { get; } = ++_created;

        public int IndexCount { get; } = indexCount;

        public bool Skinned { get; } = skinned;

        public Vector3 BoundsMin { get; } = min;

        public Vector3 BoundsMax { get; } = max;

        public long Bytes { get; } = bytes;

        public void Dispose()
        {
        }
    }

    internal sealed class FakeMeshFactory : IUniversalMeshFactory
    {
        public IUniversalMesh Create(string name, float[] vertices, uint[] indices, bool skinned)
        {
            var (min, max) = UniversalVertices.Bounds(vertices, skinned);
            return new FakeMesh(name, indices.Length, skinned, min, max, UniversalVertices.Bytes(vertices, indices));
        }
    }
}
